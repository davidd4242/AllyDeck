namespace HaloDeck.Core.MultiScreen;

/// <summary>
/// “用户可见的顶层窗口”过滤规则（纯逻辑）：可见、非工具窗口、无 owner、标题非空，
/// 排除 AllyDeck 自己、Game Bar 和 shell 窗口。
/// </summary>
public static class WindowFilter
{
    public const uint WS_EX_TOOLWINDOW = 0x00000080;
    public const uint WS_EX_NOACTIVATE = 0x08000000;
    public const uint WS_EX_APPWINDOW = 0x00040000;
    public const uint WS_CHILD = 0x40000000;
    public const uint WS_CAPTION = 0x00C00000;
    public const uint WS_THICKFRAME = 0x00040000;
    public const uint WS_MINIMIZE = 0x20000000;
    public const uint WS_MAXIMIZE = 0x01000000;

    public const string UwpFrameClass = "ApplicationFrameWindow";
    public const string UwpFrameHostProcess = "ApplicationFrameHost.exe";
    public const string CoreWindowClass = "Windows.UI.Core.CoreWindow";

    /// <summary>Game Bar、shell、输入法等不该出现在列表里的进程。</summary>
    public static readonly IReadOnlySet<string> ExcludedProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "GameBar.exe",
        "GameBarFTServer.exe",
        "GameBarPresenceWriter.exe",
        "XboxGameBarWidgets.exe",
        "AllyDeck.GameBarWidget.exe",
        "HaloDeck.exe",
        "ShellExperienceHost.exe",
        "StartMenuExperienceHost.exe",
        "SearchHost.exe",
        "SearchApp.exe",
        "SearchUI.exe",
        "TextInputHost.exe",
        "LockApp.exe",
        "ShellHost.exe",
        "Widgets.exe",
        "WidgetBoard.exe",
        "SystemSettingsBroker.exe",
        "ScreenClippingHost.exe",
        "PeopleExperienceHost.exe",
        "LogonUI.exe",
    };

    /// <summary>shell / 桌面 / 任务栏窗口类。</summary>
    public static readonly IReadOnlySet<string> ExcludedClasses = new HashSet<string>(StringComparer.Ordinal)
    {
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Progman",
        "WorkerW",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "XamlExplorerHostIslandWindow",
        "Windows.UI.Core.CoreWindow",
        "Ghost",
        "MultitaskingViewFrame",
        "TaskListThumbnailWnd",
        "ForegroundStaging",
        "Shell_InputSwitchTopLevelWindow",
        "AllyDeckFlashOverlay",
        "AllyDeckMultiScreenHost",
    };

    public static bool IsFseShell(string processName, bool coversMonitor)
        => processName.Equals("XboxPcAppFT.exe", StringComparison.OrdinalIgnoreCase)
           || (coversMonitor && (processName.Equals("XboxPcApp.exe", StringComparison.OrdinalIgnoreCase)
                                 || processName.Equals("XboxApp.exe", StringComparison.OrdinalIgnoreCase)));

    public static bool IsEligible(WindowCandidate c, int selfProcessId, bool fseActive = false)
    {
        if (c.Handle == 0) return false;
        if (!c.IsVisible) return false;
        if ((c.Style & WS_CHILD) != 0) return false;
        if ((c.ExStyle & WS_EX_TOOLWINDOW) != 0) return false;
        if (c.HasOwner) return false;
        if (c.Cloak != WindowCloak.None &&
            !(fseActive && c.Cloak == WindowCloak.Shell && c.IsOnCurrentVirtualDesktop == true &&
              c.ProcessName.Length > 0 && (!IsUwpFrame(c) || c.HasLiveUwpContent))) return false;
        if (string.IsNullOrWhiteSpace(c.Title)) return false;
        if (c.ProcessId == selfProcessId && selfProcessId != 0) return false;
        if (c.IsFseShell || ExcludedClasses.Contains(c.ClassName)) return false;
        if (!string.IsNullOrEmpty(c.ProcessName) && ExcludedProcesses.Contains(c.ProcessName)) return false;
        return true;
    }

    public static bool IsUwpFrame(WindowCandidate c)
        => string.Equals(c.ClassName, UwpFrameClass, StringComparison.Ordinal)
           || string.Equals(c.ProcessName, UwpFrameHostProcess, StringComparison.OrdinalIgnoreCase);

    /// <summary>进程名统一为带 .exe 的形式。</summary>
    public static string NormalizeProcessName(string? name)
    {
        string n = (name ?? "").Trim();
        if (n.Length == 0) return "";
        n = Path.GetFileName(n);
        return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n : n + ".exe";
    }
}
