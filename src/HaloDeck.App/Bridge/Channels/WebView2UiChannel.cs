using System.Windows.Threading;
using Microsoft.Web.WebView2.Wpf;

namespace HaloDeck.App.Bridge.Channels;

/// <summary>
/// WPF WebView2 通道：主控台窗口（console）和旧的右侧 QAM 窗口（qam）各一个实例。
/// PostJson 统一切回 WPF UI 线程再调用 PostWebMessageAsJson，与改造前的行为一致。
/// 这两个窗口只隐藏不销毁，所以通道在进程生命周期内一直有效。
/// </summary>
public sealed class WebView2UiChannel : IUiChannel
{
    private readonly WebView2 _webView;
    private readonly Dispatcher _dispatcher;
    private volatile bool _closed;

    public WebView2UiChannel(WebView2 webView, string kind, Dispatcher dispatcher)
    {
        _webView = webView;
        _dispatcher = dispatcher;
        Kind = kind;
        Id = kind;
    }

    public string Id { get; }
    public string Kind { get; }
    public bool IsOpen => !_closed && !_dispatcher.HasShutdownStarted;
    public WebView2 WebView => _webView;

    public event EventHandler? Closed;

    public void PostJson(string json) => PostJson(json, canDeliver: null);

    internal void PostJson(string json, Func<bool>? canDeliver)
    {
        _dispatcher.InvokeAsync(() =>
        {
            try
            {
                if (!IsOpen || canDeliver?.Invoke() == false) return;
                _webView.CoreWebView2?.PostWebMessageAsJson(json);
            }
            catch
            {
                // Ignore unready / disposed view (same as before the channel refactor)
            }
        });
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        Closed?.Invoke(this, EventArgs.Empty);
    }
}
