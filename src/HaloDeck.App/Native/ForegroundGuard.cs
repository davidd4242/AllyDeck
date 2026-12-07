using System.Diagnostics;
using System.Text;
using HaloDeck.App.Bridge;
using HaloDeck.App.Native.MultiScreen;
using HaloDeck.Core.MultiScreen;
using HaloDeck.Core.Services;

namespace HaloDeck.App.Native;

internal static class ForegroundGuard
{
    private const int SurfaceCacheMs = 250;
    private const int DecisionLogIntervalMs = 2000;
    private static readonly object SurfaceGate = new();
    private static readonly object DecisionLogGate = new();
    private static readonly Dictionary<string, long> RecentDecisions = new();
    private static GameBarSurface? _visibleSurface;
    private static long _surfaceCacheExpiresAt;
    private static int _waitingForGameBarDismissal;
    private static App? CurrentApp => System.Windows.Application.Current as App;

    private readonly record struct GameBarSurface(string ProcessName, string ClassName, long Width, long Height);

    public static ForegroundOwner Classify(nint hwnd)
    {
        var (pid, name) = ResolveWindowProcess(hwnd);
        return FrontendFocusArbitrator.ClassifyForeground(name, pid == Environment.ProcessId,
            pid != 0 && pid == CurrentApp?.TrackedGameProcessId);
    }

    private static (int Pid, string? Name) ResolveWindowProcess(nint hwnd, Dictionary<int, string?>? processNames = null)
    {
        if (hwnd == 0) return default;
        Win32Interop.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid > int.MaxValue) return default;
        if (pid == (uint)Environment.ProcessId) return ((int)pid, null);

