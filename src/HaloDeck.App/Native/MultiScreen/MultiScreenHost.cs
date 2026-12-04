using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using HaloDeck.Core.MultiScreen;
using static HaloDeck.App.Native.MultiScreen.MultiScreenNative;

namespace HaloDeck.App.Native.MultiScreen;

/// <summary>
/// 专用 STA 线程 + 隐藏顶层窗口 + 消息循环：
/// - 接收 WM_DISPLAYCHANGE / WM_DEVICECHANGE / WM_SETTINGCHANGE(SPI_SETWORKAREA) / WM_DPICHANGED（广播只发给顶层窗口，不能用 HWND_MESSAGE）；
/// - SetWinEventHook（OUTOFCONTEXT 回调需要本线程泵消息）：前台切换、窗口显示 / 隐藏 / 销毁 / 取消 cloak；
/// - 闪烁描边叠加窗口。
/// 回调里只做极少的工作，然后通过事件交给线程池，不阻塞 UI 线程和 RPC。
/// </summary>
internal sealed class MultiScreenHost : IDisposable
{
    public const string HostClassName = "AllyDeckMultiScreenHost";
    public const string OverlayClassName = "AllyDeckFlashOverlay";
    private const uint WM_APP_FLASH = WM_APP + 0x31;
    private const uint WM_APP_STOP = WM_APP + 0x32;
    private const nuint FlashTimerId = 0x5101;

    private readonly Action<string> _log;
    private readonly ConcurrentQueue<RectI> _flashQueue = new();
    private readonly ManualResetEventSlim _ready = new(false);
    private Thread? _thread;
    private nint _hwnd;
    private nint _overlay;
    private nint _overlayBrush;
    private readonly List<nint> _hooks = new();

    // 委托必须保持引用，否则会被 GC 回收导致回调崩溃
    private WndProc? _hostProc;
    private WndProc? _overlayProc;
    private WinEventProc? _winEventProc;

    /// <summary>屏幕相关变化（未防抖）。</summary>
    public event Action<string>? DisplayChangeSignal;
    /// <summary>窗口事件：(eventType, hwnd)。在宿主线程上触发，订阅方必须立即返回。</summary>
    public event Action<uint, long>? WindowEvent;

    public MultiScreenHost(Action<string> log) => _log = log;

    public bool IsRunning => _hwnd != 0;

    public void Start()
    {
        if (_thread is not null) return;
        _thread = new Thread(Run) { IsBackground = true, Name = "AllyDeck.MultiScreen" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(5));
    }

    public void Flash(RectI rect)
    {
        if (_hwnd == 0) return;
        _flashQueue.Enqueue(rect);
        PostMessage(_hwnd, WM_APP_FLASH, 0, 0);
    }

    private void Run()
    {
        try
        {
            SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        }
        catch
        {
            // 旧系统没有这个 API
        }

        nint hInst = GetModuleHandle(null);
        try
        {
            _hostProc = HostWndProc;
            var wc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_hostProc),
                hInstance = hInst,
                lpszClassName = HostClassName
            };
            RegisterClassEx(ref wc);

