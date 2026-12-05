using System.IO;
using Microsoft.Win32;

namespace HaloDeck.App.Native;

internal static class PagefileRegistry
{
    internal const string Command = "--configure-system-pagefile";

    internal static void Configure()
    {
        if (!Win32Interop.IsCurrentProcessElevated())
            throw new UnauthorizedAccessException("配置系统分页文件需要管理员权限");

        string systemRoot = Path.GetPathRoot(Environment.SystemDirectory)
            ?? throw new InvalidOperationException("无法确认 Windows 系统盘");
        using var key = Registry.LocalMachine.OpenSubKey(
            @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", writable: true)
            ?? throw new InvalidOperationException("无法打开分页文件注册表项");

        key.SetValue("PagingFiles", new[] { FormatEntry(systemRoot) }, RegistryValueKind.MultiString);
    }

    internal static string FormatEntry(string systemRoot) => $"{Path.Combine(systemRoot, "pagefile.sys")} 24576 40960";
}
