namespace HaloDeck.Core.MultiScreen;

/// <summary>钩子事件和发布在同一消费者上顺序处理；RPC 只读取最近真实前台。</summary>
public sealed class ForegroundHistory
{
    private long _last;
    private long _publishedWindow;
    private string? _publishedKey;

    public long Last => Interlocked.Read(ref _last);

    public void Observe(long hwnd, bool eligible)
    {
        if (eligible) Interlocked.Exchange(ref _last, hwnd);
    }

    public bool NeedsRecheck(long hwnd, bool destroyed, bool whenDesktop = false)
    {
        bool tracked = hwnd == Last;
        if (tracked && destroyed) Interlocked.Exchange(ref _last, 0);
        return tracked || hwnd == _publishedWindow || (whenDesktop && _publishedWindow == 0);
    }

    public void SetBaseline(MsForegroundResult initial)
    {
        if (_publishedKey is not null) return;
        if (initial.Source == ForegroundResolver.SourceCurrent && initial.Window is { } window)
            Observe(window.Handle, true);
        RecordPublication(initial);
    }

    public bool RecordPublication(MsForegroundResult result)
    {
        string key = result.ChangeKey();
        if (key == _publishedKey) return false;
        _publishedWindow = result.Window?.Handle ?? 0;
        _publishedKey = key;
        return true;
    }
}
