using System.Security.Cryptography;
using System.Text;

namespace HaloDeck.Core.MultiScreen;

/// <summary>
/// 把 QueryDisplayConfig 的目标和 EnumDisplayMonitors 的显示器合成逻辑屏列表（纯逻辑，可测试）。
/// - 稳定 ID：显示器设备路径（monitorDevicePath）的哈希，不用 \\.\DISPLAYn。
/// - 镜像：多个目标共用同一个源，或多个 HMONITOR 的 bounds 完全相同 → 一块逻辑屏，mirrored = true。
/// - 序号：机身屏恒为 1，其余按位置从左到右、从上到下。
/// </summary>
public static class DisplayResolver
{
    // DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY
    public const uint OutputLvds = 6;
    public const uint OutputDisplayPortEmbedded = 11;
    public const uint OutputUdiEmbedded = 13;
    public const uint OutputInternal = 0x80000000;

    public const string InternalDefaultName = "内置屏幕";

    public static bool IsInternalTechnology(uint tech)
        => tech == OutputInternal || tech == OutputLvds || tech == OutputDisplayPortEmbedded || tech == OutputUdiEmbedded;

    public static string StableIdFromDevicePath(string devicePath)
    {
        string norm = (devicePath ?? "").Trim().ToLowerInvariant();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(norm));
        return "mon-" + Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
    }

    /// <summary>EDID 厂商码（QueryDisplayConfig 给出的是字节序交换后的值）解码为 3 个字母，加产品码。</summary>
    public static string? EdidKey(ushort? manufactureId, ushort? productCode)
    {
        if (manufactureId is null || productCode is null || manufactureId == 0) return null;
        ushort raw = manufactureId.Value;
        int v = ((raw & 0xFF) << 8) | (raw >> 8);
        char a = (char)('A' - 1 + ((v >> 10) & 0x1F));
        char b = (char)('A' - 1 + ((v >> 5) & 0x1F));
        char c = (char)('A' - 1 + (v & 0x1F));
        if (!char.IsAsciiLetterUpper(a) || !char.IsAsciiLetterUpper(b) || !char.IsAsciiLetterUpper(c)) return null;
        return $"{a}{b}{c}-{productCode.Value:X4}";
    }

    private sealed record TargetView(string Id, string? EdidKey, string Name, bool IsInternal, double? RefreshHz);

    public static DisplaySnapshot Resolve(IReadOnlyList<DisplayTargetRaw> targets, IReadOnlyList<MonitorRaw> monitors)
    {
        targets ??= Array.Empty<DisplayTargetRaw>();
        monitors ??= Array.Empty<MonitorRaw>();

        // 1) 按 bounds 合并 HMONITOR（跨适配器镜像时会出现 bounds 完全相同的多个 HMONITOR）。
        var groups = new List<List<MonitorRaw>>();
        foreach (var m in monitors.OrderBy(m => m.Bounds.X).ThenBy(m => m.Bounds.Y).ThenBy(m => m.GdiDeviceName, StringComparer.OrdinalIgnoreCase))
        {
            var g = groups.FirstOrDefault(x => x[0].Bounds == m.Bounds);
            if (g is null) groups.Add(new List<MonitorRaw> { m });
            else g.Add(m);
        }

        var built = new List<DisplayInfo>();
        foreach (var g in groups)
        {
            var gdiNames = g.Select(m => m.GdiDeviceName).ToList();
            var groupTargets = targets
                .Where(t => gdiNames.Any(n => string.Equals(n, t.GdiDeviceName, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var views = groupTargets.Select(t =>
            {
                string path = string.IsNullOrWhiteSpace(t.MonitorDevicePath) ? "gdi:" + t.GdiDeviceName + "#" + t.SourceKey : t.MonitorDevicePath;
                bool internalScreen = IsInternalTechnology(t.OutputTechnology);
                string name = !string.IsNullOrWhiteSpace(t.FriendlyName) ? t.FriendlyName.Trim()
                    : internalScreen ? InternalDefaultName : "";
                return new TargetView(StableIdFromDevicePath(path), EdidKey(t.EdidManufactureId, t.EdidProductCodeId), name, internalScreen, t.RefreshRateHz);
            })
            // 主目标：内置屏优先，其次按 ID 排序，保证同一组合每次结果一致
            .OrderByDescending(v => v.IsInternal).ThenBy(v => v.Id, StringComparer.Ordinal)
            .GroupBy(v => v.Id).Select(x => x.First())
            .ToList();

            var primaryMon = g.FirstOrDefault(m => m.IsPrimary) ?? g[0];
            var main = views.FirstOrDefault();
            bool mirrored = views.Count > 1 || g.Count > 1;
            string id = main?.Id ?? StableIdFromDevicePath("gdi:" + primaryMon.GdiDeviceName);
            double? hz = views.Select(v => v.RefreshHz).FirstOrDefault(h => h is > 0);

            built.Add(new DisplayInfo
            {
                Id = id,
                EdidKey = main?.EdidKey,
                Name = main?.Name ?? "",
                GdiDeviceName = primaryMon.GdiDeviceName,
                IsInternal = views.Any(v => v.IsInternal),
                IsPrimary = g.Any(m => m.IsPrimary),
                Mirrored = mirrored,
                MirrorTargets = mirrored
                    ? views.Select(v => new MirrorTarget(v.Id, string.IsNullOrEmpty(v.Name) ? (v.IsInternal ? InternalDefaultName : "") : v.Name, v.IsInternal)).ToList()
                    : Array.Empty<MirrorTarget>(),
                Bounds = primaryMon.Bounds,
                WorkArea = primaryMon.WorkArea,
                Dpi = primaryMon.Dpi > 0 ? primaryMon.Dpi : 96,
                Scale = Math.Round((primaryMon.Dpi > 0 ? primaryMon.Dpi : 96) / 96.0, 2),
                RefreshRateHz = hz is null ? null : (int)Math.Round(hz.Value),
                MonitorHandles = g.Select(m => m.Handle).ToList(),
                AllTargetIds = views.Count > 0 ? views.Select(v => v.Id).ToList() : new List<string> { id },
                AllEdidKeys = views.Select(v => v.EdidKey).Where(k => k is not null).Select(k => k!).ToList()
            });
        }

        // 2) 序号：机身屏在前，其余按位置
        var ordered = built
            .OrderByDescending(d => d.IsInternal)
            .ThenBy(d => d.Bounds.X).ThenBy(d => d.Bounds.Y)
            .ToList();

        var result = new List<DisplayInfo>(ordered.Count);
        for (int i = 0; i < ordered.Count; i++)
        {
            var d = ordered[i];
            string name = string.IsNullOrWhiteSpace(d.Name) ? $"显示器 {i + 1}" : d.Name;
            result.Add(d with { Index = i + 1, Name = name });
        }

        return new DisplaySnapshot { Displays = result };
    }

    /// <summary>
    /// 为规则找目标屏：先按稳定 ID（含镜像组里的任一物理屏），再按 EDID（换接口时 ID 会变）且只在唯一匹配时采用。
    /// </summary>
    public static DisplayInfo? ResolveRuleTarget(DisplaySnapshot snapshot, string? displayId, string? edidKey)
    {
        var byId = snapshot.FindById(displayId);
        if (byId is not null) return byId;
        if (string.IsNullOrWhiteSpace(edidKey)) return null;
        var byEdid = snapshot.Displays
            .Where(d => d.AllEdidKeys.Any(k => string.Equals(k, edidKey, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return byEdid.Count == 1 ? byEdid[0] : null;
    }
}
