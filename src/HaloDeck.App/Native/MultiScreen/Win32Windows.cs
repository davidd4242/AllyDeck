using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using HaloDeck.Core.MultiScreen;
using static HaloDeck.App.Native.MultiScreen.MultiScreenNative;

namespace HaloDeck.App.Native.MultiScreen;

/// <summary>IWindowOps 的 Win32 实现。所有调用都在每屏 DPI 感知 v2 下进行（物理像素）。</summary>
internal sealed class Win32WindowOps : IWindowOps
{
    private readonly Func<long> _lastForeground;

    public Win32WindowOps(Func<long>? lastForeground = null)
    {
        _lastForeground = lastForeground ?? (() => 0);
    }

    public bool IsWindow(long hwnd) => hwnd != 0 && MultiScreenNative.IsWindow((nint)hwnd);
    public bool IsMinimized(long hwnd) => IsIconic((nint)hwnd);
    public bool IsMaximized(long hwnd) => IsZoomed((nint)hwnd);
    public bool IsVisible(long hwnd) => IsWindowVisible((nint)hwnd);
    public WindowCloak GetCloak(long hwnd) => ReadWindowCloak((nint)hwnd);
    public bool? IsOnCurrentVirtualDesktop(long hwnd) => MultiScreenNative.IsOnCurrentVirtualDesktop((nint)hwnd);

    // 在同步窗口操作前先探测消息泵，已挂起的游戏不会长期占用工作线程。
    public int CheckResponsive(long hwnd) =>
        SendMessageTimeout((nint)hwnd, 0 /* WM_NULL */, 0, 0, SMTO_ABORTIFHUNG | 0x0001 /* SMTO_BLOCK */,
            250, out _) != 0 ? 0 : LastErrorOr(PlacementEngine.ErrorTimeout);

    public int Restore(long hwnd)
    {
        if (!ForegroundGuard.TryAllow("Win32WindowOps.Restore")) return PlacementEngine.ErrorAccessDenied;
        ShowWindow((nint)hwnd, SW_RESTORE);
        // ShowWindow 返回此前可见性，调用方按实际状态判断是否需要再次还原。
        return 0;
    }

    public void ShowWithoutActivation(long hwnd)
    {
        const uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW;
        SetWindowPos((nint)hwnd, 0, 0, 0, 0, 0, flags);
    }

    public int Maximize(long hwnd)
    {
        if (!ForegroundGuard.TryAllow("Win32WindowOps.Maximize")) return PlacementEngine.ErrorAccessDenied;
        ShowWindow((nint)hwnd, SW_SHOWMAXIMIZED);
        return 0;
    }

