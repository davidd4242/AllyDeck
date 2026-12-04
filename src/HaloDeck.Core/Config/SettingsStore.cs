using System.Text.Json;
using HaloDeck.Core.Models;

namespace HaloDeck.Core.Config;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly string _settingsPath;

    public string SettingsFilePath => _settingsPath;

    /// <summary>
    /// 最近一次 <see cref="Load"/> 时 settings.json 不存在（全新安装）。
    /// 文件存在但损坏时不算全新安装，仍按 AppSettings 默认值兜底，不改动开机自启。
    /// </summary>
    public bool LastLoadWasFreshInstall { get; private set; }

    public SettingsStore(string? appDataRoot = null)
    {
        var root = HaloDeckPaths.ResolveAppDataRoot(appDataRoot);
        _settingsPath = Path.Combine(root, "settings.json");
    }

    public AppSettings Load()
    {
        LastLoadWasFreshInstall = false;
        if (!File.Exists(_settingsPath))
        {
            var fresh = new AppSettings();
            // AllyDeck：全新安装默认开机自启（掌机开机直接进 FSE 时后台就绪）。
            // 只作用于“没有 settings.json”的情况；已保存过的设置（包括显式关闭）一律尊重原值。
            fresh.LaunchAtWindowsStartup = true;
            Normalize(fresh, hasCustomTdpPresets: false);
            LastLoadWasFreshInstall = true;
            return fresh;
        }

        try
        {
            string raw = File.ReadAllText(_settingsPath);
            bool hasCustomTdp = raw.Contains("\"CustomTdpPresets\"", StringComparison.OrdinalIgnoreCase);
            bool hasBackHotkeySchema = raw.Contains("\"BackButtonHotkeysSchemaVersion\"", StringComparison.OrdinalIgnoreCase);
            bool hasGuideMenuSchema = raw.Contains("\"GuideMenuButtonSchemaVersion\"", StringComparison.OrdinalIgnoreCase);
            var settings = JsonSerializer.Deserialize<AppSettings>(raw, JsonOptions) ?? new AppSettings();
            if (!hasBackHotkeySchema)
            {
                // One-time migration from <= v0.5.3 where EnableBackButtonHotkeys defaulted to true
                // and silently hijacked GPD Win 5 firmware's built-in F14/F15 back-button signals.
                settings.EnableBackButtonHotkeys = false;
                settings.BackButtonHotkeysSchemaVersion = 1;
            }
            if (!hasGuideMenuSchema)
            {
                // One-time migration from <= v0.6.3.2 where the merged "机身菜单键呼出侧栏" toggle forced
                // InterceptGuideMenuButton = true (or disabled F13 when users tried to turn off Guide).
                // Decouple cleanly: keep physical mouse-toggle key (F13) enabled and default Guide (0x0400) off.
                settings.InterceptPhysicalMenuButton = true;
                settings.InterceptGuideMenuButton = false;
                settings.GuideMenuButtonSchemaVersion = 1;
            }
            Normalize(settings, hasCustomTdp);
            return settings;
        }
        catch
        {
            var fallback = new AppSettings();
            Normalize(fallback, hasCustomTdpPresets: false);
            return fallback;
        }
    }

    public void Save(AppSettings settings)
    {
        Normalize(settings, hasCustomTdpPresets: true);
        File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, JsonOptions));
    }

    public static void Normalize(AppSettings settings, bool hasCustomTdpPresets = true)
    {
        settings.CurrentTdpWatts = Math.Clamp(settings.CurrentTdpWatts, 8, 120);
        settings.BatteryTdpWatts = Math.Clamp(settings.BatteryTdpWatts, 8, 120);
        settings.AcTdpWatts = Math.Clamp(settings.AcTdpWatts, 8, 120);
        settings.SlowPptWatts = Math.Clamp(settings.SlowPptWatts <= 0 ? Math.Min(130, settings.CurrentTdpWatts + 5) : settings.SlowPptWatts, 8, 130);
        settings.FastPptWatts = Math.Clamp(settings.FastPptWatts <= 0 ? Math.Min(140, Math.Max(settings.SlowPptWatts, settings.CurrentTdpWatts + 8)) : settings.FastPptWatts, 8, 140);
        settings.ManualFanPercent = Math.Clamp(settings.ManualFanPercent, FanCurveEvaluator.MinFanPercent, FanCurveEvaluator.MaxFanPercent);

        var presets = (settings.CustomTdpPresets ?? [])
            .Select(w => Math.Clamp(w, 8, 120))
            .Distinct()
            .OrderBy(w => w)
            .ToList();

        if (!hasCustomTdpPresets)
        {
            if (settings.TdpPresetSilent is >= 8 and <= 120 && settings.TdpPresetSilent != 18) presets.Add(settings.TdpPresetSilent);
            if (settings.TdpPresetBalanced is >= 8 and <= 120 && settings.TdpPresetBalanced != 40) presets.Add(settings.TdpPresetBalanced);
            if (settings.TdpPresetTurbo is >= 8 and <= 120 && settings.TdpPresetTurbo != 80) presets.Add(settings.TdpPresetTurbo);
            presets = presets.Distinct().OrderBy(w => w).ToList();
        }

        settings.CustomTdpPresets = presets.Count > 0 ? presets : [15, 25, 35, 45, 60, 80, 100];

        settings.FanCurves = FanCurveEvaluator.NormalizeCurves(settings.FanCurves);

        // Migrate legacy v0.3.0 natural-language fan modes -> technical modes
        string rawFanMode = (settings.FanMode ?? "auto").Trim().ToLowerInvariant();
        switch (rawFanMode)
        {
            case "auto":
                settings.FanMode = "auto";
                break;
            case "manual":
                settings.FanMode = "manual";
                break;
            case "curve":
                settings.FanMode = "curve";
                break;
            case "silent":
                settings.FanMode = "curve";
                settings.ActiveFanCurveId = "low_rpm";
                break;
            case "balanced":
                settings.FanMode = "curve";
                settings.ActiveFanCurveId = "linear_60";
                break;
            case "turbo":
                settings.FanMode = "curve";
                settings.ActiveFanCurveId = "max_cool";
                break;
            default:
                settings.FanMode = "auto";
                break;
        }

        settings.ActiveFanCurveId = FanCurveEvaluator.ResolveActiveCurve(settings.FanCurves, settings.ActiveFanCurveId).Id;

        string rawOsk = (settings.PreferredOskMode ?? "tabtip").Trim().ToLowerInvariant();
        settings.PreferredOskMode = rawOsk == "osk" ? "osk" : "tabtip";
        settings.UiLanguage = Services.UiLanguageResolver.NormalizeUiLanguage(settings.UiLanguage);
        settings.OverlayRenderer = Services.RtssOsdFormatter.NormalizeRendererMode(settings.OverlayRenderer);

        settings.Gyro ??= new GyroSettings();
        Services.GyroSignalProcessor.NormalizeSettings(settings.Gyro);

        settings.PerGameProfiles ??= new(StringComparer.OrdinalIgnoreCase);
        foreach (var prof in settings.PerGameProfiles.Values)
        {
            if (prof is null) continue;
            prof.GyroModeOverride = Services.GyroSignalProcessor.NormalizeModeOverride(prof.GyroModeOverride);
            prof.GyroSensitivityScale = (!double.IsFinite(prof.GyroSensitivityScale) || prof.GyroSensitivityScale <= 0.0)
                ? 1.0
                : Math.Clamp(prof.GyroSensitivityScale, 0.3, 2.5);
        }
    }
}
