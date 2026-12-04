using System.Text.Json;
using HaloDeck.Core.MultiScreen;
using Xunit;

namespace HaloDeck.Tests;

public class MultiScreenWindowFilterTests
{
    private const int SelfPid = 4242;

    private static WindowCandidate Good() => new()
    {
        Handle = 0x1234,
        Title = "Discord",
        ClassName = "Chrome_WidgetWin_1",
        ProcessId = 100,
        ProcessName = "Discord.exe",
        IsVisible = true,
        Style = WindowFilter.WS_CAPTION,
        ExStyle = 0,
        HasOwner = false,
        IsCloaked = false
    };

    [Fact]
    public void Baseline_window_is_eligible() => Assert.True(WindowFilter.IsEligible(Good(), SelfPid));

    [Fact]
    public void Invisible_toolwindow_owned_cloaked_untitled_are_excluded()
    {
        Assert.False(WindowFilter.IsEligible(Good() with { IsVisible = false }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { ExStyle = WindowFilter.WS_EX_TOOLWINDOW }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { HasOwner = true }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { IsCloaked = true }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { Title = "   " }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { Style = WindowFilter.WS_CHILD }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { Handle = 0 }, SelfPid));
    }

    [Fact]
    public void Own_process_game_bar_and_shell_are_excluded()
    {
        Assert.False(WindowFilter.IsEligible(Good() with { ProcessId = SelfPid }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { ProcessName = "gamebar.EXE" }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { ProcessName = "AllyDeck.GameBarWidget.exe" }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { ClassName = "Shell_TrayWnd", ProcessName = "explorer.exe" }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { ClassName = "Progman", ProcessName = "explorer.exe" }, SelfPid));
        Assert.False(WindowFilter.IsEligible(Good() with { ProcessName = "StartMenuExperienceHost.exe" }, SelfPid));
        // 普通资源管理器窗口保留
        Assert.True(WindowFilter.IsEligible(Good() with { ClassName = "CabinetWClass", ProcessName = "explorer.exe" }, SelfPid));
    }

    [Fact]
    public void Uwp_frame_is_detected_and_process_names_normalize()
    {
        Assert.True(WindowFilter.IsUwpFrame(Good() with { ClassName = "ApplicationFrameWindow" }));
        Assert.False(WindowFilter.IsUwpFrame(Good()));
        Assert.Equal("Discord.exe", WindowFilter.NormalizeProcessName("Discord"));
        Assert.Equal("Discord.EXE", WindowFilter.NormalizeProcessName(" Discord.EXE "));
        Assert.Equal("x.exe", WindowFilter.NormalizeProcessName(@"C:\a\x.exe"));
        Assert.Equal("", WindowFilter.NormalizeProcessName(null));
    }

    [Fact]
    public void Hwnd_text_roundtrips()
    {
        Assert.Equal("0x1A2B3C", HwndText.Format(0x1A2B3C));
        Assert.True(HwndText.TryParse("0x1a2b3c", out long h));
        Assert.Equal(0x1A2B3C, h);
        Assert.True(HwndText.TryParse("12345", out long d));
        Assert.Equal(12345, d);
        Assert.False(HwndText.TryParse("0x", out _));
        Assert.False(HwndText.TryParse("", out _));
        Assert.False(HwndText.TryParse("0x0", out _));
        Assert.False(HwndText.TryParse("zz", out _));
    }
}

public class MultiScreenDisplayResolverTests
{
    private const string InternalPath = @"\\?\DISPLAY#AUO1234#5&abc&0&UID256#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}";
    private const string ExternalPath = @"\\?\DISPLAY#GSM5B7F#5&def&0&UID4352#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}";

    // "GSM"：G=7 S=19 M=13 → 0x1E6D，QueryDisplayConfig 给出的是字节交换后的 0x6D1E
    private const ushort GsmRaw = 0x6D1E;

    private static DisplayTargetRaw Internal(string gdi = @"\\.\DISPLAY1", string source = "A:0") => new()
    {
        SourceKey = source,
        GdiDeviceName = gdi,
        MonitorDevicePath = InternalPath,
        FriendlyName = "",
        OutputTechnology = DisplayResolver.OutputDisplayPortEmbedded,
        RefreshRateHz = 119.998
    };

    private static DisplayTargetRaw External(string gdi = @"\\.\DISPLAY2", string source = "A:1") => new()
    {
        SourceKey = source,
        GdiDeviceName = gdi,
        MonitorDevicePath = ExternalPath,
        FriendlyName = "LG ULTRAGEAR",
        EdidManufactureId = GsmRaw,
        EdidProductCodeId = 0x5B7F,
        OutputTechnology = 10, // HDMI? 实际值不重要，只要不是内置
        RefreshRateHz = 60
    };