    public RectI GetRect(long hwnd)
    {
        using var dpiScope = PerMonitorDpi();
        if (IsIconic((nint)hwnd))
        {
            var wp = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
            if (GetWindowPlacement((nint)hwnd, ref wp))
            {
                var r = wp.rcNormalPosition;
                var normal = RectI.FromLtrb(r.Left, r.Top, r.Right, r.Bottom);
                bool toolWindow = (ReadStyle(hwnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0;
                var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
                if (!GetMonitorInfo((nint)GetMonitor(hwnd), ref mi)) return toolWindow ? normal : default;
                var monitor = mi.rcMonitor;
                var work = mi.rcWork;
                return PlacementMath.NormalPositionToScreen(normal,
                    RectI.FromLtrb(monitor.Left, monitor.Top, monitor.Right, monitor.Bottom),
                    RectI.FromLtrb(work.Left, work.Top, work.Right, work.Bottom), toolWindow);
            }
        }
        return GetWindowRect((nint)hwnd, out var rc) ? RectI.FromLtrb(rc.Left, rc.Top, rc.Right, rc.Bottom) : default;
    }

    public long GetMonitor(long hwnd) => MonitorFromWindow((nint)hwnd, MONITOR_DEFAULTTONEAREST);

    public int GetDpiForMonitor(long monitor)
    {
        try
        {
            using var dpiScope = PerMonitorDpi();
            return MultiScreenNative.GetDpiForMonitor((nint)monitor, 0, out uint dx, out _) == 0 && dx > 0 ? (int)dx : 96;
        }
        catch
        {
            return 96;
        }
    }

    public int SetRect(long hwnd, RectI rect, bool frameChanged)
    {
        using var dpiScope = PerMonitorDpi();
        uint flags = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
        if (frameChanged) flags |= SWP_FRAMECHANGED;
        Marshal.SetLastPInvokeError(0);
        if (SetWindowPos((nint)hwnd, 0, rect.X, rect.Y, rect.Width, rect.Height, flags)) return 0;
        return LastErrorOr(31); // ERROR_GEN_FAILURE
    }

    public (uint Style, uint ExStyle) GetStyles(long hwnd)
        => (ReadStyle(hwnd, GWL_STYLE), ReadStyle(hwnd, GWL_EXSTYLE));

    private static uint ReadStyle(long hwnd, int index)
    {
        var value = GetWindowLongPtr((nint)hwnd, index);
        int error = Marshal.GetLastPInvokeError();
        if (value == 0 && error != 0) throw new System.ComponentModel.Win32Exception(error);
        return (uint)(long)value;
    }

    public int SetStyles(long hwnd, uint style, uint exStyle, Action checkActive)
    {
        MultiScreenNative.SetLastError(0);
        nint a = SetWindowLongPtr((nint)hwnd, GWL_STYLE, (nint)(int)style);
        int e1 = Marshal.GetLastPInvokeError();
        if (a == 0 && e1 != 0) return e1;
        checkActive();
        MultiScreenNative.SetLastError(0);
        nint b = SetWindowLongPtr((nint)hwnd, GWL_EXSTYLE, (nint)(int)exStyle);
        int e2 = Marshal.GetLastPInvokeError();
        if (b == 0 && e2 != 0) return e2;
        return 0;
    }

    public bool IsTargetElevated(long hwnd) => Win32Interop.IsWindowProcessElevated((nint)hwnd);

    public bool IsSelfElevated => Win32Interop.IsCurrentProcessElevated();

    /// <summary>
    /// 疑似独占全屏：Shell 报告“D3D 全屏运行中”，且该窗口是（或刚才是）前台窗口，并且正好盖满所在屏。
    /// </summary>
    public bool IsExclusiveFullscreen(long hwnd)
    {
        try
        {
            if (SHQueryUserNotificationState(out int state) != 0 || state != QUNS_RUNNING_D3D_FULL_SCREEN) return false;
            long fg = GetForegroundWindow();
            if (hwnd != fg && hwnd != _lastForeground()) return false;
            using var dpiScope = PerMonitorDpi();
            var rect = GetRect(hwnd);
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            if (!GetMonitorInfo(MonitorFromWindow((nint)hwnd, MONITOR_DEFAULTTONEAREST), ref mi)) return false;
            var b = RectI.FromLtrb(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
            return rect == b;
        }
        catch
        {
            return false;
        }
    }

    private static int LastErrorOr(int fallback)
    {
        int e = Marshal.GetLastPInvokeError();
        return e != 0 ? e : fallback;
    }
}

/// <summary>枚举顶层窗口、解析进程、取图标。</summary>
internal sealed class Win32WindowEnumerator
{
    private const int FseCacheMs = 1500;
    private readonly object _fseGate = new();
    private FseSessionSource _fseSource;
    private long _fseExpiresAt;
    private readonly object _iconGate = new();
    private readonly Dictionary<string, string?> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private const int IconCacheMax = 256;

    public sealed record RawWindow(WindowCandidate Candidate, long ProcessHandleOwnerPid, string? ExePath, bool IsUwp);

    public IReadOnlyList<long> EnumerateTopLevel()
    {
        var list = new List<long>();
        EnumWindowsProc proc = (h, _) =>
        {
            list.Add(h);
            return true;
        };
        EnumWindows(proc, 0);
        GC.KeepAlive(proc);
        return list;
    }

    /// <summary>读取一个顶层窗口的原始属性。UWP 外框会解析出真实进程。</summary>
    public RawWindow? Read(long hwnd, Dictionary<int, string?>? exeCache = null)
    {
        nint h = (nint)hwnd;
        if (!MultiScreenNative.IsWindow(h)) return null;
        GetWindowThreadProcessId(h, out uint pid);
        string cls = ReadClass(h);
        string title = ReadTitle(h);
        uint style = (uint)(long)GetWindowLongPtr(h, GWL_STYLE);
        uint ex = (uint)(long)GetWindowLongPtr(h, GWL_EXSTYLE);
        var cloak = ReadWindowCloak(h);
        bool hasShellFlag = cloak != WindowCloak.Unknown && (cloak & WindowCloak.Shell) != 0;

        int realPid = (int)pid;
        bool uwp = string.Equals(cls, WindowFilter.UwpFrameClass, StringComparison.Ordinal);
        bool hasLiveUwpContent = false;
        if (uwp)
        {
            int child = FindUwpCorePid(h, (int)pid, requireLiveContent: hasShellFlag);
            if (child > 0)
            {
                realPid = child;
                hasLiveUwpContent = true;
            }
        }

        string? exe = ResolveExe(realPid, exeCache);
        string procName = ReadProcessName(realPid, exe);

        var cand = new WindowCandidate
        {
            Handle = hwnd,
            Title = title,
            ClassName = cls,
            ProcessId = realPid,
            ProcessName = procName,
            IsVisible = IsWindowVisible(h),
            Style = style,
            ExStyle = ex,
            HasOwner = GetWindow(h, GW_OWNER) != 0,
            Cloak = cloak,
            IsOnCurrentVirtualDesktop = hasShellFlag ? IsOnCurrentVirtualDesktop(h) : null,
            IsFseShell = GetFseShellSource(h, procName, style) != FseSessionSource.None,
            HasLiveUwpContent = hasLiveUwpContent
        };
        return new RawWindow(cand, pid, exe, uwp);
    }

    public FseSessionSource GetFseSessionSource(IReadOnlyList<long>? windows = null, Dictionary<int, string?>? exeCache = null)
    {
        lock (_fseGate)
        {
            if (Environment.TickCount64 < _fseExpiresAt) return _fseSource;
            _fseSource = FindFseSessionSource(windows ?? EnumerateTopLevel(), exeCache ?? new Dictionary<int, string?>());
            _fseExpiresAt = Environment.TickCount64 + FseCacheMs;
            return _fseSource;
        }
    }

    private static FseSessionSource FindFseSessionSource(IReadOnlyList<long> windows, Dictionary<int, string?> exeCache)
    {
        // Shell 的窗口在其他应用占据前台时也能标识整个 FSE 会话。
        var session = FseSessionSource.None;
        foreach (long hwnd in windows)
        {
            nint h = (nint)hwnd;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == 0) continue;
            uint style = (uint)(long)GetWindowLongPtr(h, GWL_STYLE);
            var source = GetFseShellSource(h, ReadProcessName((int)pid, ResolveExe((int)pid, exeCache)), style);
            if (source == FseSessionSource.None && ReadClass(h) == WindowFilter.UwpFrameClass)
            {
                int child = FindUwpCorePid(h, (int)pid);
                if (child > 0) source = GetFseShellSource(h, ReadProcessName(child, ResolveExe(child, exeCache)), style);
            }
            if (source == FseSessionSource.Ft) return source;
            if (source == FseSessionSource.FullscreenShell) session = source;
        }
        return session;
    }

    private static FseSessionSource GetFseShellSource(nint hwnd, string processName, uint style)
    {
        var source = WindowFilter.GetFseShellSource(processName, style, coversMonitor: true);
        return source == FseSessionSource.FullscreenShell && !CoversMonitor(hwnd) ? FseSessionSource.None : source;
    }

    private static bool CoversMonitor(nint hwnd)
    {
        using var dpiScope = PerMonitorDpi();
        var monitor = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 0), ref monitor)) return false;
        var bounds = monitor.rcMonitor;
        bool Matches(RECT rect) => rect.Left == bounds.Left && rect.Top == bounds.Top &&
            rect.Right == bounds.Right && rect.Bottom == bounds.Bottom;
        return (DwmGetWindowBounds(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var rect, Marshal.SizeOf<RECT>()) == 0 && Matches(rect)) ||
            (GetWindowRect(hwnd, out rect) && Matches(rect));
    }

    private static string ReadProcessName(int pid, string? exe)
    {
        if (exe is not null) return Path.GetFileName(exe);
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            return process.ProcessName + ".exe";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return "";
        }
    }

    internal static int FindUwpCorePid(nint frame, int framePid, bool requireLiveContent = false)
    {
        int found = 0;
        EnumWindowsProc proc = (c, _) =>
        {
            if (string.Equals(ReadClass(c), WindowFilter.CoreWindowClass, StringComparison.Ordinal))
            {
                GetWindowThreadProcessId(c, out uint cpid);
                if ((int)cpid == framePid || cpid == 0) return true;
                if (requireLiveContent && (!IsWindowVisible(c) ||
                    (ReadWindowCloak(c) & ~(WindowCloak.Shell | WindowCloak.Inherited)) != WindowCloak.None))
                    return true;
                found = (int)cpid;
                return false;
            }
            return true;
        };
        EnumChildWindows(frame, proc, 0);
        GC.KeepAlive(proc);
        return found;
    }

    private static string? ResolveExe(int pid, Dictionary<int, string?>? cache)
    {
        if (pid <= 4) return null;
        if (cache is not null && cache.TryGetValue(pid, out var cached)) return cached;
        string? path = null;
        nint hp = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (hp != 0)
        {
            try
            {
                var buf = new char[1024];
                uint size = (uint)buf.Length;
                if (QueryFullProcessImageName(hp, 0, buf, ref size)) path = new string(buf, 0, (int)size);
            }
            finally
            {
                CloseHandle(hp);
            }
        }
        if (cache is not null) cache[pid] = path;
        return path;
    }

    public static string ReadTitle(nint h)
    {
        int len = GetWindowTextLength(h);
        if (len <= 0) return "";
        var buf = new char[Math.Min(len + 1, 1024)];
        int n = GetWindowText(h, buf, buf.Length);
        return n > 0 ? new string(buf, 0, n) : "";
    }

    public static string ReadClass(nint h)
    {
        var buf = new char[256];
        int n = GetClassName(h, buf, buf.Length);
        return n > 0 ? new string(buf, 0, n) : "";
    }

    private readonly object _nameGate = new();
    private readonly Dictionary<string, string> _nameCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>显示名：exe 的 FileDescription（如 "Google Chrome"），没有时用进程名。按 exe 路径缓存。</summary>
    public string GetDisplayName(string? exePath, string processName)
    {
        if (string.IsNullOrEmpty(exePath)) return ForegroundResolver.DisplayName(null, processName);
        lock (_nameGate)
        {
            if (_nameCache.TryGetValue(exePath, out var hit)) return hit;
        }
        string? desc = null;
        try
        {
            desc = System.Diagnostics.FileVersionInfo.GetVersionInfo(exePath).FileDescription;
        }
        catch
        {
            // WindowsApps 等目录可能拒绝访问
        }
        string name = ForegroundResolver.DisplayName(desc, processName);
        lock (_nameGate)
        {
            if (_nameCache.Count >= IconCacheMax) _nameCache.Clear();
            _nameCache[exePath] = name;
        }
        return name;
    }

    /// <summary>32px PNG 图标（data URI），按 exe 路径缓存；取不到 exe 图标时退回窗口图标（按 hwnd 缓存）。</summary>
    public string? GetIconDataUri(long hwnd, string? exePath)
    {
        if (!string.IsNullOrEmpty(exePath))
        {
            lock (_iconGate)
            {
                if (_iconCache.TryGetValue(exePath, out var hit)) return hit;
            }
        }

        string? uri = null;
        try
        {
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                using var icon = Icon.ExtractAssociatedIcon(exePath);
                if (icon is not null) uri = ToPngDataUri(icon);
            }
        }
        catch
        {
            // WindowsApps 等目录可能拒绝访问，退回窗口图标
        }

        if (uri is null)
        {
            try
            {
                nint hIcon = 0;
                SendMessageTimeout((nint)hwnd, WM_GETICON, ICON_BIG, 0, SMTO_ABORTIFHUNG, 100, out hIcon);
                if (hIcon == 0) SendMessageTimeout((nint)hwnd, WM_GETICON, ICON_SMALL2, 0, SMTO_ABORTIFHUNG, 100, out hIcon);
                if (hIcon == 0) hIcon = GetClassLongPtr((nint)hwnd, GCLP_HICON);
                if (hIcon != 0)
                {
                    // FromHandle 不接管句柄，不能 Dispose 原图标；复制一份再用
                    using var copy = (Icon)Icon.FromHandle(hIcon).Clone();
                    uri = ToPngDataUri(copy);
                }
            }
            catch
            {
                uri = null;
            }
        }

        // HWND 可在异步读取图标期间被回收；只为可识别的程序缓存图标。
        if (!string.IsNullOrEmpty(exePath))
        {
            lock (_iconGate)
            {
                if (_iconCache.Count >= IconCacheMax) _iconCache.Clear();
                _iconCache[exePath] = uri;
            }
        }
        return uri;
    }

    private static string ToPngDataUri(Icon icon)
    {
        using var src = icon.ToBitmap();
        using var bmp = new Bitmap(24, 24, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, new Rectangle(0, 0, 24, 24));
        }
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
    }
}
