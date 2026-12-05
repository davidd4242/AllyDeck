using System.Diagnostics;
using HaloDeck.App.Bridge;
using HaloDeck.App.Native.MultiScreen;
using HaloDeck.Core.MultiScreen;
using HaloDeck.Core.Services;

namespace HaloDeck.App.Native;

internal static class ForegroundGuard
{
    private static int _waitingForGameBarDismissal;
    private static App? CurrentApp => System.Windows.Application.Current as App;
    // Cover the AppService connection gap before the first widgetVisibility message arrives.
    public static bool HasGameBarClaim => CurrentApp?.HasGameBarForegroundClaim == true;

    public static ForegroundOwner Classify(nint hwnd)
    {
        if (hwnd == 0) return ForegroundOwner.Other;
        Win32Interop.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid > int.MaxValue) return ForegroundOwner.Other;
        if (pid == (uint)Environment.ProcessId) return ForegroundOwner.Self;

        int processId = (int)pid;
        string? name = TryGetProcessName(processId);
        if (WindowFilter.NormalizeProcessName(name).Equals(WindowFilter.UwpFrameHostProcess, StringComparison.OrdinalIgnoreCase))
        {
            int childPid = Win32WindowEnumerator.FindUwpCorePid(hwnd, processId);
            if (childPid > 0)
            {
                processId = childPid;
                name = TryGetProcessName(processId);
            }
        }
        return FrontendFocusArbitrator.ClassifyForeground(name, processId == Environment.ProcessId,
            processId == CurrentApp?.TrackedGameProcessId);
    }

    public static bool IsProtected(nint hwnd)
        => FrontendFocusArbitrator.IsGameBarProtected(Classify(hwnd), HasGameBarClaim);

    public static bool TryAllow(string callSite, bool xboxShellOnly = false, nint? expectedForeground = null)
    {
        nint hwnd = Win32Interop.GetForegroundWindow();
        var owner = Classify(hwnd);
        bool allowed = FrontendFocusArbitrator.CanChangeForegroundOrZOrder(owner, HasGameBarClaim, xboxShellOnly)
            && (expectedForeground is null || expectedForeground == hwnd) && hwnd == Win32Interop.GetForegroundWindow();
        LogDecision(callSite, owner, blocked: !allowed);
        if (!allowed) return false;

        // The audit log can do disk I/O. Recheck after it before calling a window API.
        nint latest = Win32Interop.GetForegroundWindow();
        if (latest == hwnd && !HasGameBarClaim) return true;
        LogDecision(callSite + ".Recheck", latest == hwnd ? owner : Classify(latest), blocked: true);
        return false;
    }

    private static void LogDecision(string callSite, ForegroundOwner owner, bool blocked)
    {
        string category = owner switch
        {
            ForegroundOwner.XboxShell => "xboxShell",
            ForegroundOwner.GameBar => "gameBar",
            ForegroundOwner.Game => "game",
            ForegroundOwner.Self => "self",
            _ => "other"
        };
        BridgeLog.Write($"foreground callSite={callSite} foreground={category} blocked={(blocked ? "true" : "false")}");
    }

    public static async Task<bool> WaitForGameBarDismissalAsync(bool widgetActive)
    {
        if (!IsProtected(Win32Interop.GetForegroundWindow())) return true;
        if (Interlocked.CompareExchange(ref _waitingForGameBarDismissal, 1, 0) != 0) return false;
        try
        {
            // Request normal dismissal once. Never activate an app as a way to dismiss Game Bar.
            Win32Interop.RequestGameBarDismissal(widgetActive);
            long deadline = Environment.TickCount64 + 3000;
            bool releasedOnLastPoll = false;
            while (Environment.TickCount64 < deadline && CurrentApp?.Dispatcher.HasShutdownStarted != true)
            {
                nint foreground = Win32Interop.GetForegroundWindow();
                bool released = FrontendFocusArbitrator.HasGameBarReleasedForeground(
                    Classify(foreground), HasGameBarClaim, foreground != 0 && foreground == Win32Interop.GetForegroundWindow());
                if (released && releasedOnLastPoll) return true;
                releasedOnLastPoll = released;
                await Task.Delay(75);
            }
            BridgeLog.Write("Game Bar handoff ended without confirmed dismissal");
            return false;
        }
        finally
        {
            Interlocked.Exchange(ref _waitingForGameBarDismissal, 0);
        }
    }

    public static void RequireAllowed(string callSite)
    {
        if (!TryAllow(callSite)) throw new InvalidOperationException("请先收起 Game Bar 后再试。");
    }

    private static string? TryGetProcessName(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName;
        }
        catch (InvalidOperationException) { return null; }
        catch (ArgumentException) { return null; }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }
}
