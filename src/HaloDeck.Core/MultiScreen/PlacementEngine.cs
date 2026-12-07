using System.Diagnostics;

namespace HaloDeck.Core.MultiScreen;

/// <summary>放置相关的纯计算。</summary>
public static class PlacementMath
{
    public static RectI NormalPositionToScreen(RectI normal, RectI monitor, RectI work, bool toolWindow)
        => toolWindow ? normal : normal with { X = normal.X + work.X - monitor.X, Y = normal.Y + work.Y - monitor.Y };

    /// <summary>按 DPI 比例换算尺寸（物理像素）。</summary>
    public static (int Width, int Height) ScaleForDpi(int width, int height, int fromDpi, int toDpi)
    {
        if (fromDpi <= 0) fromDpi = 96;
        if (toDpi <= 0) toDpi = 96;
        if (fromDpi == toDpi) return (width, height);
        double f = (double)toDpi / fromDpi;
        return ((int)Math.Round(width * f), (int)Math.Round(height * f));
    }

    /// <summary>keep 模式：保持大小居中于工作区；放不下时等比缩小到工作区内。</summary>
    public static RectI CenterInWorkArea(int width, int height, RectI workArea)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (width > workArea.Width || height > workArea.Height)
        {
            double f = Math.Min((double)workArea.Width / width, (double)workArea.Height / height);
            width = Math.Max(1, Math.Min(workArea.Width, (int)Math.Floor(width * f + 1e-6)));
            height = Math.Max(1, Math.Min(workArea.Height, (int)Math.Floor(height * f + 1e-6)));
        }
        int x = workArea.X + (workArea.Width - width) / 2;
        int y = workArea.Y + (workArea.Height - height) / 2;
        return new RectI(x, y, width, height);
    }

    /// <summary>keep 模式目标矩形：先按 DPI 换算，再居中 / 缩放。</summary>
    public static RectI KeepTarget(RectI current, int fromDpi, DisplayInfo target)
    {
        var (w, h) = ScaleForDpi(current.Width, current.Height, fromDpi, target.Dpi);
        return CenterInWorkArea(w, h, target.WorkArea);
    }
}

/// <summary>PlacementEngine 依赖的 Win32 操作（App 层实现，测试用假实现）。返回值为 Win32 错误码，0 表示成功。</summary>
public interface IWindowOps
{
    bool IsWindow(long hwnd);
    int CheckResponsive(long hwnd);
    bool IsMinimized(long hwnd);
    bool IsMaximized(long hwnd);
    bool IsVisible(long hwnd);
    WindowCloak GetCloak(long hwnd);
    bool? IsOnCurrentVirtualDesktop(long hwnd);
    int Restore(long hwnd);
    void ShowWithoutActivation(long hwnd);
    int Maximize(long hwnd);
    RectI GetRect(long hwnd);
    long GetMonitor(long hwnd);
    int GetDpiForMonitor(long monitor);
    int SetRect(long hwnd, RectI rect, bool frameChanged);
    (uint Style, uint ExStyle) GetStyles(long hwnd);
    int SetStyles(long hwnd, uint style, uint exStyle, Action checkActive);
    bool IsTargetElevated(long hwnd);
    bool IsSelfElevated { get; }
    bool IsExclusiveFullscreen(long hwnd);
}

/// <summary>
/// 把窗口移到目标屏幕。顺序：还原最小化/最大化 → 按 DPI 换算尺寸 → SetWindowPos → 按模式最大化或设无边框样式。
/// </summary>
public sealed class PlacementEngine
{
    public const int ErrorAccessDenied = 5;
    public const int ErrorInvalidWindowHandle = 1400;
    public const int ErrorTimeout = 1460;