    private static MonitorRaw Mon(long h, string gdi, int x, int y, int w, int hgt, bool primary = false, int dpi = 96) => new()
    {
        Handle = h,
        GdiDeviceName = gdi,
        Bounds = new RectI(x, y, w, hgt),
        WorkArea = new RectI(x, y, w, hgt - 48),
        IsPrimary = primary,
        Dpi = dpi
    };

    [Fact]
    public void Edid_key_decodes_byte_swapped_manufacturer()
    {
        Assert.Equal("GSM-5B7F", DisplayResolver.EdidKey(GsmRaw, 0x5B7F));
        Assert.Null(DisplayResolver.EdidKey(null, 0x5B7F));
        Assert.Null(DisplayResolver.EdidKey(0, 1));
    }

    [Fact]
    public void Stable_id_comes_from_device_path_not_gdi_number()
    {
        var a = DisplayResolver.Resolve(
            new[] { Internal(@"\\.\DISPLAY1"), External(@"\\.\DISPLAY2") },
            new[] { Mon(1, @"\\.\DISPLAY1", 0, 0, 1920, 1080, true, 144), Mon(2, @"\\.\DISPLAY2", 1920, 0, 2560, 1440) });
        // 重新插拔后 GDI 编号变了
        var b = DisplayResolver.Resolve(
            new[] { Internal(@"\\.\DISPLAY1"), External(@"\\.\DISPLAY5") },
            new[] { Mon(7, @"\\.\DISPLAY1", 0, 0, 1920, 1080, true, 144), Mon(9, @"\\.\DISPLAY5", 1920, 0, 2560, 1440) });

        var extA = a.Displays.Single(d => !d.IsInternal);
        var extB = b.Displays.Single(d => !d.IsInternal);
        Assert.Equal(extA.Id, extB.Id);
        Assert.StartsWith("mon-", extA.Id);
        Assert.NotEqual(a.Displays.Single(d => d.IsInternal).Id, extA.Id);
        Assert.Equal(DisplayResolver.StableIdFromDevicePath(ExternalPath), extA.Id);
        Assert.Equal(DisplayResolver.StableIdFromDevicePath(ExternalPath.ToUpperInvariant()), extA.Id);
        Assert.Equal("GSM-5B7F", extA.EdidKey);
        Assert.Equal("LG ULTRAGEAR", extA.Name);
        Assert.Equal(2, a.DisplayCount);
        Assert.False(a.Mirrored);
    }

    [Fact]
    public void Internal_screen_is_index_one_even_when_positioned_right()
    {
        var s = DisplayResolver.Resolve(
            new[] { Internal(), External() },
            new[] { Mon(1, @"\\.\DISPLAY1", 2560, 0, 1920, 1080, false, 144), Mon(2, @"\\.\DISPLAY2", 0, 0, 2560, 1440, true) });
        Assert.Equal(1, s.Displays[0].Index);
        Assert.True(s.Displays[0].IsInternal);
        Assert.Equal(DisplayResolver.InternalDefaultName, s.Displays[0].Name);
        Assert.Equal(1.5, s.Displays[0].Scale);
        Assert.Equal(120, s.Displays[0].RefreshRateHz);
        Assert.Equal(2, s.Displays[1].Index);
        Assert.True(s.Displays[1].IsPrimary);
        Assert.True(DisplayResolver.IsInternalTechnology(DisplayResolver.OutputInternal));
        Assert.True(DisplayResolver.IsInternalTechnology(DisplayResolver.OutputLvds));
        Assert.False(DisplayResolver.IsInternalTechnology(5));
    }

    [Fact]
    public void Targets_sharing_one_source_are_one_mirrored_display()
    {
        var s = DisplayResolver.Resolve(
            new[] { External(@"\\.\DISPLAY1", "A:0"), Internal(@"\\.\DISPLAY1", "A:0") },
            new[] { Mon(1, @"\\.\DISPLAY1", 0, 0, 1920, 1080, true) });
        var d = Assert.Single(s.Displays);
        Assert.True(d.Mirrored);
        Assert.True(s.Mirrored);
        Assert.True(s.CanExtend);
        Assert.Equal(1, s.DisplayCount);
        Assert.Equal(2, d.MirrorTargets.Count);
        Assert.True(d.IsInternal);
        // 主 ID 取内置屏，结果与目标顺序无关
        Assert.Equal(DisplayResolver.StableIdFromDevicePath(InternalPath), d.Id);
        // 两块物理屏的 ID 都能找到这块逻辑屏
        Assert.Same(d, s.FindById(DisplayResolver.StableIdFromDevicePath(ExternalPath)));
    }

