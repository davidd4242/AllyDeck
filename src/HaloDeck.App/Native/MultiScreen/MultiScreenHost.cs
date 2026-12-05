using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using HaloDeck.Core.MultiScreen;
using static HaloDeck.App.Native.MultiScreen.MultiScreenNative;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("HaloDeck.Tests")]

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
    private readonly object _lifetime = new();
    private volatile bool _stopping;
    private Thread? _thread;
    private nint _hwnd;
    private nint _overlay;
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

    public void Start()
    {
        lock (_lifetime)
        {
            if (_stopping || _thread is not null) return;
            var thread = new Thread(Run) { IsBackground = true, Name = "AllyDeck.MultiScreen" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            _thread = thread;
        }
    }

    public void Flash(RectI rect)
    {
        lock (_lifetime)
        {
            if (_stopping || _hwnd == 0) return;
            _flashQueue.Enqueue(rect);
            PostMessage(_hwnd, WM_APP_FLASH, 0, 0);
        }
    }

    private void Run()
    {
        nint hInst = 0, brush = 0, hwnd = 0;
        bool hostRegistered = false, overlayRegistered = false;
        try
        {
            if (_stopping) return;
            using var dpi = PerMonitorDpi();
            hInst = GetModuleHandle(null);
            _hostProc = HostWndProc;
            var wc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_hostProc),
                hInstance = hInst,
                lpszClassName = HostClassName
            };
            hostRegistered = RegisterClassEx(ref wc) != 0;
            if (!hostRegistered) throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());

            _overlayProc = (h, m, w, l) => DefWindowProc(h, m, w, l);
            brush = CreateSolidBrush(0x003C28FF); // BGR：ROG 红 (255, 40, 60)
            var oc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_overlayProc),
                hInstance = hInst,
                hbrBackground = brush,
                lpszClassName = OverlayClassName
            };
            overlayRegistered = RegisterClassEx(ref oc) != 0;
            if (!overlayRegistered) throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());

            hwnd = CreateWindowEx(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, HostClassName, "AllyDeck MultiScreen", WS_POPUP,
                0, 0, 0, 0, 0, 0, hInst, 0);
            if (hwnd == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
            lock (_lifetime)
            {
                if (_stopping) return;
                _hwnd = hwnd;
            }

            _winEventProc = (hook, type, window, obj, child, thread, time) => OnWindowEvent(type, window, obj, child);
            uint flags = WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS;
            AddHook(SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, _winEventProc, 0, 0, flags));
            AddHook(SetWinEventHook(EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MOVESIZEEND, 0, _winEventProc, 0, 0, flags));
            AddHook(SetWinEventHook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_HIDE, 0, _winEventProc, 0, 0, flags));
            AddHook(SetWinEventHook(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED, 0, _winEventProc, 0, 0, flags));
            _log($"multiscreen host: started, hooks={_hooks.Count}");
            WindowEvent?.Invoke(EVENT_SYSTEM_FOREGROUND, GetForegroundWindow());
            DisplayChangeSignal?.Invoke("startup");
            while (!_stopping && GetMessage(out var msg, 0, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
        catch (Exception ex)
        {
            _log($"multiscreen host: {ex.Message}");
        }
        finally
        {
            foreach (var h in _hooks) UnhookWinEvent(h);
            _hooks.Clear();
            lock (_lifetime) _hwnd = 0;
            DestroyOverlay();
            if (hwnd != 0) DestroyWindow(hwnd);
            if (overlayRegistered) UnregisterClass(OverlayClassName, hInst);
            else if (brush != 0) DeleteObject(brush);
            if (hostRegistered) UnregisterClass(HostClassName, hInst);
        }
    }

    private void AddHook(nint h)
    {
        if (h != 0) _hooks.Add(h);
    }

    internal void OnWindowEvent(uint eventType, nint hwnd, int idObject, int idChild)
    {
        if (hwnd == 0 || idObject != OBJID_WINDOW || idChild != CHILDID_SELF) return;
        if (eventType != EVENT_OBJECT_DESTROY && GetAncestor(hwnd, GA_ROOT) != hwnd) return;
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
        if (!ForegroundGuard.TryAllow("MultiScreenHost.ShowFlash")) return;

        DestroyOverlay();
        const int thickness = 6;
        int x = rect.X - thickness, y = rect.Y - thickness, w = rect.Width + thickness * 2, h = rect.Height + thickness * 2;
        _overlay = CreateWindowEx(WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE,
            OverlayClassName, "", WS_POPUP, x, y, w, h, _hwnd, 0, GetModuleHandle(null), 0);
        if (_overlay == 0) return;

        SetLayeredWindowAttributes(_overlay, 0, 235, LWA_ALPHA);
        nint outer = CreateRectRgn(0, 0, w, h);
        nint inner = CreateRectRgn(thickness, thickness, w - thickness, h - thickness);
        if (!TrySetOutline(_overlay, outer, inner))
        {
            DestroyOverlay();
            return;
        }
        if (!ForegroundGuard.TryAllow("MultiScreenHost.ShowFlash.Topmost"))
        {
            DestroyOverlay();
            return;
        }
        SetWindowPos(_overlay, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        SetTimer(_hwnd, FlashTimerId, 1000, 0);
    }

    // 接手两个 HRGN；成功时系统取得 outer，失败时调用方也无需回收。
    internal static bool TrySetOutline(nint window, nint outer, nint inner)
        => TrySetOutline(
            window,
            outer,
            inner,
            static (dst, src1, src2, mode) => CombineRgn(dst, src1, src2, mode),
            static (hwnd, rgn, redraw) => SetWindowRgn(hwnd, rgn, redraw),
            static obj => { _ = DeleteObject(obj); });

    internal static bool TrySetOutline(
        nint window,
        nint outer,
        nint inner,
        Func<nint, nint, nint, int, int> combineRgn,
        Func<nint, nint, bool, int> setWindowRgn,
        Action<nint> deleteObject)
    {
        bool transferred = outer != 0 && inner != 0 && combineRgn(outer, outer, inner, RGN_DIFF) != 0
            && setWindowRgn(window, outer, true) != 0;
        if (inner != 0) deleteObject(inner);
        if (!transferred && outer != 0) deleteObject(outer);
        return transferred;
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
        Thread? thread;
        lock (_lifetime)
        {
            _stopping = true;
            if (_hwnd != 0) PostMessage(_hwnd, WM_APP_STOP, 0, 0);
            thread = _thread;
        }
        thread?.Join();
    }
}