    private const uint BorderStyleMask = 0x00C00000 /*CAPTION*/ | 0x00040000 /*THICKFRAME*/ | 0x00020000 /*MINIMIZEBOX*/ | 0x00010000 /*MAXIMIZEBOX*/ | 0x00080000 /*SYSMENU*/;
    private const uint BorderExStyleMask = 0x00000001 /*DLGMODALFRAME*/ | 0x00000200 /*CLIENTEDGE*/ | 0x00020000 /*STATICEDGE*/ | 0x00000100 /*WINDOWEDGE*/;

    private readonly IWindowOps _ops;
    private readonly object _gate = new();
    private readonly Dictionary<long, WindowSlot> _windows = new();
    private readonly TimeSpan _timeout;

    private sealed record Original(uint Style, uint ExStyle, RectI Rect, int Dpi);

    private sealed class WindowSlot
    {
        public readonly SemaphoreSlim Turn = new(1, 1);
        public int Users;
        public volatile bool Destroyed;
        public volatile Original? Saved;
        public volatile bool Borderless;
    }

    public PlacementEngine(IWindowOps ops, TimeSpan? timeout = null)
    {
        _ops = ops;
        _timeout = timeout ?? TimeSpan.FromSeconds(3);
    }

    public bool IsBorderless(long hwnd)
    {
        lock (_gate) return _windows.TryGetValue(hwnd, out var slot) && slot.Borderless;
    }

    public bool HasSavedStyles(long hwnd)
    {
        lock (_gate) return _windows.TryGetValue(hwnd, out var slot) && slot.Saved is not null;
    }

    public void Forget(long hwnd)
    {
        lock (_gate)
        {
            if (_windows.Remove(hwnd, out var slot)) slot.Destroyed = true;
        }
    }

    /// <summary>移动前的检查（不动窗口）。返回 null 表示可以移动。</summary>
    public PlacementResult? Precheck(long hwnd, DisplayInfo? target, bool allowShellCloak = false)
    {
        if (hwnd == 0 || !_ops.IsWindow(hwnd)) return PlacementResult.Fail(MsErrorCodes.WindowGone, "窗口已关闭");
        if (target is null) return PlacementResult.Fail(MsErrorCodes.DisplayGone, "目标屏幕未连接");
        if (_ops.IsTargetElevated(hwnd) && !_ops.IsSelfElevated)
            return PlacementResult.Fail(MsErrorCodes.ElevationRequired, "目标程序以管理员身份运行，AllyDeck 未提权，无法移动它的窗口");
        var cloak = _ops.GetCloak(hwnd);
        var visibility = CheckCloak(hwnd, allowShellCloak, cloak, beforeMove: true);
        if (visibility is not null) return visibility;
        if (cloak == WindowCloak.None && _ops.IsExclusiveFullscreen(hwnd))
            return PlacementResult.Fail(MsErrorCodes.ExclusiveFullscreen, "目标程序处于独占全屏");
        return null;
    }

    public PlacementResult Move(long hwnd, DisplayInfo? target, PlacementMode mode, bool allowShellCloak = false)
        => MoveWhen(hwnd, mode, () => target, null, allowShellCloak)!;