    [Fact]
    public void Monitors_with_identical_bounds_are_merged_as_mirror()
    {
        var s = DisplayResolver.Resolve(
            new[] { Internal(@"\\.\DISPLAY1", "A:0"), External(@"\\.\DISPLAY2", "B:0") },
            new[] { Mon(1, @"\\.\DISPLAY1", 0, 0, 1920, 1080, true), Mon(2, @"\\.\DISPLAY2", 0, 0, 1920, 1080) });
        var d = Assert.Single(s.Displays);
        Assert.True(d.Mirrored);
        Assert.Equal(2, d.MonitorHandles.Count);
        Assert.Same(d, s.FindByMonitor(2));
    }

    [Fact]
    public void Missing_targets_fall_back_to_gdi_based_id_and_default_name()
    {
        var s = DisplayResolver.Resolve(Array.Empty<DisplayTargetRaw>(), new[] { Mon(1, @"\\.\DISPLAY1", 0, 0, 800, 600, true) });
        var d = Assert.Single(s.Displays);
        Assert.StartsWith("mon-", d.Id);
        Assert.Equal("显示器 1", d.Name);
        Assert.False(d.Mirrored);
    }

    [Fact]
    public void Signature_changes_with_layout()
    {
        var t = new[] { Internal(), External() };
        var a = DisplayResolver.Resolve(t, new[] { Mon(1, @"\\.\DISPLAY1", 0, 0, 1920, 1080, true), Mon(2, @"\\.\DISPLAY2", 1920, 0, 2560, 1440) });
        var b = DisplayResolver.Resolve(t, new[] { Mon(1, @"\\.\DISPLAY1", 0, 0, 1920, 1080, true), Mon(2, @"\\.\DISPLAY2", 1920, 0, 2560, 1440) });
        var c = DisplayResolver.Resolve(t, new[] { Mon(1, @"\\.\DISPLAY1", 0, 0, 1920, 1080, true), Mon(2, @"\\.\DISPLAY2", -2560, 0, 2560, 1440) });
        Assert.Equal(a.Signature(), b.Signature());
        Assert.NotEqual(a.Signature(), c.Signature());
    }

    [Fact]
    public void Rule_target_resolves_by_id_then_unique_edid()
    {
        var s = DisplayResolver.Resolve(new[] { Internal(), External() },
            new[] { Mon(1, @"\\.\DISPLAY1", 0, 0, 1920, 1080, true), Mon(2, @"\\.\DISPLAY2", 1920, 0, 2560, 1440) });
        var ext = s.Displays.Single(d => !d.IsInternal);
        Assert.Same(ext, DisplayResolver.ResolveRuleTarget(s, ext.Id, null));
        // 换了接口：ID 变了，按 EDID 找回
        Assert.Same(ext, DisplayResolver.ResolveRuleTarget(s, "mon-0000000000000000", "gsm-5b7f"));
        Assert.Null(DisplayResolver.ResolveRuleTarget(s, "mon-0000000000000000", null));

        // 两块同型号屏：EDID 不唯一，不猜
        var twin = External(@"\\.\DISPLAY3", "A:2") with { MonitorDevicePath = ExternalPath.Replace("UID4352", "UID9999") };
        var s2 = DisplayResolver.Resolve(new[] { Internal(), External(), twin },
            new[] { Mon(1, @"\\.\DISPLAY1", 0, 0, 1920, 1080, true), Mon(2, @"\\.\DISPLAY2", 1920, 0, 2560, 1440), Mon(3, @"\\.\DISPLAY3", 4480, 0, 2560, 1440) });
        Assert.Null(DisplayResolver.ResolveRuleTarget(s2, "mon-0000000000000000", "GSM-5B7F"));
    }

    [Fact]
    public void Display_json_shape_matches_contract()
    {
        var s = DisplayResolver.Resolve(new[] { Internal() }, new[] { Mon(1, @"\\.\DISPLAY1", 0, 0, 1920, 1080, true, 144) });
        var json = JsonSerializer.Serialize(MsDisplaysResult.From(s), new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("ok").GetBoolean());
        Assert.Equal(1, root.GetProperty("displayCount").GetInt32());
        var d = root.GetProperty("displays")[0];
        foreach (var name in new[] { "id", "edidKey", "index", "name", "isInternal", "isPrimary", "mirrored", "mirrorTargets", "bounds", "workArea", "dpi", "scale", "refreshRateHz" })
            Assert.True(d.TryGetProperty(name, out _), name);
        Assert.False(d.TryGetProperty("monitorHandles", out _));
        Assert.Equal(1920, d.GetProperty("bounds").GetProperty("width").GetInt32());
        Assert.False(d.GetProperty("bounds").TryGetProperty("right", out _));
    }
}

public class MultiScreenPlacementMathTests
{
    [Fact]
    public void Dpi_scaling_converts_physical_size()
    {
        Assert.Equal((1200, 900), PlacementMath.ScaleForDpi(800, 600, 96, 144));
        Assert.Equal((800, 600), PlacementMath.ScaleForDpi(1200, 900, 144, 96));
        Assert.Equal((800, 600), PlacementMath.ScaleForDpi(800, 600, 120, 120));
        Assert.Equal((1000, 750), PlacementMath.ScaleForDpi(800, 600, 0, 120)); // 0 视为 96
    }

