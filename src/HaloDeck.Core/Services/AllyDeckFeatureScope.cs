namespace HaloDeck.Core.Services;

/// <summary>
/// AllyDeck 的功能范围开关（见 docs/plans/allydeck-design.md “功能范围”）。
///
/// Ally X 上的 TDP（SPL / sPPT / fPPT）和风扇 / EC 交给华硕 Armoury Crate 管理，AllyDeck 不再写入这两类设置，
/// 避免两个程序互相覆盖。只保留“读”：APU 功耗、温度、风扇转速等遥测照常提供给 OSD、状态条和总控页。
/// 稳帧省电（Steady Eco：CPU EPP / 核心净空 / 外设省电）同属功耗调节，一并关闭。
///
/// 这里是唯一的开关：硬件服务客户端、硬件服务进程（--hw-service）和 WebUiBridge 的所有写入路径都检查它。
/// </summary>
public static class AllyDeckFeatureScope
{
    public const string PowerManagedExternallyMessage = "功耗与风扇请在 Armoury Crate 中设置";

    /// <summary>TDP 调节、风扇 / EC 控制以及相关自动套用逻辑是否启用。AllyDeck 固定为 false。</summary>
    public static bool PowerAndFanControlEnabled { get; } = false;

    /// <summary>稳帧省电（Steady Eco）是否启用。AllyDeck 固定为 false。</summary>
    public static bool SteadyEcoEnabled { get; } = false;

    /// <summary>
    /// OSD / 浮窗里 “APU 实际/目标 W” 的目标值。
    /// 功耗控制关闭时不再显示 AllyDeck 设置里残留的 TDP，而是显示硬件服务从 SMU 读回的当前 SPL
    /// （即 Armoury Crate 设定的值）；读不到时返回 0，调用方应省略 “/xW”。
    /// </summary>
    public static int ResolveOsdTargetWatts(bool serviceRunning, int appliedTdpWatts, double? hardwareSplWatts, int settingsTdpWatts)
    {
        if (PowerAndFanControlEnabled)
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