        int processId = (int)pid;
        string? name = TryGetProcessName(processId, processNames);
        if (WindowFilter.NormalizeProcessName(name).Equals(WindowFilter.UwpFrameHostProcess, StringComparison.OrdinalIgnoreCase))
        {
            int childPid = Win32WindowEnumerator.FindUwpCorePid(hwnd, processId);
            if (childPid > 0)
            {
                processId = childPid;
                name = TryGetProcessName(processId, processNames);
            }
        }
        return (processId, name);
    }

    private static GameBarSurface? FindGameBarSurface(bool refresh)
    {
        lock (SurfaceGate)
        {
            if (!refresh && Environment.TickCount64 < _surfaceCacheExpiresAt) return _visibleSurface;

            var processNames = new Dictionary<int, string?>();
            GameBarSurface? surface = null;
            bool InspectWindow(nint hwnd, nint lParam)
            {
                if (!Win32Interop.IsWindowVisible(hwnd) ||
                    !Win32Interop.GetWindowRect(hwnd, out var rect)) return true;

                var (_, name) = ResolveWindowProcess(hwnd, processNames);
                if (name is null || !FrontendFocusArbitrator.IsGameBarSurfaceProcess(name)) return true;

                long width = (long)rect.Right - rect.Left;
                long height = (long)rect.Bottom - rect.Top;
                bool intersectsMonitor = Win32Interop.MonitorFromRect(ref rect, Win32Interop.MONITOR_DEFAULTTONULL) != 0;
                int exStyle = Win32Interop.GetWindowLong(hwnd, Win32Interop.GWL_EXSTYLE);
                bool hasZeroLayeredAlpha = (exStyle & Win32Interop.WS_EX_LAYERED) != 0 &&
                    Win32Interop.GetLayeredWindowAttributes(hwnd, out _, out byte alpha, out uint flags) &&
                    (flags & Win32Interop.LWA_ALPHA) != 0 && alpha == 0;
                if (!FrontendFocusArbitrator.IsVisibleGameBarSurface(width, height, intersectsMonitor,
                        MultiScreenNative.ReadWindowCloak(hwnd),
                        isTransparent: (exStyle & Win32Interop.WS_EX_TRANSPARENT) != 0,
                        hasZeroLayeredAlpha: hasZeroLayeredAlpha,
                        isIconic: Win32Interop.IsIconic(hwnd),
                        isNoActivate: (exStyle & Win32Interop.WS_EX_NOACTIVATE) != 0,
                        isToolWindow: (exStyle & Win32Interop.WS_EX_TOOLWINDOW) != 0)) return true;

                var className = new StringBuilder(256);
                Win32Interop.GetClassNameW(hwnd, className, className.Capacity);
                surface = new GameBarSurface(name, className.ToString(), width, height);
                return false;
            }
            if (!Win32Interop.EnumDesktopWindows(0, InspectWindow, 0) && surface is null)
                Win32Interop.EnumWindows(InspectWindow, 0);
            _visibleSurface = surface;
            _surfaceCacheExpiresAt = Environment.TickCount64 + SurfaceCacheMs;
            return surface;
        }
    }

    public static GameBarForegroundClaims GetClaims(ForegroundOwner owner, bool refreshSurface = false)
        => GetClaims(owner, out _, refreshSurface);

    private static GameBarForegroundClaims GetClaims(ForegroundOwner owner, out GameBarSurface? surface, bool refreshSurface = false)
    {
        surface = FindGameBarSurface(refreshSurface || owner == ForegroundOwner.GameBar);
        bool surfacePresent = surface is not null;
        return CurrentApp?.ReadGameBarForegroundClaims(surfacePresent) ?? new GameBarForegroundClaims { SurfacePresent = surfacePresent };
    }

    public static bool IsProtected(nint hwnd, bool refreshSurface = false)
    {
        var owner = Classify(hwnd);
        return FrontendFocusArbitrator.IsGameBarProtected(owner, GetClaims(owner, refreshSurface));
    }

    public static bool IsGameBarOpen(nint hwnd, bool refreshSurface = false)
    {
        var owner = Classify(hwnd);
        return FrontendFocusArbitrator.IsGameBarOpen(owner, CurrentApp?.IsGameBarOverlayOpen == true,
            GetClaims(owner, refreshSurface));
    }

    public static bool TryAllow(string callSite, bool xboxShellOnly = false, nint? expectedForeground = null)
    {
        nint hwnd = Win32Interop.GetForegroundWindow();
        var owner = Classify(hwnd);
        var claims = GetClaims(owner, out var surface);
        bool allowed = FrontendFocusArbitrator.CanChangeForegroundOrZOrder(owner, claims, xboxShellOnly)
            && (expectedForeground is null || expectedForeground == hwnd) && hwnd == Win32Interop.GetForegroundWindow();
        LogDecision(callSite, owner, claims, surface, blocked: !allowed);
        if (!allowed) return false;

        // A widget claim can become active without changing the foreground HWND.
        nint latest = Win32Interop.GetForegroundWindow();
        var latestOwner = latest == hwnd ? owner : Classify(latest);
        var latestClaims = GetClaims(latestOwner, out var latestSurface, refreshSurface: true);
        if (latest == hwnd && FrontendFocusArbitrator.CanChangeForegroundOrZOrder(latestOwner, latestClaims, xboxShellOnly) &&
            latest == Win32Interop.GetForegroundWindow()) return true;
        LogDecision(callSite + ".Recheck", latestOwner, latestClaims, latestSurface, blocked: true);
        return false;
    }

    private static void LogDecision(
        string callSite, ForegroundOwner owner, GameBarForegroundClaims claims, GameBarSurface? surface, bool blocked)
    {
        string category = owner switch
        {
            ForegroundOwner.XboxShell => "xboxShell",
            ForegroundOwner.GameBar => "gameBar",
            ForegroundOwner.Game => "game",
            ForegroundOwner.Self => "self",
            _ => "other"
        };
        string message = $"foreground callSite={callSite} foreground={category} blocked={(blocked ? "true" : "false")}";
        if (claims.SurfacePresent && !FrontendFocusArbitrator.IsGameBarProtected(owner, claims))
            message += " surfaceOnly=true";
        if (blocked)
        {
            message += $" coldStart={claims.ColdStart} connectPending={claims.ConnectPending} connecting={claims.Connecting}" +
                       $" widgetVisible={claims.WidgetVisible} surfacePresent={claims.SurfacePresent} stale={claims.Stale}";
            if (surface is { } window)
            {
                message += $" surfaceProcess={window.ProcessName} surfaceClass={window.ClassName}" +
                           $" surfaceWidth={window.Width} surfaceHeight={window.Height}";
            }
        }

        lock (DecisionLogGate)
        {
            long now = Environment.TickCount64;
            if (RecentDecisions.TryGetValue(message, out long last) && now - last < DecisionLogIntervalMs) return;
            foreach (var entry in RecentDecisions.ToArray())
            {
                if (now - entry.Value >= DecisionLogIntervalMs) RecentDecisions.Remove(entry.Key);
            }
            RecentDecisions[message] = now;
            BridgeLog.Write(message);
        }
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
                var owner = Classify(foreground);
                bool released = FrontendFocusArbitrator.HasGameBarReleasedForeground(
                    owner, GetClaims(owner), foreground != 0 && foreground == Win32Interop.GetForegroundWindow());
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

    private static string? TryGetProcessName(int pid, Dictionary<int, string?>? processNames)
    {
        if (processNames is null) return ReadProcessName(pid);
        if (processNames.TryGetValue(pid, out string? name)) return name;
        name = ReadProcessName(pid);
        processNames.Add(pid, name);
        return name;
    }

    private static string? ReadProcessName(int pid)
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