    [Fact]
    public void Keep_centers_inside_work_area()
    {
        var wa = new RectI(1920, 0, 2560, 1392);
        var r = PlacementMath.CenterInWorkArea(800, 600, wa);
        Assert.Equal(new RectI(1920 + 880, 396, 800, 600), r);
    }

    [Fact]
    public void Keep_scales_down_proportionally_when_too_big()
    {
        var wa = new RectI(0, 0, 1280, 760);
        var r = PlacementMath.CenterInWorkArea(2560, 1440, wa);
        Assert.True(r.Width <= wa.Width && r.Height <= wa.Height);
        Assert.Equal(1280, r.Width);
        Assert.Equal(720, r.Height);
        Assert.Equal(0, r.X);
        Assert.Equal(20, r.Y);
    }

    [Fact]
    public void Keep_target_applies_dpi_then_fits()
    {
        var target = new DisplayInfo { Id = "t", Dpi = 192, WorkArea = new RectI(-1920, 0, 1920, 1040) };
        var r = PlacementMath.KeepTarget(new RectI(100, 100, 1200, 800), 96, target);
        // 1200x800 @96 → 2400x1600 @192，放不下 → 等比缩到 1560x1040
        Assert.Equal(1040, r.Height);
        Assert.Equal(1560, r.Width);
        Assert.Equal(-1920 + 180, r.X);
        Assert.Equal(0, r.Y);
    }
}

internal sealed class FakeWindowOps : IWindowOps
{
    public readonly List<string> Calls = new();
    public bool Exists = true;
    public bool Minimized;
    public bool Maximized;
    public bool Elevated;
    public bool SelfElevated;
    public bool Exclusive;
    public RectI Rect = new(0, 0, 800, 600);
    public int Dpi = 96;
    public uint Style = 0x00CF0000; // WS_OVERLAPPEDWINDOW
    public uint ExStyle = 0x00000100;
    public int SetRectError;
    public Func<RectI, RectI>? AfterSetRect; // 模拟程序收到 WM_DPICHANGED 后自己改尺寸

    public bool IsWindow(long hwnd) => Exists;
    public bool IsMinimized(long hwnd) => Minimized;
    public bool IsMaximized(long hwnd) => Maximized;
    public int Restore(long hwnd) { Calls.Add("Restore"); Minimized = false; Maximized = false; return 0; }
    public int Maximize(long hwnd) { Calls.Add("Maximize"); Maximized = true; return 0; }
    public RectI GetRect(long hwnd) => Rect;
    public long GetMonitor(long hwnd) => 1;
    public int GetDpiForMonitor(long monitor) => Dpi;
    public int SetRect(long hwnd, RectI rect, bool frameChanged)
    {
        Calls.Add($"SetRect:{rect.X},{rect.Y},{rect.Width},{rect.Height}{(frameChanged ? ":frame" : "")}");
        if (SetRectError != 0) return SetRectError;
        Rect = AfterSetRect?.Invoke(rect) ?? rect;
        AfterSetRect = null;
        return 0;
    }
    public (uint Style, uint ExStyle) GetStyles(long hwnd) => (Style, ExStyle);
    public int SetStyles(long hwnd, uint style, uint exStyle) { Calls.Add($"SetStyles:{style:X}"); Style = style; ExStyle = exStyle; return 0; }
    public bool IsTargetElevated(long hwnd) => Elevated;
    public bool IsSelfElevated => SelfElevated;
    public bool IsExclusiveFullscreen(long hwnd) => Exclusive;
}

public class MultiScreenPlacementEngineTests
{
    private static readonly DisplayInfo Target = new()
    {
        Id = "mon-ext",
        Dpi = 96,
        Bounds = new RectI(1920, 0, 2560, 1440),
        WorkArea = new RectI(1920, 0, 2560, 1392)
    };

    [Fact]
    public void Precheck_error_codes()
    {
        var ops = new FakeWindowOps { Exists = false };
        Assert.Equal(MsErrorCodes.WindowGone, new PlacementEngine(ops).Move(1, Target, PlacementMode.Keep).ErrorCode);

        ops = new FakeWindowOps();
        Assert.Equal(MsErrorCodes.DisplayGone, new PlacementEngine(ops).Move(1, null, PlacementMode.Keep).ErrorCode);

        ops = new FakeWindowOps { Elevated = true, SelfElevated = false };
        var r = new PlacementEngine(ops).Move(1, Target, PlacementMode.Keep);
        Assert.False(r.Ok);
        Assert.Equal(MsErrorCodes.ElevationRequired, r.ErrorCode);
        Assert.Empty(ops.Calls); // 不假装成功，也不去动窗口

        ops = new FakeWindowOps { Elevated = true, SelfElevated = true };
        Assert.True(new PlacementEngine(ops).Move(1, Target, PlacementMode.Keep).Ok);

        ops = new FakeWindowOps { Exclusive = true };
        Assert.Equal(MsErrorCodes.ExclusiveFullscreen, new PlacementEngine(ops).Move(1, Target, PlacementMode.Keep).ErrorCode);
    }

