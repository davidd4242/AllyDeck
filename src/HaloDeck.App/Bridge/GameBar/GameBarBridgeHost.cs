using System.Text.Json;
using System.Windows.Threading;
using HaloDeck.App.Native;
using HaloDeck.Core.Services;
using Windows.ApplicationModel.AppService;
using Windows.Foundation.Collections;

namespace HaloDeck.App.Bridge.GameBar;

/// <summary>
/// HaloDeck.exe 一侧的 Game Bar 桥。
///
/// 方向：AppService 由 UWP 小组件（AllyDeck.GameBarWidget）进程内承载，HaloDeck.exe 作为**客户端**连接
/// （Win32 进程不能声明 AppService；这与第 0 阶段 spike 实测通过的方向一致）。连接只在两种时机发起：
/// 1. 以 --gamebar 启动（小组件用 FullTrustProcessLauncher 冷启动本进程）；
/// 2. 收到 <see cref="GameBarActivationSignal"/>（小组件打开时又拉起了一个新实例，新实例通知后退出）。
/// 不做后台自动重连：主动连接会把已关闭的小组件进程在后台拉起来，浪费资源。
///
/// 消息：ValueSet { "json": 原始 JSON }。
/// - 小组件 → 本进程：前端的 RPC 请求原样转交 <see cref="WebUiBridge.HandleChannelMessageAsync"/>（切回 WPF UI 线程，
///   与 WebView2 通道的线程语义一致），AppService 回复只是 ack；真正的 RPC 回复和推送都通过 <see cref="GameBarUiChannel"/> 回发。
/// - 以 "__allydeck" 字段标记的控制消息（widgetVisibility / hello）由本类处理，不进入 RPC 分发表。
/// </summary>
public sealed class GameBarBridgeHost : IDisposable
{
    public const string AppServiceName = "com.allydeck.bridge";
    private const string JsonKey = "json";
    private const string AckJson = "{\"ok\":true}";

    private readonly WebUiBridge _bridge;
    private readonly Dispatcher _dispatcher;
    private readonly SemaphoreSlim _connectGate = new(1, 1);
    private readonly object _gate = new();
    private AppServiceConnection? _connection;
    private GameBarUiChannel? _channel;
    private long? _widgetSurfaceMissingSince;
    private bool _widgetVisibilityStale;
    private int _connectionSeq;
    private bool _disposed;

    public GameBarBridgeHost(WebUiBridge bridge, Dispatcher dispatcher)
    {
        _bridge = bridge;
        _dispatcher = dispatcher;
    }

    /// <summary>连接状态变化（任意线程）。</summary>
    public event Action<bool>? ConnectionChanged;
    public event Action? WidgetFocusChanged;

    public bool IsConnected
    {
        get { lock (_gate) { return _channel is { IsOpen: true }; } }
    }

    /// <summary>小组件已连接且处于可见状态（用于决定是否推送实时遥测）。</summary>
    public bool IsWidgetVisible
    {
        get { lock (_gate) { return !_widgetVisibilityStale && _channel is { IsOpen: true, IsVisible: true }; } }
    }

    internal (bool Visible, bool Stale) ObserveWidgetVisibility(bool surfacePresent)
    {
        lock (_gate)
        {
            if (_channel is not { IsOpen: true, IsVisible: true } channel) return default;
            if (surfacePresent) _widgetSurfaceMissingSince = null;
            if (surfacePresent || _widgetVisibilityStale) return (true, _widgetVisibilityStale);

            long now = Environment.TickCount64;
            _widgetSurfaceMissingSince ??= now;
            if (!FrontendFocusArbitrator.ShouldMarkGameBarWidgetVisibilityStale(
                    channel.IsVisible, surfacePresent, now - _widgetSurfaceMissingSince.Value)) return (true, false);

            _widgetVisibilityStale = true;
            _bridge.ExpireGameBarWidgetVisibility(channel);
            BridgeLog.Write($"game bar: widget visibility stale channel={channel.Id}");
        }
        WidgetFocusChanged?.Invoke();
        return (true, true);
    }

    public string? LastError { get; private set; }

