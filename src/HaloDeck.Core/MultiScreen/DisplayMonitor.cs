namespace HaloDeck.Core.MultiScreen;

/// <summary>即时查询和稳定拓扑共用采集顺序，只有稳定拓扑参与广播和重连判断。</summary>
public sealed class DisplayMonitor(IDisplaySource source)
{
    private readonly object _gate = new();
    private volatile DisplaySnapshot? _latest;
    private DisplaySnapshot? _published;

    public DisplaySnapshot Current => _latest ?? Query();

    private DisplaySnapshot Read() => DisplayResolver.Resolve(source.QueryTargets(), source.QueryMonitors());

    public DisplaySnapshot Query()
    {
        lock (_gate) return _latest = Read();
    }

    public void Publish(Func<bool> stillCurrent, Action<DisplaySnapshot, bool> commit)
    {
        lock (_gate)
        {
            var next = Read();
            if (!stillCurrent()) return; // 采集期间又收到插拔信号
            bool changed = _published is not null && next.Signature() != _published.Signature();
            _latest = _published = next;
            commit(next, changed);
        }
    }
}
