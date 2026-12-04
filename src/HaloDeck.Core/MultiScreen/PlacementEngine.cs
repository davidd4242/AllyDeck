namespace HaloDeck.Core.MultiScreen;

/// <summary>放置相关的纯计算。</summary>
public static class PlacementMath
{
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
    bool IsMinimized(long hwnd);
    bool IsMaximized(long hwnd);
    int Restore(long hwnd);
    int Maximize(long hwnd);
    RectI GetRect(long hwnd);
    long GetMonitor(long hwnd);
    int GetDpiForMonitor(long monitor);
    int SetRect(long hwnd, RectI rect, bool frameChanged);
    (uint Style, uint ExStyle) GetStyles(long hwnd);
    int SetStyles(long hwnd, uint style, uint exStyle);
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

    private const uint BorderStyleMask = 0x00C00000 /*CAPTION*/ | 0x00040000 /*THICKFRAME*/ | 0x00020000 /*MINIMIZEBOX*/ | 0x00010000 /*MAXIMIZEBOX*/ | 0x00080000 /*SYSMENU*/;
    private const uint BorderExStyleMask = 0x00000001 /*DLGMODALFRAME*/ | 0x00000200 /*CLIENTEDGE*/ | 0x00020000 /*STATICEDGE*/ | 0x00000100 /*WINDOWEDGE*/;

    private readonly IWindowOps _ops;
    private readonly object _gate = new();
    private readonly Dictionary<long, (uint Style, uint ExStyle, RectI Rect)> _borderless = new();

    public PlacementEngine(IWindowOps ops) => _ops = ops;

    public bool IsBorderless(long hwnd)
    {
        lock (_gate) return _borderless.ContainsKey(hwnd);
    }

    public void Forget(long hwnd)
    {
        lock (_gate) _borderless.Remove(hwnd);
    }

    /// <summary>移动前的检查（不动窗口）。返回 null 表示可以移动。</summary>
    public PlacementResult? Precheck(long hwnd, DisplayInfo? target)
    {
        if (hwnd == 0 || !_ops.IsWindow(hwnd)) return PlacementResult.Fail(MsErrorCodes.WindowGone, "窗口已关闭");
        if (target is null) return PlacementResult.Fail(MsErrorCodes.DisplayGone, "目标屏幕未连接");
        if (_ops.IsTargetElevated(hwnd) && !_ops.IsSelfElevated)
            return PlacementResult.Fail(MsErrorCodes.ElevationRequired, "目标程序以管理员身份运行，AllyDeck 未提权，无法移动它的窗口");
        if (_ops.IsExclusiveFullscreen(hwnd))
            return PlacementResult.Fail(MsErrorCodes.ExclusiveFullscreen, "目标程序处于独占全屏");
        return null;
    }

    public PlacementResult Move(long hwnd, DisplayInfo? target, PlacementMode mode)
    {
        var pre = Precheck(hwnd, target);
        if (pre is not null) return pre;
        var display = target!;

        lock (_gate)
        {
            try
            {
                return MoveCore(hwnd, display, mode);
            }
            catch (Exception ex)
            {
                return _ops.IsWindow(hwnd)
                    ? PlacementResult.Fail(MsErrorCodes.Unknown, ex.Message)
                    : PlacementResult.Fail(MsErrorCodes.WindowGone, "窗口已关闭");
            }
        }
    }

    private PlacementResult MoveCore(long hwnd, DisplayInfo display, PlacementMode mode)
    {
        // 之前由 AllyDeck 设为无边框的窗口：非 borderless 模式先还原样式
        bool wasBorderless = _borderless.TryGetValue(hwnd, out var saved);
        if (wasBorderless && mode != PlacementMode.Borderless)
        {
            int e = _ops.SetStyles(hwnd, saved.Style, saved.ExStyle);
            if (e != 0) return MapError(hwnd, e);
            _borderless.Remove(hwnd);
        }

        // 1) 还原最小化 / 最大化
        if (_ops.IsMinimized(hwnd) || _ops.IsMaximized(hwnd))
        {
            int e = _ops.Restore(hwnd);
            if (e != 0) return MapError(hwnd, e);
        }

        // 2) DPI 换算 + 目标矩形
        // 无边框窗口还原时用进入无边框前记下的矩形（DPI 按当前所在屏近似）
        RectI current = wasBorderless && mode != PlacementMode.Borderless ? saved.Rect : _ops.GetRect(hwnd);
        int fromDpi = _ops.GetDpiForMonitor(_ops.GetMonitor(hwnd));

        RectI keepRect = PlacementMath.KeepTarget(current, fromDpi, display);

        if (mode == PlacementMode.Borderless)
        {
            if (!wasBorderless)
            {
                var (style, ex) = _ops.GetStyles(hwnd);
                _borderless[hwnd] = (style, ex, current);
                int se = _ops.SetStyles(hwnd, style & ~BorderStyleMask, ex & ~BorderExStyleMask);
                if (se != 0)
                {
                    _borderless.Remove(hwnd);
                    return MapError(hwnd, se);
                }
            }
            int e = _ops.SetRect(hwnd, display.Bounds, frameChanged: true);
            if (e != 0) return MapError(hwnd, e);
            return PlacementResult.Success(display.Bounds);
        }

        // 3) SetWindowPos 到目标屏（keep / maximize 都先移过去，最大化才会落在目标屏）
        int err = _ops.SetRect(hwnd, keepRect, frameChanged: wasBorderless);
        if (err != 0) return MapError(hwnd, err);

        if (mode == PlacementMode.Maximize)
        {
            int me = _ops.Maximize(hwnd);
            if (me != 0) return MapError(hwnd, me);
            return PlacementResult.Success(_ops.GetRect(hwnd));
        }

        // keep：每屏 DPI 感知的程序收到 WM_DPICHANGED 后会自己改尺寸；按实际尺寸再居中 / 夹到工作区一次
        RectI after = _ops.GetRect(hwnd);
        if (after != keepRect && after.Width > 0 && after.Height > 0)
        {
            RectI fixedRect = PlacementMath.CenterInWorkArea(after.Width, after.Height, display.WorkArea);
            if (fixedRect != after)
            {
                int e2 = _ops.SetRect(hwnd, fixedRect, frameChanged: false);
                if (e2 != 0) return MapError(hwnd, e2);
                after = _ops.GetRect(hwnd);
            }
        }
        return PlacementResult.Success(after);
    }

    private PlacementResult MapError(long hwnd, int win32Error)
    {
        if (!_ops.IsWindow(hwnd) || win32Error == ErrorInvalidWindowHandle)
            return PlacementResult.Fail(MsErrorCodes.WindowGone, "窗口已关闭");
        if (win32Error == ErrorAccessDenied)
            return PlacementResult.Fail(MsErrorCodes.ElevationRequired, "访问被拒绝（目标程序权限更高），请以管理员身份运行 AllyDeck");
        return PlacementResult.Fail(MsErrorCodes.Unknown, $"Win32 错误 {win32Error}");
    }
}