    /// <summary>
    /// 连接小组件的 AppService。已连接时只补推一次快照。失败不抛异常，返回 false 并记录日志。
    /// </summary>
    public async Task<bool> ConnectAsync(string trigger)
    {
        if (_disposed) return false;
        if (!PackageIdentity.IsPackaged)
        {
            LastError = "not packaged";
            BridgeLog.Write($"game bar connect ({trigger}) skipped: process has no package identity (portable build)");
            return false;
        }

        await _connectGate.WaitAsync().ConfigureAwait(false);
        try
        {
            GameBarUiChannel? existing;
            lock (_gate) { existing = _channel; }
            if (existing is { IsOpen: true })
            {
                BridgeLog.Write($"game bar connect ({trigger}): already connected as {existing.Id}, re-pushing snapshot");
                _bridge.PushSnapshotTo(existing);
                return true;
            }

            string familyName = global::Windows.ApplicationModel.Package.Current.Id.FamilyName;
            var connection = new AppServiceConnection
            {
                AppServiceName = AppServiceName,
                PackageFamilyName = familyName
            };

            var started = DateTime.UtcNow;
            AppServiceConnectionStatus status;
            try
            {
                status = await connection.OpenAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                connection.Dispose();
                LastError = ex.Message;
                BridgeLog.Write($"game bar connect ({trigger}) failed: {ex.GetType().Name}: {ex.Message}");
                return false;
            }

            bool elevated = Win32Interop.IsCurrentProcessElevated();
            if (status != AppServiceConnectionStatus.Success)
            {
                connection.Dispose();
                LastError = status.ToString();
                BridgeLog.Write($"game bar connect ({trigger}) failed: status={status}, elevated={elevated}, family={familyName}");
                return false;
            }

            int seq = Interlocked.Increment(ref _connectionSeq);
            var channel = new GameBarUiChannel(
                $"gamebar#{seq}",
                (json, ct) => SendToWidgetAsync(connection, json, ct),
                log: BridgeLog.Write);

            connection.RequestReceived += (sender, args) => OnRequestReceived(channel, args);
            connection.ServiceClosed += (_, e) => channel.Close("service closed: " + e.Status);
            channel.Closed += (_, _) => OnChannelClosed(channel, connection);

            lock (_gate)
            {
                _connection = connection;
                _channel = channel;
                _widgetSurfaceMissingSince = null;
                _widgetVisibilityStale = false;
            }

            _bridge.AttachChannel(channel);
            BridgeLog.Write($"game bar connected ({trigger}) as {channel.Id} in {(DateTime.UtcNow - started).TotalMilliseconds:0}ms, elevated={elevated}");
            LastError = null;
            RaiseConnectionChanged(true);
            _bridge.Channels.Reply(channel, """{"__allydeck":"navigationReady"}""");
            _bridge.PushSnapshotTo(channel);
            return true;
        }
        finally
        {
            _connectGate.Release();
        }
    }

    private static async Task<bool> SendToWidgetAsync(AppServiceConnection connection, string json, CancellationToken ct)
    {
        var response = await connection.SendMessageAsync(new ValueSet { { JsonKey, json } }).AsTask(ct).ConfigureAwait(false);
        if (response.Status == AppServiceResponseStatus.MessageSizeTooLarge)
        {
            string fallback = GameBarUiChannel.CreateOversizeReply(json);
            await connection.SendMessageAsync(new ValueSet { { JsonKey, fallback } }).AsTask(ct).ConfigureAwait(false);
            return true;
        }
        if (response.Status != AppServiceResponseStatus.Success)
        {
            BridgeLog.Write($"game bar send failed: status={response.Status}, chars={json.Length}");
            return false;
        }
        return true;
    }

