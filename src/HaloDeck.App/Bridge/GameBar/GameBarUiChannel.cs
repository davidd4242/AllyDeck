using System.Text.Json;
using System.Threading.Channels;
using HaloDeck.App.Bridge.Channels;

namespace HaloDeck.App.Bridge.GameBar;

/// <summary>
/// Game Bar 小组件通道（一次 AppService 连接对应一个实例）。
/// PostJson 只入队，由单个后台泵按顺序发送，保证 response / event 的先后顺序与 bridge 产生的顺序一致；
/// 发送失败或超时（小组件被 Game Bar 挂起 / 回收）就关闭通道，hub 随即把它移除，下次打开小组件再重建。
/// 发送函数通过委托注入，便于在单元测试里替换 AppServiceConnection。
/// </summary>
public sealed class GameBarUiChannel : IUiChannel
{
    private const int MaxQueuedMessages = 512;
    internal const int MaxJsonChars = 30_000; // UTF-16 文本至多 60 KB，给 ValueSet 封装留出余量。
    internal const string MessageTooLarge = "GameBarMessageTooLarge";

    private readonly Func<string, CancellationToken, Task<bool>> _sendAsync;
    private readonly TimeSpan _sendTimeout;
    private readonly Action<string>? _log;
    private sealed record Message(string Json, Func<bool>? CanDeliver);
    private readonly Channel<Message> _queue;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _pump;
    private int _closed;

    public GameBarUiChannel(
        string id,
        Func<string, CancellationToken, Task<bool>> sendAsync,
        TimeSpan? sendTimeout = null,
        Action<string>? log = null)
    {
        Id = id;
        _sendAsync = sendAsync;
        _sendTimeout = sendTimeout ?? TimeSpan.FromSeconds(15);
        _log = log;
        _queue = Channel.CreateBounded<Message>(new BoundedChannelOptions(MaxQueuedMessages)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.DropOldest
        }, dropped =>
        {
            if (dropped.CanDeliver is not null) _log?.Invoke("game bar: gamepadAction dropped reason=QueueFull");
        });
        _pump = Task.Run(PumpAsync);
    }

    public string Id { get; }
    public string Kind => "gamebar";
    public bool IsOpen => Volatile.Read(ref _closed) == 0;

    /// <summary>小组件当前是否可见（由小组件发来的 widgetVisibility 控制消息更新）。</summary>
    public bool IsVisible { get; set; } = true;
    internal volatile bool NavigationActive;
    internal GameBarNavigationSession Navigation { get; } = new();

    public string? CloseReason { get; private set; }

    public event EventHandler? Closed;

    public void PostJson(string json) => Enqueue(json, null);

    internal void PostNavigationAction(string json, Func<bool> canDeliver) => Enqueue(json, canDeliver);

    private void Enqueue(string json, Func<bool>? canDeliver)
    {
        if (json.Length > MaxJsonChars) json = CreateOversizeReply(json);
        if (!IsOpen || !_queue.Writer.TryWrite(new Message(json, canDeliver)))
        {
            throw new InvalidOperationException($"game bar channel {Id} is closed");
        }
    }

    internal static string CreateOversizeReply(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
        {
            string? requestId = id.GetString();
            if (requestId is not null && requestId.Length <= 256)
                return JsonSerializer.Serialize(new { type = "response", id = requestId, ok = false, error = MessageTooLarge });
        }

        return """{"type":"event","eventName":"gamebarMessageTooLarge"}""";
    }

    /// <summary>等待队列里的消息全部发出（测试用）。</summary>
    public async Task FlushAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (IsOpen && _queue.Reader.Count > 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10).ConfigureAwait(false);
        }
        await Task.Delay(20).ConfigureAwait(false);
    }

    public void Close(string reason)
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        CloseReason = reason;
        _queue.Writer.TryComplete();
        try { _cts.Cancel(); } catch { }
        _log?.Invoke($"game bar channel {Id} closed: {reason}");
        try { Closed?.Invoke(this, EventArgs.Empty); } catch { }
    }

    private async Task PumpAsync()
    {
        try
        {
            await foreach (Message message in _queue.Reader.ReadAllAsync(_cts.Token).ConfigureAwait(false))
            {
                if (message.CanDeliver is not null && !message.CanDeliver()) continue;
                bool ok;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                timeout.CancelAfter(_sendTimeout);
                try
                {
                    ok = await _sendAsync(message.Json, timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!_cts.IsCancellationRequested)
                {
                    if (message.CanDeliver is not null) _log?.Invoke("game bar: gamepadAction dropped reason=SendTimeout");
                    Close($"send timed out after {_sendTimeout.TotalSeconds:0}s");
                    return;
                }
                catch (Exception ex)
                {
                    if (message.CanDeliver is not null) _log?.Invoke("game bar: gamepadAction dropped reason=SendFailed");
                    Close($"send failed: {ex.GetType().Name}: {ex.Message}");
                    return;
                }

                if (!ok)
                {
                    if (message.CanDeliver is not null) _log?.Invoke("game bar: gamepadAction dropped reason=SendRejected");
                    Close("send rejected by widget");
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // closed
        }
    }
}
