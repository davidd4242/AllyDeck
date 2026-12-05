using System.Text.Json.Serialization;

namespace HaloDeck.Core.MultiScreen;

/// <summary>整数矩形（物理像素，虚拟桌面坐标）。</summary>
public readonly record struct RectI(int X, int Y, int Width, int Height)
{
    [JsonIgnore] public int Right => X + Width;
    [JsonIgnore] public int Bottom => Y + Height;
    [JsonIgnore] public long Area => (long)Math.Max(0, Width) * Math.Max(0, Height);

    public static RectI FromLtrb(int left, int top, int right, int bottom) => new(left, top, right - left, bottom - top);

    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}

/// <summary>放置方式。</summary>
public enum PlacementMode
{
    Keep,
    Maximize,
    Borderless
}

/// <summary>多屏业务错误码（契约 §0.1）。</summary>
public static class MsErrorCodes
{
    public const string ElevationRequired = "ElevationRequired";
    public const string ExclusiveFullscreen = "ExclusiveFullscreen";
    public const string WindowGone = "WindowGone";
    public const string DisplayGone = "DisplayGone";
    public const string MoveTimeout = "MoveTimeout";
    public const string WindowCloaked = "WindowCloaked";
    public const string WindowOnOtherDesktop = "WindowOnOtherDesktop";
    public const string NotFound = "NotFound";
    public const string InvalidRule = "InvalidRule";
    public const string TopologyFailed = "TopologyFailed";
    public const string Unknown = "Unknown";
}

public static class PlacementModes
{
    public static string ToWire(PlacementMode mode) => mode switch
    {
        PlacementMode.Maximize => "maximize",
        PlacementMode.Borderless => "borderless",
        _ => "keep"
    };

    public static bool TryParse(string? value, out PlacementMode mode)
    {
        switch ((value ?? "keep").Trim().ToLowerInvariant())
        {
            case "":
            case "keep":
                mode = PlacementMode.Keep;
                return true;
            case "maximize":
                mode = PlacementMode.Maximize;
                return true;
            case "borderless":
                mode = PlacementMode.Borderless;
                return true;
            default:
                mode = PlacementMode.Keep;
                return false;
        }
    }
}

/// <summary>hwnd 的字符串表示（契约：十六进制 "0x1A2B"）。</summary>
public static class HwndText
{
    public static string Format(long hwnd) => "0x" + hwnd.ToString("X");

    public static bool TryParse(string? text, out long hwnd)
    {
        hwnd = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = text.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return long.TryParse(s.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out hwnd) && hwnd != 0;
        }
        return long.TryParse(s, out hwnd) && hwnd != 0;
    }
}

// ───────────── 显示器 ─────────────

/// <summary>QueryDisplayConfig 的一个活动路径（目标 = 一块物理显示器）。</summary>
public sealed record DisplayTargetRaw
{
    /// <summary>源的唯一键（适配器 LUID + 源 ID）。多个目标共用同一个源 = 镜像。</summary>
    public string SourceKey { get; init; } = "";
    /// <summary>源对应的 GDI 设备名（\\.\DISPLAYn），用于和 HMONITOR 对上。</summary>
    public string GdiDeviceName { get; init; } = "";
    /// <summary>DISPLAYCONFIG_TARGET_DEVICE_NAME.monitorDevicePath。</summary>
    public string MonitorDevicePath { get; init; } = "";
    public string FriendlyName { get; init; } = "";
    public ushort? EdidManufactureId { get; init; }
    public ushort? EdidProductCodeId { get; init; }
    /// <summary>DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY 原始值。</summary>
    public uint OutputTechnology { get; init; }
    public double? RefreshRateHz { get; init; }
}

/// <summary>EnumDisplayMonitors + GetMonitorInfo + GetDpiForMonitor 的一项。</summary>
public sealed record MonitorRaw
{
    public long Handle { get; init; }
    public string GdiDeviceName { get; init; } = "";
    public RectI Bounds { get; init; }
    public RectI WorkArea { get; init; }
    public bool IsPrimary { get; init; }
    public int Dpi { get; init; } = 96;
}