    [Fact]
    public void Win32_failures_map_to_error_codes()
    {
        var ops = new FakeWindowOps { SetRectError = PlacementEngine.ErrorAccessDenied };
        Assert.Equal(MsErrorCodes.ElevationRequired, new PlacementEngine(ops).Move(1, Target, PlacementMode.Keep).ErrorCode);
        ops = new FakeWindowOps { SetRectError = PlacementEngine.ErrorInvalidWindowHandle };
        Assert.Equal(MsErrorCodes.WindowGone, new PlacementEngine(ops).Move(1, Target, PlacementMode.Keep).ErrorCode);
        ops = new FakeWindowOps { SetRectError = 87 };
        var r = new PlacementEngine(ops).Move(1, Target, PlacementMode.Keep);
        Assert.Equal(MsErrorCodes.Unknown, r.ErrorCode);
        Assert.Contains("87", r.Message);
    }

    [Fact]
    public void Minimized_window_is_restored_before_moving_and_centered()
    {
        var ops = new FakeWindowOps { Minimized = true };
        var r = new PlacementEngine(ops).Move(1, Target, PlacementMode.Keep);
        Assert.True(r.Ok);
        Assert.Equal("Restore", ops.Calls[0]);
        Assert.Equal($"SetRect:{1920 + 880},{396},800,600", ops.Calls[1]);
        Assert.Equal(new RectI(2800, 396, 800, 600), r.Bounds);
    }

    [Fact]
    public void Keep_recenters_when_app_resizes_itself_after_dpi_change()
    {
        var ops = new FakeWindowOps { Rect = new RectI(0, 0, 1200, 900), Dpi = 144 };
        ops.AfterSetRect = rect => rect with { Width = 1000, Height = 700 };
        var r = new PlacementEngine(ops).Move(1, Target, PlacementMode.Keep);
        Assert.True(r.Ok);
        Assert.Equal(2, ops.Calls.Count(c => c.StartsWith("SetRect")));
        Assert.Equal(PlacementMath.CenterInWorkArea(1000, 700, Target.WorkArea), r.Bounds);
    }

    [Fact]
    public void Maximize_moves_first_then_maximizes()
    {
        var ops = new FakeWindowOps { Maximized = true };
        var r = new PlacementEngine(ops).Move(1, Target, PlacementMode.Maximize);
        Assert.True(r.Ok);
        Assert.Equal(new[] { "Restore", "SetRect", "Maximize" }, ops.Calls.Select(c => c.Split(':')[0]).ToArray());
    }

    [Fact]
    public void Borderless_covers_bounds_and_is_restored_by_later_keep()
    {
        var ops = new FakeWindowOps();
        var engine = new PlacementEngine(ops);
        uint originalStyle = ops.Style;

        var r = engine.Move(1, Target, PlacementMode.Borderless);
        Assert.True(r.Ok);
        Assert.Equal(Target.Bounds, r.Bounds);
        Assert.True(engine.IsBorderless(1));
        Assert.Equal(0u, ops.Style & 0x00C00000u); // 去掉了标题栏
        Assert.Contains(ops.Calls, c => c.EndsWith(":frame"));

        // 再次 borderless 不重复记录样式
        engine.Move(1, Target, PlacementMode.Borderless);
        Assert.True(engine.IsBorderless(1));

        var k = engine.Move(1, Target, PlacementMode.Keep);
        Assert.True(k.Ok);
        Assert.False(engine.IsBorderless(1));
        Assert.Equal(originalStyle, ops.Style);
        Assert.Equal(new RectI(2800, 396, 800, 600), k.Bounds); // 按进入无边框前的 800x600 居中
    }
}

public class MultiScreenRuleTests
{
    private static MultiScreenRule Rule(string proc, string? title = null, string display = "mon-ext", string mode = "keep", bool enabled = true, int order = 0) => new()
    {
        Id = "r-" + proc + (title ?? "") + order,
        ProcessName = proc,
        TitleContains = title,
        DisplayId = display,
        DisplayName = "LG",
        Mode = mode,
        Enabled = enabled,
        CreatedAt = DateTimeOffset.UnixEpoch.AddMinutes(order)
    };

    private static DisplaySnapshot Displays(params string[] ids) => new()
    {
        Displays = ids.Select((id, i) => new DisplayInfo
        {
            Id = id,
            Index = i + 1,
            Name = id,
            Bounds = new RectI(i * 1920, 0, 1920, 1080),
            WorkArea = new RectI(i * 1920, 0, 1920, 1040),
            AllTargetIds = new[] { id }
        }).ToList()
    };

