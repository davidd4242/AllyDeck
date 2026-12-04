namespace HaloDeck.Core.Services;

/// <summary>
/// AllyDeck 的功能范围开关（见 docs/plans/allydeck-design.md “功能范围”）。
///
/// Ally X 上的 TDP（SPL / sPPT / fPPT）、风扇 / EC、稳帧省电和 CPU 限频默认交给华硕 Armoury Crate，
/// AllyDeck 只保留“读”：APU 功耗、温度、风扇转速等遥测照常提供给 OSD、状态条和总控页。
/// 用户可以在设置里打开“由 AllyDeck 管理功耗与风扇”（<c>AppSettings.EnablePowerAndFanControl</c>），
/// 打开后恢复 HaloDeck 原有的全部行为。
///
/// 这里保存当前进程里的运行时状态，由 WebUiBridge 在启动和切换时用 <see cref="SetPowerAndFanControl"/> 写入；
/// 硬件服务客户端和 WebUiBridge 的所有写入路径都检查它。硬件服务进程（--hw-service，SYSTEM 账户）
/// 是另一个进程，由客户端通过管道操作 <c>set_power_control</c> 同步。
/// </summary>
public static class AllyDeckFeatureScope
{
    public const string PowerManagedExternallyMessage = "功耗与风扇由 Armoury Crate 管理";

    /// <summary>settings.json 里新装 / 旧版设置的默认值：关闭（交给 Armoury Crate）。</summary>
    public const bool DefaultPowerAndFanControlEnabled = false;

    private static volatile bool _powerAndFanControlEnabled = DefaultPowerAndFanControlEnabled;

    /// <summary>TDP 调节、风扇 / EC 控制、CPU 限频以及相关自动套用逻辑当前是否启用。</summary>
    public static bool PowerAndFanControlEnabled => _powerAndFanControlEnabled;

    /// <summary>稳帧省电（Steady Eco）与功耗控制使用同一个开关。</summary>
    public static bool SteadyEcoEnabled => _powerAndFanControlEnabled;

    /// <summary>切换运行时状态，返回状态是否发生变化。</summary>
    public static bool SetPowerAndFanControl(bool enabled)
    {
        bool previous = _powerAndFanControlEnabled;
        _powerAndFanControlEnabled = enabled;
        return previous != enabled;
    }

    /// <summary>
    /// OSD / 浮窗里 “APU 实际/目标 W” 的目标值。
    /// 开关打开时与 HaloDeck 原逻辑一致（服务已套用的瓦数，否则设置里的瓦数）；
    /// 关闭时不显示设置里残留的 TDP，而是显示硬件服务从 SMU 读回的当前 SPL（即 Armoury Crate 的设定），
    /// 读不到时返回 0，调用方应省略 “/xW”。
    /// </summary>
    public static int ResolveOsdTargetWatts(bool serviceRunning, int appliedTdpWatts, double? hardwareSplWatts, int settingsTdpWatts)
        => ResolveOsdTargetWatts(PowerAndFanControlEnabled, serviceRunning, appliedTdpWatts, hardwareSplWatts, settingsTdpWatts);

    public static int ResolveOsdTargetWatts(bool powerControlEnabled, bool serviceRunning, int appliedTdpWatts, double? hardwareSplWatts, int settingsTdpWatts)
    {
        if (powerControlEnabled)
        {
            return serviceRunning && appliedTdpWatts > 0 ? appliedTdpWatts : settingsTdpWatts;
        }

        if (serviceRunning && hardwareSplWatts is double spl && spl > 0 && !double.IsNaN(spl) && !double.IsInfinity(spl))
        {
            return (int)Math.Round(spl, MidpointRounding.AwayFromZero);
        }

        return 0;
    }
}
