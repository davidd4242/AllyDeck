using HaloDeck.App.Native;
using HaloDeck.Core.Config;
using HaloDeck.Core.Models;
using HaloDeck.Core.Services;
using Xunit;

namespace HaloDeck.Tests;

/// <summary>
/// AllyDeck 功能范围：TDP / 风扇 / 稳帧省电交给 Armoury Crate，只保留读数；全新安装默认开机自启。
/// </summary>
public sealed class AllyDeckFeatureScopeTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"AllyDeckScope_{Guid.NewGuid():N}");

    public AllyDeckFeatureScopeTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }

    private string SettingsPath => Path.Combine(_tempRoot, "settings.json");

    [Fact]
    public void FeatureScope_PowerFanAndSteadyEcoAreDisabled()
    {
        Assert.False(AllyDeckFeatureScope.PowerAndFanControlEnabled);
        Assert.False(AllyDeckFeatureScope.SteadyEcoEnabled);
        Assert.Contains("Armoury Crate", AllyDeckFeatureScope.PowerManagedExternallyMessage);
    }

    [Fact]
    public void FreshInstall_DefaultsLaunchAtStartupOn_AndKeepsAdminOff()
    {
        Assert.False(File.Exists(SettingsPath));
        var store = new SettingsStore(_tempRoot);

        var settings = store.Load();

        Assert.True(store.LastLoadWasFreshInstall);
        Assert.True(settings.LaunchAtWindowsStartup);
        Assert.False(settings.RunAsAdministrator);
    }

    [Fact]
    public void ExistingSettings_WithStartupOff_AreRespected()
    {
        File.WriteAllText(SettingsPath, """{ "launchAtWindowsStartup": false, "uiLayout": "bento" }""");
        var store = new SettingsStore(_tempRoot);

        var settings = store.Load();

        Assert.False(store.LastLoadWasFreshInstall);
        Assert.False(settings.LaunchAtWindowsStartup);
    }

    [Fact]
    public void ExistingSettings_WithoutStartupKey_KeepModelDefaultOff()
    {
        // 旧版本保存过设置但没写这个键：按“已保存过设置”处理，不擅自开启自启。
        File.WriteAllText(SettingsPath, """{ "uiTheme": "frost" }""");
        var store = new SettingsStore(_tempRoot);

        var settings = store.Load();

        Assert.False(store.LastLoadWasFreshInstall);
        Assert.False(settings.LaunchAtWindowsStartup);
    }

    [Fact]
    public void CorruptSettings_AreNotTreatedAsFreshInstall()
    {
        File.WriteAllText(SettingsPath, "{ not json");
        var store = new SettingsStore(_tempRoot);

        var settings = store.Load();

        Assert.False(store.LastLoadWasFreshInstall);
        Assert.False(settings.LaunchAtWindowsStartup);
    }

    [Fact]
    public void FreshInstall_FlagClearsAfterSave()
    {
        var store = new SettingsStore(_tempRoot);
        var settings = store.Load();
        Assert.True(store.LastLoadWasFreshInstall);

        store.Save(settings);
        var reloaded = store.Load();

        Assert.False(store.LastLoadWasFreshInstall);
        Assert.True(reloaded.LaunchAtWindowsStartup);
    }

    [Fact]
    public void LegacyPowerAndFanFields_LoadWithoutError_AndArePreservedOnSave()
    {
        const string legacy = """
        {
          "currentTdpWatts": 30,
          "batteryTdpWatts": 18,
          "acTdpWatts": 45,
          "powerLinkageEnabled": true,
          "flatPowerLock": true,
          "unlockThreeStagePower": true,
          "slowPptWatts": 32,
          "fastPptWatts": 40,
          "fanMode": "manual",
          "manualFanPercent": 70,
          "steadyEcoMode": "auto",
          "launchAtWindowsStartup": true,
          "perGameProfiles": {
            "steam_123": { "gameId": "steam_123", "gameName": "Test", "enabled": true, "tdpWatts": 22, "refreshRateHz": 60 }
          }
        }
        """;
        File.WriteAllText(SettingsPath, legacy);
        var store = new SettingsStore(_tempRoot);

        var settings = store.Load();

        Assert.False(store.LastLoadWasFreshInstall);
        Assert.Equal(30, settings.CurrentTdpWatts);
        Assert.True(settings.PowerLinkageEnabled);
        Assert.True(settings.FlatPowerLock);
        Assert.Equal("manual", settings.FanMode);
        Assert.Equal(22, settings.PerGameProfiles["steam_123"].TdpWatts);

        // 不删除旧内容：保存后旧字段仍在文件里
        store.Save(settings);
        string raw = File.ReadAllText(SettingsPath);
        Assert.Contains("\"currentTdpWatts\": 30", raw);
        Assert.Contains("\"powerLinkageEnabled\": true", raw);
        Assert.Contains("\"fanMode\": \"manual\"", raw);
    }

    [Fact]
    public void HardwareServiceClient_SetTdpAndSetFan_RefuseWithoutTouchingThePipe()
    {
        // 即使旧设置里有 TDP / 风扇值，客户端也不会向硬件服务发送写请求（没有管道时也立即返回）。
        var client = new HardwareServiceClient();

        var tdp = client.SetTdp(30, 32, 40);
        Assert.False(tdp.Ok);
        Assert.Equal(AllyDeckFeatureScope.PowerManagedExternallyMessage, tdp.Error);

        var fan = client.SetFan("manual", 70, 60);
        Assert.False(fan.Ok);
        Assert.Equal(AllyDeckFeatureScope.PowerManagedExternallyMessage, fan.Error);
    }

    [Theory]
    [InlineData(true, 30, 25.4, 45, 25)]
    [InlineData(true, 0, 17.6, 45, 18)]
    [InlineData(true, 30, null, 45, 0)]
    [InlineData(false, 30, 25.0, 45, 0)]
    [InlineData(true, 30, double.NaN, 45, 0)]
    public void OsdTarget_UsesHardwareSplNotStaleSetting(bool serviceRunning, int applied, double? spl, int setting, int expected)
    {
        Assert.Equal(expected, AllyDeckFeatureScope.ResolveOsdTargetWatts(serviceRunning, applied, spl, setting));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void RtssOsd_OmitsTargetWhenUnknown(int level)
    {
        var m = new RtssOsdMetrics(
            CurrentFps: 60, FrameTimeMs: 16.6, ApuPowerWatts: 21, TargetTdpWatts: 0,
            GpuUsagePercent: 80, GfxClockMhz: 2000, GpuTempC: 60, CpuUsagePercent: 20, CpuClockMhz: 3000, CpuTempC: 58,
            VramUsedMb: 4000, VramTotalMb: 8192, UsedRamGb: 10, FanRpm: 2500, HasBattery: true, BatteryPercent: 70,
            SystemDrawWatts: 25, PowerRuntimeMode: "battery", BatteryDischargeWatts: 25, BatteryPowerWatts: null,
            EstimatedStandbyMinutes: 120);

        string text = RtssOsdFormatter.BuildPayload(level, m).Text;

        Assert.DoesNotContain("/0W", text);
        Assert.Contains("APU <C3>21<C7>W", text);

        string withTarget = RtssOsdFormatter.BuildPayload(level, m with { TargetTdpWatts = 25 }).Text;
        Assert.Contains("APU <C3>21<C7>/25W", withTarget);
    }
}