    private static RuleWindowState Win(long h, string proc, string title = "Main", string? on = "mon-int", bool max = false)
        => new() { Handle = h, ProcessName = proc, Title = title, DisplayId = on, IsMaximized = max };

    [Fact]
    public void Matching_is_case_insensitive_and_prefers_title_rules()
    {
        var rules = new[] { Rule("discord.exe", order: 0), Rule("Discord", "voice", display: "mon-2", order: 1), Rule("chrome.exe", enabled: false) };
        Assert.Equal("mon-ext", RuleMatcher.Match(rules, "DISCORD.EXE", "Friends")!.DisplayId);
        Assert.Equal("mon-2", RuleMatcher.Match(rules, "Discord.exe", "Discord VOICE call")!.DisplayId);
        Assert.Equal("mon-ext", RuleMatcher.Match(rules, "Discord", "x")!.DisplayId);
        Assert.Null(RuleMatcher.Match(rules, "chrome.exe", "x")); // 已停用
        Assert.Null(RuleMatcher.Match(rules, "notepad.exe", "x"));
        Assert.Null(RuleMatcher.Match(rules, "", "x"));
    }

    [Fact]
    public void Status_reflects_display_connection()
    {
        var snap = Displays("mon-int");
        Assert.Equal(RuleStatuses.WaitingDisplay, RuleMatcher.StatusOf(Rule("a.exe"), snap));
        Assert.Equal(RuleStatuses.Active, RuleMatcher.StatusOf(Rule("a.exe"), Displays("mon-int", "mon-ext")));
        Assert.Equal(RuleStatuses.Disabled, RuleMatcher.StatusOf(Rule("a.exe", enabled: false), snap));
    }

    [Fact]
    public void Each_window_appearance_is_applied_only_once()
    {
        var core = new RuleRunnerCore();
        var rules = new[] { Rule("discord.exe") };
        var snap = Displays("mon-int", "mon-ext");

        Assert.True(core.OnWindowShown(10));
        Assert.False(core.OnWindowShown(10)); // 延迟期间重复 SHOW
        var d = core.EvaluateShown(10, Win(10, "Discord.exe"), rules, snap);
        Assert.NotNull(d);
        Assert.Equal("mon-ext", d!.Target.Id);

        Assert.False(core.OnWindowShown(10)); // 同一次出现不再套用
        Assert.Null(core.EvaluateShown(10, Win(10, "Discord.exe"), rules, snap));

        core.OnWindowGone(10); // 隐藏 / 销毁后再出现 = 新的一次
        Assert.True(core.OnWindowShown(10));
        Assert.NotNull(core.EvaluateShown(10, Win(10, "Discord.exe"), rules, snap));
    }

    [Fact]
    public void Hidden_during_delay_or_ineligible_window_is_not_applied()
    {
        var core = new RuleRunnerCore();
        var rules = new[] { Rule("discord.exe") };
        var snap = Displays("mon-int", "mon-ext");

        core.OnWindowShown(11);
        core.OnWindowGone(11);
        Assert.Null(core.EvaluateShown(11, Win(11, "Discord.exe"), rules, snap));

        core.OnWindowShown(12);
        Assert.Null(core.EvaluateShown(12, null, rules, snap)); // 不合格的窗口只结束排队
        Assert.True(core.IsHandled(12));
    }

    [Fact]
    public void Rules_pause_when_target_missing_and_skip_when_already_in_place()
    {
        var core = new RuleRunnerCore();
        core.OnWindowShown(20);
        Assert.Null(core.EvaluateShown(20, Win(20, "discord.exe"), new[] { Rule("discord.exe") }, Displays("mon-int")));

        var snap = Displays("mon-int", "mon-ext");
        core.OnWindowShown(21);
        Assert.Null(core.EvaluateShown(21, Win(21, "discord.exe", on: "mon-ext"), new[] { Rule("discord.exe") }, snap));
        core.OnWindowShown(22);
        Assert.NotNull(core.EvaluateShown(22, Win(22, "discord.exe", on: "mon-ext"), new[] { Rule("discord.exe", mode: "maximize") }, snap));
        core.OnWindowShown(23);
        Assert.Null(core.EvaluateShown(23, Win(23, "discord.exe", on: "mon-ext", max: true), new[] { Rule("discord.exe", mode: "maximize") }, snap));
    }