public sealed record MirrorTarget(string Id, string Name, bool IsInternal);

/// <summary>一块逻辑屏（契约 §1.1 Display）。</summary>
public sealed record DisplayInfo
{
    public string Id { get; init; } = "";
    public string? EdidKey { get; init; }
    public int Index { get; init; }
    public string Name { get; init; } = "";
    public string GdiDeviceName { get; init; } = "";
    public bool IsInternal { get; init; }
    public bool IsPrimary { get; init; }
    public bool Mirrored { get; init; }
    public IReadOnlyList<MirrorTarget> MirrorTargets { get; init; } = Array.Empty<MirrorTarget>();
    public RectI Bounds { get; init; }
    public RectI WorkArea { get; init; }
    public int Dpi { get; init; } = 96;
    public double Scale { get; init; } = 1.0;
    public int? RefreshRateHz { get; init; }

    /// <summary>该逻辑屏包含的 HMONITOR（镜像跨适配器时可能多个）。不序列化。</summary>
    [JsonIgnore] public IReadOnlyList<long> MonitorHandles { get; init; } = Array.Empty<long>();

    /// <summary>屏内全部物理显示器的稳定 ID（含主 ID）。不序列化。</summary>
    [JsonIgnore] public IReadOnlyList<string> AllTargetIds { get; init; } = Array.Empty<string>();
    [JsonIgnore] public IReadOnlyList<string> AllEdidKeys { get; init; } = Array.Empty<string>();
}

/// <summary>msGetDisplays / msDisplaysChanged 的载荷。</summary>
public sealed record DisplaySnapshot
{
    public IReadOnlyList<DisplayInfo> Displays { get; init; } = Array.Empty<DisplayInfo>();
    public int DisplayCount => Displays.Count;
    public bool Mirrored => Displays.Any(d => d.Mirrored);
    public bool CanExtend => Mirrored;

    public static DisplaySnapshot Empty { get; } = new();

    /// <summary>用于“内容没有实际变化时不发”的比较签名。</summary>
    public string Signature() => string.Join("|", Displays.Select(d =>
        $"{d.Id}:{d.Index}:{d.Bounds}:{d.WorkArea}:{d.Dpi}:{d.IsPrimary}:{d.Mirrored}:{d.RefreshRateHz}:{string.Join(",", d.AllTargetIds)}"));

    public DisplayInfo? FindById(string? id)
        => string.IsNullOrEmpty(id) ? null : Displays.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase))
           ?? Displays.FirstOrDefault(d => d.AllTargetIds.Any(t => string.Equals(t, id, StringComparison.OrdinalIgnoreCase)));

    public DisplayInfo? FindByMonitor(long monitorHandle)
        => monitorHandle == 0 ? null : Displays.FirstOrDefault(d => d.MonitorHandles.Contains(monitorHandle));
}

public interface IDisplaySource
{
    IReadOnlyList<DisplayTargetRaw> QueryTargets();
    IReadOnlyList<MonitorRaw> QueryMonitors();
}

// ───────────── 窗口 ─────────────

[Flags]
public enum WindowCloak : uint
{
    None = 0,
    App = 1,
    Shell = 2,
    Inherited = 4,
    Unknown = uint.MaxValue
}

/// <summary>EnumWindows 枚举到的一个顶层窗口的原始属性（过滤前）。</summary>
public sealed record WindowCandidate
{
    public long Handle { get; init; }
    public string Title { get; init; } = "";
    public string ClassName { get; init; } = "";
    public int ProcessId { get; init; }
    /// <summary>窗口所属进程名（带 .exe）；UWP 外框是 ApplicationFrameHost.exe。</summary>
    public string ProcessName { get; init; } = "";
    public bool IsVisible { get; init; }
    public uint Style { get; init; }
    public uint ExStyle { get; init; }
    public bool HasOwner { get; init; }
    public WindowCloak Cloak { get; init; }
    public bool? IsOnCurrentVirtualDesktop { get; init; }
    public bool IsFseShell { get; init; }
    public bool HasLiveUwpContent { get; init; }
}