            _overlayProc = (h, m, w, l) => DefWindowProc(h, m, w, l);
            _overlayBrush = CreateSolidBrush(0x003C28FF); // BGR：ROG 红 (255, 40, 60)
            var oc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_overlayProc),
                hInstance = hInst,
                hbrBackground = _overlayBrush,
                lpszClassName = OverlayClassName
            };
            RegisterClassEx(ref oc);

            _hwnd = CreateWindowEx(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, HostClassName, "AllyDeck MultiScreen", WS_POPUP,
                0, 0, 0, 0, 0, 0, hInst, 0);
            if (_hwnd == 0)
            {
                _log($"multiscreen host: CreateWindowEx failed {Marshal.GetLastPInvokeError()}");
                _ready.Set();
                return;
            }

            _winEventProc = OnWinEvent;
            uint flags = WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS;
            AddHook(SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, _winEventProc, 0, 0, flags));
            AddHook(SetWinEventHook(EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MOVESIZEEND, 0, _winEventProc, 0, 0, flags));
            AddHook(SetWinEventHook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_HIDE, 0, _winEventProc, 0, 0, flags));
            AddHook(SetWinEventHook(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED, 0, _winEventProc, 0, 0, flags));
            _log($"multiscreen host: started, hooks={_hooks.Count}");
        }
        catch (Exception ex)
        {
            _log($"multiscreen host: init failed {ex.Message}");
        }
        finally
        {
            _ready.Set();
        }

        while (GetMessage(out var msg, 0, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }

        foreach (var h in _hooks) UnhookWinEvent(h);
        _hooks.Clear();
        DestroyOverlay();
        if (_hwnd != 0) DestroyWindow(_hwnd);
        _hwnd = 0;
        UnregisterClass(HostClassName, hInst);
        UnregisterClass(OverlayClassName, hInst);
        if (_overlayBrush != 0) DeleteObject(_overlayBrush);
        _overlayBrush = 0;
    }

    private void AddHook(nint h)
    {
        if (h != 0) _hooks.Add(h);
    }

    private void OnWinEvent(nint hook, uint eventType, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd == 0 || idObject != OBJID_WINDOW || idChild != CHILDID_SELF) return;
        if (GetAncestor(hwnd, GA_ROOT) != hwnd) return; // 只关心顶层窗口
        try
        {
            WindowEvent?.Invoke(eventType, hwnd);
        }
        catch (Exception ex)
        {
            _log($"multiscreen host: window event handler failed {ex.Message}");
        }
    }

    private nint HostWndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            switch (msg)
            {
                case WM_DISPLAYCHANGE:
                    DisplayChangeSignal?.Invoke("displayChange");
                    break;
                case WM_DEVICECHANGE:
                    DisplayChangeSignal?.Invoke("deviceChange");
                    break;
                case WM_DPICHANGED:
                    DisplayChangeSignal?.Invoke("dpiChanged");
                    break;
                case WM_SETTINGCHANGE:
                    if ((int)wParam == SPI_SETWORKAREA) DisplayChangeSignal?.Invoke("workArea");
                    break;
                case WM_APP_FLASH:
                    ShowFlash();
                    return 0;
                case WM_TIMER:
                    if ((nuint)wParam == FlashTimerId)
                    {
                        KillTimer(hwnd, FlashTimerId);
                        DestroyOverlay();
                        return 0;
                    }
                    break;
                case WM_APP_STOP:
                    PostQuitMessage(0);
                    return 0;
            }
        }
        catch (Exception ex)
        {
            _log($"multiscreen host: wndproc {msg:X} failed {ex.Message}");
        }
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private void ShowFlash()
    {
        RectI rect = default;
        bool any = false;
        while (_flashQueue.TryDequeue(out var r))
        {
            rect = r; // 只显示最后一次请求
            any = true;
        }
        if (!any || rect.Width <= 0 || rect.Height <= 0) return;

        DestroyOverlay();
        const int thickness = 6;
        int x = rect.X - thickness, y = rect.Y - thickness, w = rect.Width + thickness * 2, h = rect.Height + thickness * 2;
        _overlay = CreateWindowEx(WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE,
            OverlayClassName, "", WS_POPUP, x, y, w, h, _hwnd, 0, GetModuleHandle(null), 0);
        if (_overlay == 0) return;

        SetLayeredWindowAttributes(_overlay, 0, 235, LWA_ALPHA);
        nint outer = CreateRectRgn(0, 0, w, h);
        nint inner = CreateRectRgn(thickness, thickness, w - thickness, h - thickness);
        CombineRgn(outer, outer, inner, RGN_DIFF);
        DeleteObject(inner);
        SetWindowRgn(_overlay, outer, true); // 系统接管 outer，不要再删除
        SetWindowPos(_overlay, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        SetTimer(_hwnd, FlashTimerId, 1000, 0);
    }

    private void DestroyOverlay()
    {
        if (_overlay != 0)
        {
            DestroyWindow(_overlay);
            _overlay = 0;
        }
    }

    public void Dispose()
    {
        if (_hwnd != 0) PostMessage(_hwnd, WM_APP_STOP, 0, 0);
        _thread?.Join(TimeSpan.FromSeconds(2));
        _thread = null;
        _ready.Dispose();
    }
}