    [Fact]
    public void Display_reconnect_reapplies_to_open_windows_once()
    {
        var core = new RuleRunnerCore();
        var rules = new[] { Rule("discord.exe"), Rule("obs64.exe", display: "mon-int") };
        Assert.Empty(core.OnDisplaysChanged(Displays("mon-int", "mon-ext"))); // 基线
        Assert.Empty(core.OnDisplaysChanged(Displays("mon-int")));             // 拔掉
        Assert.Empty(core.OnDisplaysChanged(Displays("mon-int")));             // 无变化

        var snap = Displays("mon-int", "mon-ext");
        var re = core.OnDisplaysChanged(snap);                                 // 重新接上
        Assert.Equal("mon-ext", Assert.Single(re).Id);

        Assert.NotNull(core.EvaluateForReconnect(Win(30, "discord.exe", on: "mon-int"), rules, snap, re));
        // 规则目标不是新接上的屏：不补套
        Assert.Null(core.EvaluateForReconnect(Win(31, "obs64.exe", on: "mon-ext"), rules, snap, re));
        // 已在目标屏：不动
        Assert.Null(core.EvaluateForReconnect(Win(32, "discord.exe", on: "mon-ext"), rules, snap, re));
        Assert.Empty(core.OnDisplaysChanged(snap));
    }
}

public class MultiScreenRuleStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "allydeck-ms-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, RuleStore.FileName);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static MultiScreenRule New(string proc, string? title = null, string mode = "keep") => new()
    {
        ProcessName = proc,
        TitleContains = title,
        DisplayId = "mon-ext",
        DisplayName = "LG ULTRAGEAR",
        DisplayEdidKey = "GSM-5B7F",
        Mode = mode,
        Enabled = true
    };

    [Fact]
    public void Save_and_reload_roundtrip_with_schema_version()
    {
        var store = new RuleStore(FilePath);
        var (status, rule, _) = store.Save(New("Discord", mode: "maximize"));
        Assert.Equal(RuleStore.SaveStatus.Ok, status);
        Assert.StartsWith("r-", rule!.Id);
        Assert.Equal("Discord.exe", rule.ProcessName);

        Assert.True(File.Exists(FilePath));
        Assert.False(File.Exists(FilePath + ".tmp"));
        using (var doc = JsonDocument.Parse(File.ReadAllText(FilePath)))
        {
            Assert.Equal(RuleStore.CurrentSchemaVersion, doc.RootElement.GetProperty("schemaVersion").GetInt32());
            var r = doc.RootElement.GetProperty("rules")[0];
            Assert.Equal("Discord.exe", r.GetProperty("processName").GetString());
            Assert.Equal("LG ULTRAGEAR", r.GetProperty("displayName").GetString());
            Assert.Equal("maximize", r.GetProperty("mode").GetString());
        }

        var reloaded = new RuleStore(FilePath).GetAll();
        var only = Assert.Single(reloaded);
        Assert.Equal(rule.Id, only.Id);
        Assert.Equal("GSM-5B7F", only.DisplayEdidKey);
        Assert.Equal("maximize", only.Mode);
    }

    [Fact]
    public void Same_process_and_title_key_updates_instead_of_duplicating()
    {
        var store = new RuleStore(FilePath);
        var a = store.Save(New("discord.exe")).Rule!;
        var b = store.Save(New("DISCORD.EXE", mode: "borderless")).Rule!;
        Assert.Equal(a.Id, b.Id);
        Assert.Equal(a.CreatedAt, b.CreatedAt);
        Assert.Single(store.GetAll());
        Assert.Equal("borderless", store.GetAll()[0].Mode);

        store.Save(New("discord.exe", "Voice"));
        Assert.Equal(2, store.GetAll().Count);
        store.Save(New("discord.exe", "  voice "));
        Assert.Equal(2, store.GetAll().Count);
    }

    [Fact]
    public void Update_by_unknown_id_invalid_and_delete()
    {
        var store = new RuleStore(FilePath);
        var unknown = New("a.exe");
        unknown.Id = "r-missing";
        Assert.Equal(RuleStore.SaveStatus.NotFound, store.Save(unknown).Status);
        Assert.Equal(RuleStore.SaveStatus.Invalid, store.Save(New("")).Status);
        Assert.Equal(RuleStore.SaveStatus.Invalid, store.Save(New("a.exe", mode: "stretch")).Status);
        var bad = New("a.exe");
        bad.DisplayId = "";
        Assert.Equal(RuleStore.SaveStatus.Invalid, store.Save(bad).Status);

        var saved = store.Save(New("a.exe")).Rule!;
        saved.Enabled = false;
        var updated = store.Save(saved).Rule!;
        Assert.False(updated.Enabled);
        Assert.True(store.Delete(saved.Id));
        Assert.False(store.Delete(saved.Id));
        Assert.Empty(new RuleStore(FilePath).GetAll());
    }

    [Fact]
    public void Corrupt_file_is_backed_up_and_store_starts_empty()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");
        var store = new RuleStore(FilePath);
        Assert.Empty(store.GetAll());
        Assert.True(store.LastLoadRecoveredFromCorruption);
        Assert.True(File.Exists(FilePath + ".bad"));
        Assert.Equal(RuleStore.SaveStatus.Ok, store.Save(New("a.exe")).Status);
    }

    [Fact]
    public void Unknown_fields_and_invalid_entries_are_tolerated()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """
        {
          "schemaVersion": 2,
          "futureField": { "x": 1 },
          "rules": [
            { "id": "r-1", "processName": "obs64", "displayId": "mon-a", "displayName": "A", "mode": "KEEP", "enabled": true, "extra": 5 },
            { "id": "r-2", "processName": "", "displayId": "mon-a", "mode": "keep" },
            { "id": "r-3", "processName": "x.exe", "displayId": "mon-a", "mode": "weird" }
          ]
        }
        """);
        var rule = Assert.Single(new RuleStore(FilePath).GetAll());
        Assert.Equal("obs64.exe", rule.ProcessName);
        Assert.Equal("keep", rule.Mode);
    }

    [Fact]
    public void Changed_event_fires_on_save_and_delete()
    {
        var store = new RuleStore(FilePath);
        int n = 0;
        store.Changed += () => n++;
        var r = store.Save(New("a.exe")).Rule!;
        store.Delete(r.Id);
        Assert.Equal(2, n);
    }
}