/// <summary>契约 §1.2 WindowInfo。</summary>
public sealed record WindowInfo
{
    public string Hwnd { get; init; } = "";
    public string Title { get; init; } = "";
    /// <summary>显示名：exe 的 FileDescription，没有时用进程名去掉 .exe。</summary>
    public string Name { get; init; } = "";
    public string ProcessName { get; init; } = "";
    public int ProcessId { get; init; }
    public string? ExePath { get; init; }
    public string? Icon { get; init; }
    public string? DisplayId { get; init; }
    public string State { get; init; } = "normal";
    public RectI Bounds { get; init; }
    public bool IsElevated { get; init; }
    public bool CanMove { get; init; }
    public bool ExclusiveFullscreen { get; init; }
    public bool IsBorderless { get; init; }
    public bool IsUwp { get; init; }

    [JsonIgnore] public long Handle { get; init; }
}

// ───────────── 规则 ─────────────

public sealed class MultiScreenRule
{
    public string Id { get; set; } = "";
    public string ProcessName { get; set; } = "";
    public string? TitleContains { get; set; }
    public string DisplayId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? DisplayEdidKey { get; set; }
    public string Mode { get; set; } = "keep";
    public bool Enabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    internal long Revision { get; set; }

    public MultiScreenRule Clone() => (MultiScreenRule)MemberwiseClone();
}

/// <summary>返回给前端的规则视图（带只读 status）。</summary>
public sealed record RuleView
{
    public string Id { get; init; } = "";
    public string ProcessName { get; init; } = "";
    public string? TitleContains { get; init; }
    public string DisplayId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string? DisplayEdidKey { get; init; }
    public string Mode { get; init; } = "keep";
    public bool Enabled { get; init; }
    public string Status { get; init; } = "active";
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}

public static class RuleStatuses
{
    public const string Active = "active";
    public const string WaitingDisplay = "waitingDisplay";
    public const string Disabled = "disabled";
}

/// <summary>PlacementEngine 的结果。</summary>
public sealed record PlacementResult
{
    public bool Ok { get; init; }
    public string? ErrorCode { get; init; }
    public string? Message { get; init; }
    public RectI? Bounds { get; init; }

    public static PlacementResult Success(RectI bounds) => new() { Ok = true, Bounds = bounds };
    public static PlacementResult Fail(string code, string message) => new() { Ok = false, ErrorCode = code, Message = message };
}

/// <summary>“当前程序”的选取逻辑（纯逻辑）。</summary>
public static class ForegroundResolver
{
    public const string SourceCurrent = "current";
    public const string SourceLast = "last";
    public const string SourceZOrder = "zorder";

    /// <summary>
    /// 1) 当前前台合格 → current；2) 跟踪到的最近合格前台仍有效 → last；
    /// 3) Z 序里第一个合格窗口（优先未最小化）→ zorder；4) 都没有 → null（桌面）。
    /// </summary>
    public static (long Hwnd, string Source)? Pick(
        long current, Func<long, bool> isEligible, long lastTracked,
        IEnumerable<(long Hwnd, bool Minimized)> zOrderEligible)
    {
        if (current != 0 && isEligible(current)) return (current, SourceCurrent);
        if (lastTracked != 0 && lastTracked != current && isEligible(lastTracked)) return (lastTracked, SourceLast);
        var list = zOrderEligible.ToList();
        var pick = list.FirstOrDefault(w => !w.Minimized);
        if (pick.Hwnd == 0) pick = list.FirstOrDefault();
        return pick.Hwnd != 0 ? (pick.Hwnd, SourceZOrder) : null;
    }

    /// <summary>显示名：FileDescription 优先（去空白），否则进程名去掉 .exe。</summary>
    public static string DisplayName(string? fileDescription, string? processName)
    {
        if (!string.IsNullOrWhiteSpace(fileDescription)) return fileDescription.Trim();
        string p = (processName ?? "").Trim();
        return p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p[..^4] : p;
    }
}
