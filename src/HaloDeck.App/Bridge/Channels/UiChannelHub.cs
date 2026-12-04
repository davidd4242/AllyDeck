namespace HaloDeck.App.Bridge.Channels;

/// <summary>
/// 管理所有已连接的前端通道：
/// - <see cref="Reply"/>：RPC 回复只发回发起请求的那个通道；
/// - <see cref="Broadcast"/>：快照刷新、遥测、插件事件等推送发给所有已连接通道；
/// - 通道触发 Closed、IsOpen 变为 false 或 PostJson 抛异常时自动移除。
/// 线程安全，不依赖 WPF / WebView2，便于单元测试。
/// </summary>
public sealed class UiChannelHub
{
    private readonly object _gate = new();
    private readonly List<IUiChannel> _channels = new();
    private readonly Action<string>? _log;

    public UiChannelHub(Action<string>? log = null)
    {
        _log = log;
    }

    /// <summary>通道列表变化（注册 / 移除）。参数为变化后的通道数量。</summary>
    public event Action<int>? ChannelsChanged;

    public int Count
    {
        get { lock (_gate) { return _channels.Count; } }
    }

    public IReadOnlyList<IUiChannel> Snapshot()
    {
        lock (_gate) { return _channels.ToArray(); }
    }

    public bool IsRegistered(IUiChannel channel)
    {
        lock (_gate) { return _channels.Contains(channel); }
    }

    /// <summary>注册通道；同一个实例重复注册无副作用。返回是否新加入。</summary>
    public bool Register(IUiChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        int count;
        lock (_gate)
        {
            if (_channels.Contains(channel)) return false;
            _channels.Add(channel);
            count = _channels.Count;
        }
        channel.Closed += OnChannelClosed;
        _log?.Invoke($"ui channel registered: {channel.Id} ({channel.Kind}), total={count}");
        RaiseChanged(count);
        return true;
    }

    public bool Unregister(IUiChannel channel)
    {
        if (channel is null) return false;
        int count;
        lock (_gate)
        {
            if (!_channels.Remove(channel)) return false;
            count = _channels.Count;
        }
        channel.Closed -= OnChannelClosed;
        _log?.Invoke($"ui channel removed: {channel.Id} ({channel.Kind}), total={count}");
        RaiseChanged(count);
        return true;
    }

    /// <summary>只发给 <paramref name="target"/>。目标已断开或未注册时返回 false。</summary>
    public bool Reply(IUiChannel target, string json)
    {
        if (target is null) return false;
        if (!IsRegistered(target)) return false;
        return TryPost(target, json);
    }

    /// <summary>发给所有已连接通道，返回成功投递的数量。</summary>
    public int Broadcast(string json)
    {
        int delivered = 0;
        foreach (var channel in Snapshot())
        {
            if (TryPost(channel, json)) delivered++;
        }
        return delivered;
    }

    private bool TryPost(IUiChannel channel, string json)
    {
        if (!channel.IsOpen)
        {
            Unregister(channel);
            return false;
        }

        try
        {
            channel.PostJson(json);
            return true;
        }
        catch (Exception ex)
        {
            _log?.Invoke($"ui channel {channel.Id} post failed, dropping: {ex.GetType().Name}: {ex.Message}");
            Unregister(channel);
            return false;
        }
    }

    private void OnChannelClosed(object? sender, EventArgs e)
    {
        if (sender is IUiChannel channel)
        {
            Unregister(channel);
        }
    }

    private void RaiseChanged(int count)
    {
        try { ChannelsChanged?.Invoke(count); } catch { }
    }
}