public class MultiScreenForegroundTests
{
    private static readonly HashSet<long> Eligible = new() { 10, 20, 30 };
    private static bool IsEligible(long h) => Eligible.Contains(h);

    [Fact]
    public void Current_eligible_foreground_wins()
    {
        var p = ForegroundResolver.Pick(10, IsEligible, 20, new[] { (30L, false) });
        Assert.Equal((10L, ForegroundResolver.SourceCurrent), p!.Value);
    }

    [Fact]
    public void Game_bar_in_front_falls_back_to_last_real_program()
    {
        // 99 = Game Bar 浮层（不合格）
        var p = ForegroundResolver.Pick(99, IsEligible, 20, new[] { (30L, false) });
        Assert.Equal((20L, ForegroundResolver.SourceLast), p!.Value);
    }

    [Fact]
    public void Closed_last_window_falls_back_to_zorder_preferring_unminimized()
    {
        var p = ForegroundResolver.Pick(99, IsEligible, 55, new[] { (10L, true), (30L, false) });
        Assert.Equal((30L, ForegroundResolver.SourceZOrder), p!.Value);
        var q = ForegroundResolver.Pick(99, IsEligible, 0, new[] { (10L, true) });
        Assert.Equal((10L, ForegroundResolver.SourceZOrder), q!.Value);
    }

    [Fact]
    public void No_program_window_means_desktop()
    {
        Assert.Null(ForegroundResolver.Pick(99, IsEligible, 0, Array.Empty<(long, bool)>()));
        var d = MsForegroundResult.Desktop("mon-a");
        Assert.Equal("desktop", d.Kind);
        Assert.Null(d.Hwnd);
        Assert.Equal("desktop|", d.ChangeKey()[..8]);
    }

    [Fact]
    public void Display_name_prefers_file_description()
    {
        Assert.Equal("Google Chrome", ForegroundResolver.DisplayName(" Google Chrome ", "chrome.exe"));
        Assert.Equal("chrome", ForegroundResolver.DisplayName(null, "chrome.exe"));
        Assert.Equal("chrome", ForegroundResolver.DisplayName("  ", "chrome.EXE"));
        Assert.Equal("", ForegroundResolver.DisplayName(null, null));
    }

    [Fact]
    public void Foreground_json_shape_matches_contract()
    {
        var w = new WindowInfo { Hwnd = "0x10", Name = "Google Chrome", Icon = "data:image/png;base64,AA==", DisplayId = "mon-a", ProcessName = "chrome.exe" };
        var json = JsonSerializer.Serialize(MsForegroundResult.ForWindow(w, "last"), new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("window", root.GetProperty("kind").GetString());
        Assert.Equal("last", root.GetProperty("source").GetString());
        Assert.Equal("0x10", root.GetProperty("hwnd").GetString());
        Assert.Equal("Google Chrome", root.GetProperty("name").GetString());
        Assert.Equal("mon-a", root.GetProperty("displayId").GetString());
        Assert.Equal("Google Chrome", root.GetProperty("window").GetProperty("name").GetString());
    }

    [Fact]
    public void Game_bar_hosts_are_not_eligible_foreground()
    {
        foreach (var p in new[] { "GameBar.exe", "GameBarFTServer.exe", "XboxGameBarWidgets.exe", "GameBarPresenceWriter.exe", "LockApp.exe", "LogonUI.exe" })
        {
            var c = new WindowCandidate { Handle = 1, Title = "x", ClassName = "c", ProcessId = 5, ProcessName = p, IsVisible = true };
            Assert.False(WindowFilter.IsEligible(c, 4242), p);
        }
    }
}
