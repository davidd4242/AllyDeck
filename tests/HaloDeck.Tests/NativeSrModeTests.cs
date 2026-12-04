using HaloDeck.Core.Components;
using HaloDeck.Core.Config;
using HaloDeck.Core.Injection;
using HaloDeck.Core.Models;
using Xunit;

namespace HaloDeck.Tests;

/// <summary>
/// srMode "native" = super resolution off: FSR path kept for frame generation, upscale ratio locked to 1.0 via
/// [UpscaleRatio] UpscaleRatioOverrideEnabled / UpscaleRatioOverrideValue (OptiScaler.ini v0.9.4 and v10 Nightly).
/// </summary>
public sealed class NativeSrModeTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"ho_native_{Guid.NewGuid():N}");

    // Mirrors the relevant parts of the shipped OptiScaler.ini templates.
    private const string V094Template = """
        [Upscalers]
        Dx12Upscaler=auto
        Dx11Upscaler=auto
        VulkanUpscaler=auto

        [FSR]
        Fsr4ForceEnableInt8=auto

        [UpscaleRatio]
        UpscaleRatioOverrideEnabled=auto
        UpscaleRatioOverrideValue=auto
        """;

    private const string V10Template = """
        [Upscalers]
        Dx12Upscaler=auto
        Dx11Upscaler=auto
        VulkanUpscaler=auto

        [FSR]
        UpscalerIndex=auto
        Fsr4GpuSupport=auto
        Fsr4Model=auto

        [UpscaleRatio]
        UpscaleRatioOverrideEnabled=auto
        UpscaleRatioOverrideValue=auto
        """;

    private static OptiScalerConfig NativeConfig(string fg = "xefg")
    {
        var cfg = PresetCatalog.GetById("strix-halo-quality").Config.Clone();
        cfg.SrMode = "native";
        cfg.FgType = fg;
        return cfg;
    }

    [Fact]
    public void Native_OnV10_UsesFfxWithoutFsr4_AndLocksRatioToOne()
    {
        var doc = IniDocument.Parse(V10Template);
        PresetCatalog.ApplyToIni(doc, NativeConfig());

        Assert.Equal("ffx", doc.Get("Upscalers", "Dx12Upscaler"));
        Assert.Equal("ffx_12", doc.Get("Upscalers", "Dx11Upscaler"));
        Assert.Equal("ffx_12", doc.Get("Upscalers", "VulkanUpscaler"));
        Assert.Equal("0", doc.Get("FSR", "Fsr4GpuSupport"));
        Assert.Equal("auto", doc.Get("FSR", "Fsr4Model"));
        Assert.Equal("true", doc.Get("UpscaleRatio", "UpscaleRatioOverrideEnabled"));
        Assert.Equal("1.0", doc.Get("UpscaleRatio", "UpscaleRatioOverrideValue"));
        Assert.Equal("xefg", doc.Get("FrameGen", "FGOutput"));
    }

    [Fact]
    public void Native_OnV094_UsesFsr31WithoutInt8_AndLocksRatioToOne()
    {
        var doc = IniDocument.Parse(V094Template);
        PresetCatalog.ApplyToIni(doc, NativeConfig());

        Assert.Equal("fsr31", doc.Get("Upscalers", "Dx12Upscaler"));
        Assert.Equal("fsr31_12", doc.Get("Upscalers", "Dx11Upscaler"));
        Assert.Equal("fsr31_12", doc.Get("Upscalers", "VulkanUpscaler"));
        Assert.Equal("false", doc.Get("FSR", "Fsr4ForceEnableInt8"));
        Assert.Null(doc.Get("FSR", "Fsr4GpuSupport"));
        Assert.Equal("true", doc.Get("UpscaleRatio", "UpscaleRatioOverrideEnabled"));
        Assert.Equal("1.0", doc.Get("UpscaleRatio", "UpscaleRatioOverrideValue"));
    }

    [Fact]
    public void Native_WritesOverrideEvenWhenTemplateLacksSection()
    {
        var doc = IniDocument.Parse(string.Empty);
        PresetCatalog.ApplyToIni(doc, NativeConfig());

        var reparsed = IniDocument.Parse(doc.ToIniString());
        Assert.Equal("true", reparsed.Get("UpscaleRatio", "UpscaleRatioOverrideEnabled"));
        Assert.Equal("1.0", reparsed.Get("UpscaleRatio", "UpscaleRatioOverrideValue"));
    }

    [Theory]
    [InlineData(V10Template, "fsr4_int8")]
    [InlineData(V10Template, "fsr4_int8_lite")]
    [InlineData(V10Template, "xess")]
    [InlineData(V10Template, "fsr31")]
    [InlineData(V10Template, "custom")]
    [InlineData(V094Template, "fsr4_int8")]
    [InlineData(V094Template, "xess")]
    [InlineData(V094Template, "fsr31")]
    [InlineData(V094Template, "custom")]
    public void SwitchingAwayFromNative_ClearsRatioOverride(string template, string nextSr)
    {
        var doc = IniDocument.Parse(template);
        PresetCatalog.ApplyToIni(doc, NativeConfig());
        Assert.Equal("true", doc.Get("UpscaleRatio", "UpscaleRatioOverrideEnabled"));

        var next = NativeConfig();
        next.SrMode = nextSr;
        PresetCatalog.ApplyToIni(doc, next);

        Assert.Equal("false", doc.Get("UpscaleRatio", "UpscaleRatioOverrideEnabled"));
        Assert.Equal("auto", doc.Get("UpscaleRatio", "UpscaleRatioOverrideValue"));
        Assert.NotEqual("native", PresetCatalog.ReadConfigFromIni(doc).SrMode);
    }

    [Theory]
    [InlineData(V10Template)]
    [InlineData(V094Template)]
    public void ReadConfigFromIni_RoundTripsNative(string template)
    {
        var doc = IniDocument.Parse(template);
        PresetCatalog.ApplyToIni(doc, NativeConfig());

        var read = PresetCatalog.ReadConfigFromIni(IniDocument.Parse(doc.ToIniString()));
        Assert.Equal("native", read.SrMode);
        Assert.False(read.EnableFsr4Int8Hint);
        Assert.Equal("xefg", read.FgType);
    }

    [Theory]
    [InlineData("1", "true")]
    [InlineData("1.00", "true")]
    [InlineData("1.3", "false")]
    [InlineData("auto", "false")]
    public void ReadConfigFromIni_DetectsNativeOnlyForRatioOne(string value, string expectNative)
    {
        var doc = IniDocument.Parse(V10Template);
        var cfg = NativeConfig();
        cfg.SrMode = "fsr31";
        PresetCatalog.ApplyToIni(doc, cfg);
        doc.Set("UpscaleRatio", "UpscaleRatioOverrideEnabled", "true");
        doc.Set("UpscaleRatio", "UpscaleRatioOverrideValue", value);

        var read = PresetCatalog.ReadConfigFromIni(doc);
        Assert.Equal(expectNative == "true" ? "native" : "fsr31", read.SrMode);
    }

    [Fact]
    public void ReadConfigFromIni_NativeSeedFallsBackWhenOverrideGone()
    {
        var doc = IniDocument.Parse(V10Template);
        var cfg = NativeConfig();
        cfg.SrMode = "xess";
        PresetCatalog.ApplyToIni(doc, cfg);

        var read = PresetCatalog.ReadConfigFromIni(doc, NativeConfig());
        Assert.Equal("xess", read.SrMode);
    }

    [Theory]
    [InlineData("native", "nofg", true)]
    [InlineData(" Native ", "NOFG", true)]
    [InlineData("native", "xefg", false)]
    [InlineData("fsr31", "nofg", false)]
    public void IsNothingToInject_OnlyWhenBothOff(string sr, string fg, bool expected)
    {
        var cfg = NativeConfig(fg);
        cfg.SrMode = sr;
        Assert.Equal(expected, PresetCatalog.IsNothingToInject(cfg));
    }

    [Fact]
    public async Task InjectAsync_NativeWithNofg_IsRejectedWithErrorCode_AndTouchesNothing()
    {
        var appData = Path.Combine(_tempRoot, "AppData");
        var gameDir = Path.Combine(_tempRoot, "Game");
        Directory.CreateDirectory(gameDir);

        var game = new GameEntry
        {
            Id = "custom:native-nofg",
            Title = "Native NoFG Game",
            InstallDirectory = gameDir,
            TargetRenderDirectory = gameDir,
            Architecture = PeArchitecture.X64,
            IsWritable = true
        };

        var engine = new InjectionEngine(new ComponentManager(appData), appData);
        var result = await engine.InjectAsync(game, NativeConfig("nofg"), nameof(ComponentSlot.OptiScalerStable), "custom");

        Assert.False(result.Success);
        Assert.Equal("nothing_to_inject", result.ErrorCode);
        Assert.Null(result.Manifest);
        Assert.Empty(Directory.GetFileSystemEntries(gameDir));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // best effort
        }
    }
}