    private async void OnRequestReceived(GameBarUiChannel channel, AppServiceRequestReceivedEventArgs args)
    {
        var deferral = args.GetDeferral();
        try
        {
            string? json = args.Request.Message.TryGetValue(JsonKey, out object? value) ? value as string : null;
            if (channel.IsOpen && !string.IsNullOrWhiteSpace(json))
            {
                if (!TryHandleControlMessage(channel, json))
                {
                    // 与 WebView2 的 WebMessageReceived 一样，在 WPF UI 线程上进入 bridge 分发。
                    _ = _dispatcher.InvokeAsync(() => _bridge.HandleChannelMessageAsync(channel, json));
                }
            }
            await args.Request.SendResponseAsync(new ValueSet { { JsonKey, AckJson } }).AsTask().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            BridgeLog.Write($"game bar request handling failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            deferral.Complete();
        }
    }

    /// <summary>处理小组件自身的控制消息：{"__allydeck":"widgetVisibility","visible":true} / {"__allydeck":"hello"}。</summary>
    private bool TryHandleControlMessage(GameBarUiChannel channel, string json)
    {
        if (!json.Contains("\"__allydeck\"", StringComparison.Ordinal)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("__allydeck", out var kind) ||
                kind.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            switch (kind.GetString())
            {
                case "widgetVisibility":
                    var root = doc.RootElement;
                    bool visible = IsTrue(root, "visible");
                    bool active = visible && IsTrue(root, "active");
                    bool requested = IsTrue(root, "requestNavigation");
                    string displayMode = ReadDisplayMode(root);
                    string activationMode = ReadActivationMode(root);
                    bool overlayOpen = visible && (active || displayMode == "Foreground" ||
                        activationMode == "ActivatedInForeground");
                    bool wasVisible;
                    lock (_gate)
                    {
                        if (!ReferenceEquals(_channel, channel)) break;
                        wasVisible = channel.IsVisible && !_widgetVisibilityStale;
                        if (!_bridge.SetGameBarWidgetState(channel, ReadSequence(root), visible, active, overlayOpen, requested))
                            break;
                        if (!visible || !wasVisible) _widgetSurfaceMissingSince = null;
                        _widgetVisibilityStale = false;
                    }
                    BridgeLog.Write($"game bar: widgetVisibility visible={visible} active={active} " +
                        $"displayMode={displayMode} activationMode={activationMode} handshakeRequested={requested}");
                    WidgetFocusChanged?.Invoke();
                    if (visible && !wasVisible) _bridge.PushSnapshotTo(channel);
                    break;
                case "navigationFallback":
                    _bridge.DeclineGameBarNavigation(channel, ReadSequence(doc.RootElement));
                    break;
                case "hello":
                    _bridge.PushSnapshotTo(channel);
                    break;
                default:
                    BridgeLog.Write("game bar: controlIgnored=True reason=UnknownMessage");
                    break;
            }
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsTrue(JsonElement root, string field)
        => root.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.True;

    private static long ReadSequence(JsonElement root)
        => root.TryGetProperty("sequence", out var value) && value.ValueKind == JsonValueKind.Number &&
           value.TryGetInt64(out long sequence) ? sequence : 0;

    private static string? ReadString(JsonElement root, string field)
        => root.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string ReadDisplayMode(JsonElement root) => ReadString(root, "displayMode") switch
    {
        "Foreground" => "Foreground",
        "PinnedOnly" => "PinnedOnly",
        "Background" => "Background",
        "NotDisplayed" => "NotDisplayed",
        _ => "Unknown"
    };

    private static string ReadActivationMode(JsonElement root) => ReadString(root, "activationMode") switch
    {
        "ActivatedInForeground" => "ActivatedInForeground",
        "ActivatedNotForeground" => "ActivatedNotForeground",
        "Deactivated" => "Deactivated",
        "None" => "None",
        _ => "Unknown"
    };

    private void OnChannelClosed(GameBarUiChannel channel, AppServiceConnection connection)
    {
        bool wasCurrent;
        lock (_gate)
        {
            wasCurrent = ReferenceEquals(_channel, channel);
            if (wasCurrent)
            {
                _channel = null;
                _connection = null;
            }
        }
        _bridge.DetachChannel(channel);
        try { connection.Dispose(); } catch { }
        if (wasCurrent)
        {
            WidgetFocusChanged?.Invoke();
            RaiseConnectionChanged(false);
        }
    }

    private void RaiseConnectionChanged(bool connected)
    {
        try { ConnectionChanged?.Invoke(connected); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        GameBarUiChannel? channel;
        lock (_gate) { channel = _channel; }
        channel?.Close("host shutting down");
    }
}
