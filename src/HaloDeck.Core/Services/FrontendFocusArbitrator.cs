using HaloDeck.Core.MultiScreen;

namespace HaloDeck.Core.Services;

public enum ForegroundOwner { Other, XboxShell, GameBar, Game, Self }

/// <summary>
/// Pure focus &amp; controller-target arbitration rules ensuring HaloDeck UI and a game
/// never process controller input simultaneously.
/// </summary>
public static class FrontendFocusArbitrator
{
    public const double SummonFocusGraceMs = 450.0;
    public const int ConsoleFocusRetryWindowMs = 1000;
    public const long RecentGamepadCloseWindowMs = 350;
    public const int MaxCloseReleaseWaitMs = 2500;
    public const int PostReleaseDrainMs = 160;

    public static ForegroundOwner ClassifyForeground(string? processName, bool isSelf, bool isTrackedGame)
    {
        if (isSelf) return ForegroundOwner.Self;
        return WindowFilter.NormalizeProcessName(processName).ToUpperInvariant() switch
        {
            "GAMEBAR.EXE" or "GAMEBARFTSERVER.EXE" or "GAMEBARPRESENCEWRITER.EXE" or
                "XBOXGAMEBARWIDGETS.EXE" or "ALLYDECK.GAMEBARWIDGET.EXE" => ForegroundOwner.GameBar,
            "XBOXAPP.EXE" or "XBOXPCAPP.EXE" or "XBOXPCAPPFT.EXE" => ForegroundOwner.XboxShell,
            _ => isTrackedGame ? ForegroundOwner.Game : ForegroundOwner.Other
        };
    }

    public static bool IsGameBarProtected(ForegroundOwner owner, bool widgetVisible)
        => widgetVisible || owner == ForegroundOwner.GameBar;

    public static bool CanChangeForegroundOrZOrder(ForegroundOwner owner, bool widgetVisible, bool xboxShellOnly = false)
        => !IsGameBarProtected(owner, widgetVisible) && (!xboxShellOnly || owner == ForegroundOwner.XboxShell);

    public static bool HasGameBarReleasedForeground(ForegroundOwner owner, bool widgetVisible, bool hasForeground)
        => hasForeground && !IsGameBarProtected(owner, widgetVisible);

    public static bool ShouldRequestGameBarDismissal(ForegroundOwner owner, bool widgetVisible, bool widgetActive)
        => owner == ForegroundOwner.GameBar || (owner == ForegroundOwner.XboxShell && widgetVisible && widgetActive);

    public static bool ShouldEngageCloseFocusShield(
        bool isAnyButtonOrTriggerHeld,
        long msSinceLastButtonOrTrigger,
        bool isEscapeKeyHeld)
    {
        if (isAnyButtonOrTriggerHeld || isEscapeKeyHeld)
        {
            return true;
        }

        return msSinceLastButtonOrTrigger >= 0 && msSinceLastButtonOrTrigger <= RecentGamepadCloseWindowMs;
    }

    public static string? ResolveActiveUiTarget(
        bool qamInteractiveVisible,
        bool qamActiveOrForeground,
        bool mainVisible,
        bool mainActiveOrForeground,
        bool desktopHasNoForeground,
        bool qamFocusBlockedByElevation = false,
        bool tabTipVisible = false,
        bool consoleAboveXboxShellAfterSummon = false,
        bool gameBarOpen = false)
    {
        if (tabTipVisible || gameBarOpen)
        {
            return null;
        }

        if (qamInteractiveVisible && (qamActiveOrForeground || desktopHasNoForeground || qamFocusBlockedByElevation))
        {
            return "qam";
        }

        if (mainVisible && (mainActiveOrForeground || desktopHasNoForeground || consoleAboveXboxShellAfterSummon))
        {
            return "console";
        }

        return null;
    }

    public static string? ResolveActiveGamepadTarget(string? desktopUiTarget, bool gameBarOpen, bool widgetActive)
        => gameBarOpen ? (widgetActive ? "gamebar" : null) : desktopUiTarget;

    public static bool CanKeepConsoleNavigationOverXboxShell(
        bool xboxShellForeground,
        bool withinSummonWindow,
        bool sameShellAsCurrentFallback)
        => xboxShellForeground && (withinSummonWindow || sameShellAsCurrentFallback);

    public static bool ShouldRetryConsoleForeground(
        bool withinSummonWindow,
        bool consoleInteractive,
        bool mainFocused,
        bool tabTipVisible,
        ForegroundOwner owner,
        bool widgetVisible)
        => withinSummonWindow && consoleInteractive && !mainFocused && !tabTipVisible &&
           CanChangeForegroundOrZOrder(owner, widgetVisible, xboxShellOnly: true);

    public static bool ShouldReassertQamForeground(
        bool qamInteractiveVisible,
        double msSinceShown,
        nint foregroundHwnd,
        bool qamIsForeground,
        bool gameBarOpen = false)
    {
        if (!qamInteractiveVisible || foregroundHwnd == 0 || qamIsForeground || gameBarOpen)
        {
            return false;
        }

        return msSinceShown >= 0 && msSinceShown < SummonFocusGraceMs;
    }

    public static bool ShouldAutoDismissQamOnExternalForeground(
        bool qamInteractiveVisible,
        double msSinceShown,
        nint foregroundHwnd,
        uint foregroundPid,
        uint selfPid,
        bool tabTipVisible,
        bool externalForegroundIsElevated = false,
        bool selfIsElevated = false)
    {
        if (!qamInteractiveVisible || foregroundHwnd == 0 || tabTipVisible)
        {
            return false;
        }

        if (foregroundPid == 0 || foregroundPid == selfPid)
        {
            return false;
        }

        // When a non-elevated HaloDeck opens QAM over an admin-elevated game (e.g. Endfield / NTE),
        // Windows UIPI prevents SetForegroundWindow from taking focus away from the game.
        // Never auto-dismiss QAM solely because UIPI kept foreground on the elevated game.
        if (externalForegroundIsElevated && !selfIsElevated)
        {
            return false;
        }

        return msSinceShown >= SummonFocusGraceMs;
    }
}