    // 规则的状态判断与实际移动共用同一个 HWND 的执行顺序。null 表示排队期间决定已失效。
    public PlacementResult? MoveWhen(long hwnd, PlacementMode mode, Func<DisplayInfo?> selectTarget, Func<bool>? ruleIsCurrent,
        bool allowShellCloak = false)
    {
        long start = Stopwatch.GetTimestamp();
        TimeSpan Remaining()
        {
            var left = _timeout - Stopwatch.GetElapsedTime(start);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }

        WindowSlot slot;
        lock (_gate)
        {
            if (!_windows.TryGetValue(hwnd, out var existing))
            {
                existing = new WindowSlot();
                _windows.Add(hwnd, existing);
            }
            slot = existing;
            slot.Users++;
        }

        void ReleaseUser()
        {
            lock (_gate)
            {
                if (--slot.Users == 0 && slot.Saved is null && !slot.Destroyed) _windows.Remove(hwnd);
            }
        }

        if (!slot.Turn.Wait(Remaining()))
        {
            ReleaseUser();
            return TimedOut();
        }

        PlacementResult? Execute()
        {
            void CheckActive()
            {
                if (slot.Destroyed || !_ops.IsWindow(hwnd)) throw new System.ComponentModel.Win32Exception(ErrorInvalidWindowHandle);
                if (Remaining() == TimeSpan.Zero) throw new TimeoutException();
                if (ruleIsCurrent?.Invoke() == false) throw new OperationCanceledException();
            }

            try
            {
                CheckActive();
                var target = selectTarget();
                if (target is null && ruleIsCurrent is not null) return null;
                var pre = Precheck(hwnd, target, allowShellCloak);
                if (pre is not null) return pre;
                int error = _ops.CheckResponsive(hwnd);
                if (error != 0) return MapError(hwnd, error, allowShellCloak);
                var result = MoveCore(hwnd, target!, mode, slot, CheckActive, allowShellCloak);
                if (slot.Destroyed) return PlacementResult.Fail(MsErrorCodes.WindowGone, "窗口已关闭");
                return result;
            }
            catch (TimeoutException) { return TimeoutResult(); }
            catch (OperationCanceledException)
            {
                return ruleIsCurrent is not null ? null : PlacementResult.Fail(MsErrorCodes.Unknown, "窗口操作被取消");
            }
            catch (System.ComponentModel.Win32Exception ex) { return MapError(hwnd, ex.NativeErrorCode, allowShellCloak); }
            catch (Exception ex)
            {
                return _ops.IsWindow(hwnd)
                    ? PlacementResult.Fail(MsErrorCodes.Unknown, ex.Message)
                    : PlacementResult.Fail(MsErrorCodes.WindowGone, "窗口已关闭");
            }
        }

        // 超时只结束调用方的等待；已进入窗口过程的线程仍独占该 HWND。
        var work = Task.Factory.StartNew(() =>
        {
            try
            {
                var result = Execute();
                if (result?.ErrorCode == MsErrorCodes.WindowGone)
                {
                    lock (_gate)
                    {
                        // Destroy 钩子可能已经为复用的句柄移除了旧一代。
                        if (!slot.Destroyed)
                        {
                            slot.Destroyed = true;
                            _windows.Remove(hwnd);
                        }
                    }
                }
                return result;
            }
            finally
            {
                slot.Turn.Release();
                ReleaseUser();
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        return work.Wait(Remaining()) ? work.GetAwaiter().GetResult() : TimedOut();

        PlacementResult TimedOut() => slot.Destroyed || !_ops.IsWindow(hwnd)
            ? PlacementResult.Fail(MsErrorCodes.WindowGone, "窗口已关闭") : TimeoutResult();
    }

    private static PlacementResult TimeoutResult() => PlacementResult.Fail(MsErrorCodes.MoveTimeout, "等待窗口响应超时");

    private PlacementResult MoveCore(long hwnd, DisplayInfo display, PlacementMode mode, WindowSlot slot, Action check,
        bool allowShellCloak)
    {
        if (_ops.IsMinimized(hwnd) || _ops.IsMaximized(hwnd))
        {
            bool wasMinimized = _ops.IsMinimized(hwnd);
            check();
            int err = _ops.Restore(hwnd);
            if (err != 0) return MapError(hwnd, err, allowShellCloak);
            // WPF_RESTORETOMAXIMIZED：第一次还原只从最小化回到最大化。
            if (wasMinimized && !_ops.IsMinimized(hwnd) && _ops.IsMaximized(hwnd))
            {
                check();
                err = _ops.Restore(hwnd);
                if (err != 0) return MapError(hwnd, err, allowShellCloak);
            }
            if (_ops.IsMinimized(hwnd) || _ops.IsMaximized(hwnd)) return Unmet(hwnd, allowShellCloak);
        }
        else if (allowShellCloak && WindowFilter.IsShellCloak(_ops.GetCloak(hwnd)))
        {
            // FSE 可以在窗口已显示的情况下继续施加 cloak。
            check();
            _ops.ShowWithoutActivation(hwnd);
        }

        var before = _ops.GetRect(hwnd);
        if (before.Area == 0) return Unmet(hwnd, allowShellCloak);
        var saved = slot.Saved;
        int sourceDpi = saved?.Dpi ?? _ops.GetDpiForMonitor(_ops.GetMonitor(hwnd));
        var keep = PlacementMath.KeepTarget(saved?.Rect ?? before, sourceDpi, display);
        if (mode != PlacementMode.Borderless && saved is null)
            return Position(hwnd, display, mode, keep, false, check, allowShellCloak);

        // 写第一项样式之前保存完整状态。失败时回到本次操作之前的样式和矩形；
        // 长期保存的原始记录用于跨屏 DPI 换算，以及回滚失败后的下一次恢复。
        var beforeStyles = _ops.GetStyles(hwnd);
        var original = saved ?? new Original(beforeStyles.Style, beforeStyles.ExStyle, before, sourceDpi);
        bool wasBorderless = slot.Borderless;
        bool borderless = mode == PlacementMode.Borderless;
        uint style = borderless ? original.Style & ~BorderStyleMask : original.Style;
        uint exStyle = borderless ? original.ExStyle & ~BorderExStyleMask : original.ExStyle;
        check();
        slot.Saved = original;
        slot.Borderless = false;
        int error = _ops.SetStyles(hwnd, style, exStyle, check);
        var result = error == 0
            ? Position(hwnd, display, mode, keep, true, check, allowShellCloak)
            : MapError(hwnd, error, allowShellCloak);
        if (result.Ok && !HasBorderStyles(hwnd, style, exStyle)) result = Unmet(hwnd, allowShellCloak);
        if (result.Ok)
        {
            slot.Borderless = borderless;
            if (!borderless) slot.Saved = null;
        }
        else if (result.ErrorCode != MsErrorCodes.WindowGone)
        {
            check();
            if (_ops.IsMaximized(hwnd) && _ops.Restore(hwnd) != 0) return result;
            check();
            if (_ops.SetStyles(hwnd, beforeStyles.Style, beforeStyles.ExStyle, check) != 0) return result;
            check();
            if (_ops.SetRect(hwnd, before, frameChanged: true) == 0 && _ops.GetRect(hwnd) == before
                && HasBorderStyles(hwnd, beforeStyles.Style, beforeStyles.ExStyle))
            {
                slot.Saved = saved;
                slot.Borderless = wasBorderless;
            }
        }
        return result;
    }

    private PlacementResult Position(long hwnd, DisplayInfo display, PlacementMode mode, RectI keep, bool frameChanged,
        Action check, bool allowShellCloak)
    {
        check();
        int error = _ops.SetRect(hwnd, mode == PlacementMode.Borderless ? display.Bounds : keep, frameChanged);
        if (error != 0) return MapError(hwnd, error, allowShellCloak);
        if (mode == PlacementMode.Borderless) return Verify(hwnd, display, mode, check, allowShellCloak);
        if (mode == PlacementMode.Maximize)
        {
            if (!display.MonitorHandles.Contains(_ops.GetMonitor(hwnd))) return Unmet(hwnd, allowShellCloak);
            check();
            error = _ops.Maximize(hwnd);
        }
        else
        {
            var after = _ops.GetRect(hwnd);
            if (after != keep && after.Area > 0)
            {
                var centered = PlacementMath.CenterInWorkArea(after.Width, after.Height, display.WorkArea);
                if (after != centered)
                {
                    check();
                    error = _ops.SetRect(hwnd, centered, frameChanged: false);
                }
            }
        }
        if (error != 0) return MapError(hwnd, error, allowShellCloak);
        return Verify(hwnd, display, mode, check, allowShellCloak);
    }

    private PlacementResult Verify(long hwnd, DisplayInfo display, PlacementMode mode, Action check, bool allowShellCloak)
    {
        // 外壳可能在 SetWindowPos 返回后才更新 cloak；留出短暂的合成器处理时间。
        for (int attempt = 0; !allowShellCloak && attempt < 3 && _ops.GetCloak(hwnd) == WindowCloak.Shell; attempt++)
        {
            check();
            Thread.Sleep(50);
        }
        check();
        var rect = _ops.GetRect(hwnd);
        long monitor = _ops.GetMonitor(hwnd);
        bool matches = rect.Area > 0 && monitor != 0 && display.MonitorHandles.Contains(monitor) && !_ops.IsMinimized(hwnd);
        matches &= mode switch
        {
            PlacementMode.Borderless => rect == display.Bounds,
            PlacementMode.Maximize => _ops.IsMaximized(hwnd) && rect.X < display.Bounds.Right && rect.Right > display.Bounds.X
                && rect.Y < display.Bounds.Bottom && rect.Bottom > display.Bounds.Y,
            _ => !_ops.IsMaximized(hwnd) && rect == PlacementMath.CenterInWorkArea(rect.Width, rect.Height, display.WorkArea)
        };
        return matches && _ops.IsWindow(hwnd)
            ? CheckCloak(hwnd, allowShellCloak) ?? PlacementResult.Success(rect)
            : Unmet(hwnd, allowShellCloak);
    }

    private bool HasBorderStyles(long hwnd, uint style, uint exStyle)
    {
        var actual = _ops.GetStyles(hwnd);
        return ((actual.Style ^ style) & BorderStyleMask) == 0 && ((actual.ExStyle ^ exStyle) & BorderExStyleMask) == 0;
    }

    private PlacementResult Unmet(long hwnd, bool allowShellCloak) => _ops.IsWindow(hwnd)
        ? CheckCloak(hwnd, allowShellCloak) ?? PlacementResult.Fail(MsErrorCodes.Unknown, "窗口未达到请求的位置或状态")
        : PlacementResult.Fail(MsErrorCodes.WindowGone, "窗口已关闭");

    private PlacementResult? CheckCloak(long hwnd, bool allowShellCloak, WindowCloak? knownCloak = null, bool beforeMove = false)
    {
        var cloak = knownCloak ?? _ops.GetCloak(hwnd);
        if (cloak == WindowCloak.None && (beforeMove || _ops.IsVisible(hwnd))) return null;
        if (cloak == WindowCloak.Shell || (allowShellCloak && WindowFilter.IsShellCloak(cloak)))
        {
            bool? currentDesktop = _ops.IsOnCurrentVirtualDesktop(hwnd);
            if (currentDesktop == false)
                return PlacementResult.Fail(MsErrorCodes.WindowOnOtherDesktop, "请切换到目标窗口所在的虚拟桌面后再移屏");
            // 桌面模式继续允许尝试移动已确认在当前桌面的纯 Shell cloak 窗口，完成时仍需验证可见。
            if (allowShellCloak || (beforeMove && currentDesktop == true)) return null;
        }
        return PlacementResult.Fail(MsErrorCodes.WindowCloaked,
            "窗口仍被隐藏或可见性无法确认，请先在 Xbox 全屏体验或桌面中打开该窗口再重试");
    }

    private PlacementResult MapError(long hwnd, int win32Error, bool allowShellCloak)
    {
        if (!_ops.IsWindow(hwnd) || win32Error == ErrorInvalidWindowHandle)
            return PlacementResult.Fail(MsErrorCodes.WindowGone, "窗口已关闭");
        if (win32Error == ErrorTimeout) return TimeoutResult();
        if (win32Error == ErrorAccessDenied)
            return PlacementResult.Fail(MsErrorCodes.ElevationRequired, "访问被拒绝（目标程序权限更高），请以管理员身份运行 AllyDeck");
        return CheckCloak(hwnd, allowShellCloak)
            ?? PlacementResult.Fail(MsErrorCodes.Unknown, $"Win32 错误 {win32Error}");
    }
}
