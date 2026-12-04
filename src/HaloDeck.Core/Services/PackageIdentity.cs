using System.Runtime.InteropServices;
using System.Text;

namespace HaloDeck.Core.Services;

/// <summary>
/// 判断当前进程是否带 MSIX 包身份（AllyDeck 打包运行时为 true；便携版 / 开发调试为 false）。
/// 打包运行时安装目录（WindowsApps）只读且每个版本路径不同，所以：
/// - 不能原地替换 exe 自更新；
/// - 开机自启 / 提权重启要走稳定的 appExecutionAlias 路径，而不是 Environment.ProcessPath。
/// </summary>
public static class PackageIdentity
{
    /// <summary>Package.appxmanifest 里 uap3:AppExecutionAlias 声明的别名。</summary>
    public const string ExecutionAliasFileName = "AllyDeck.exe";

    private const int AppModelErrorNoPackage = 15700;
    private const int ErrorInsufficientBuffer = 122;

    private static readonly Lazy<string?> FullNameLazy = new(QueryPackageFullName);

    public static string? PackageFullName => FullNameLazy.Value;

    public static bool IsPackaged => !string.IsNullOrEmpty(PackageFullName);

    /// <summary>%LOCALAPPDATA%\Microsoft\WindowsApps\AllyDeck.exe（包更新后路径不变）。</summary>
    public static string ExecutionAliasPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Microsoft", "WindowsApps", ExecutionAliasFileName);

    /// <summary>
    /// 需要“以包身份重新启动自己”时用的路径：打包运行且别名存在 → 别名；否则 → 当前 exe 路径。
    /// 直接按 WindowsApps 下的物理路径启动会丢失包身份（连不上小组件的 AppService），且包更新后路径失效。
    /// </summary>
    public static string? ResolveSelfLaunchPath(string? processPath)
    {
        if (IsPackaged)
        {
            try
            {
                string alias = ExecutionAliasPath;
                // 别名是 AppExecLink 重解析点，File.Exists 对它返回 true
                if (File.Exists(alias)) return alias;
            }
            catch
            {
                // fall through to process path
            }
        }
        return processPath;
    }

    private static string? QueryPackageFullName()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            int length = 0;
            int rc = GetCurrentPackageFullName(ref length, null);
            if (rc == AppModelErrorNoPackage) return null;
            if (rc != ErrorInsufficientBuffer || length <= 0) return null;
            var buffer = new StringBuilder(length);
            rc = GetCurrentPackageFullName(ref length, buffer);
            return rc == 0 ? buffer.ToString() : null;
        }
        catch
        {
            // Pre-Windows 8 or API missing: treat as unpackaged
            return null;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, StringBuilder? packageFullName);
}
