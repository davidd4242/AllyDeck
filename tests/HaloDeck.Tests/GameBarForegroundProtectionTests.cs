using HaloDeck.Core.MultiScreen;
using HaloDeck.Core.Services;
using Xunit;

namespace HaloDeck.Tests;

public sealed class GameBarForegroundProtectionTests
{
    [Theory]
    [InlineData("GameBar", false, false, ForegroundOwner.GameBar)]
    [InlineData("gamebarftserver.exe", false, false, ForegroundOwner.GameBar)]
    [InlineData("GameBarPresenceWriter", false, false, ForegroundOwner.GameBar)]
    [InlineData("XboxGameBarWidgets.exe", false, false, ForegroundOwner.GameBar)]
    [InlineData("AllyDeck.GameBarWidget", false, false, ForegroundOwner.GameBar)]
    [InlineData("XboxPcApp", false, false, ForegroundOwner.XboxShell)]
    [InlineData("XboxPcAppFT.exe", false, false, ForegroundOwner.XboxShell)]
    [InlineData("XboxApp", false, false, ForegroundOwner.XboxShell)]
    [InlineData("HaloDeck", true, false, ForegroundOwner.Self)]
    [InlineData("SomeGame", false, true, ForegroundOwner.Game)]
    [InlineData("XboxSomethingElse", false, false, ForegroundOwner.Other)]
    public void DistinguishesXboxShellGameBarAndOtherForegroundOwners(
        string processName, bool isSelf, bool isTrackedGame, ForegroundOwner expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.ClassifyForeground(processName, isSelf, isTrackedGame));
    }

    [Theory]
    [InlineData("GameBar.exe", true)]
    [InlineData("gamebarftserver", true)]
    [InlineData("XboxGameBarWidgets.exe", true)]
    [InlineData("AllyDeck.GameBarWidget", true)]
    [InlineData("GameBarPresenceWriter", false)]
    [InlineData("XboxPcAppFT", false)]
    public void OnlyGameBarSurfaceProcessesCanCorroborateBackgroundVisibility(string processName, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.IsGameBarSurfaceProcess(processName));
    }

    [Theory]
    [InlineData(64L, 64L, true, WindowCloak.None, true)]
    [InlineData(1L, 1L, true, WindowCloak.None, false)]
    [InlineData(63L, 64L, true, WindowCloak.None, false)]
    [InlineData(64L, 63L, true, WindowCloak.None, false)]
    [InlineData(64L, 64L, false, WindowCloak.None, false)]
    [InlineData(64L, 64L, true, WindowCloak.Unknown, false)]
    [InlineData(64L, 64L, true, WindowCloak.App, false)]
    public void RequiresAnOnScreenUncloakedGameBarSurfaceOfAtLeast64PixelsPerSide(
        long width, long height, bool intersectsMonitor, WindowCloak cloak, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.IsVisibleGameBarSurface(
            width, height, intersectsMonitor, cloak,
            isTransparent: false, hasZeroLayeredAlpha: false, isIconic: false, isNoActivate: false, isToolWindow: false));
    }

    [Theory]
    [InlineData(true, false, false, false, false, false)]
    [InlineData(false, true, false, false, false, false)]
    [InlineData(false, false, true, false, false, false)]
    [InlineData(false, false, false, true, true, false)]
    [InlineData(false, false, false, true, false, true)]
    [InlineData(false, false, false, false, true, true)]
    public void FiltersGameBarSurfacesByWindowStylesAndMinimizedState(
        bool isTransparent, bool hasZeroLayeredAlpha, bool isIconic, bool isNoActivate, bool isToolWindow, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.IsVisibleGameBarSurface(
            64, 64, true, WindowCloak.None, isTransparent, hasZeroLayeredAlpha, isIconic, isNoActivate, isToolWindow));
    }

    [Theory]
    [InlineData(ForegroundOwner.GameBar, false, false, false)]
    [InlineData(ForegroundOwner.GameBar, true, false, false)]
    [InlineData(ForegroundOwner.XboxShell, true, false, true)]
    [InlineData(ForegroundOwner.XboxShell, true, true, false)]
    [InlineData(ForegroundOwner.Game, true, false, true)]
    [InlineData(ForegroundOwner.Other, true, false, true)]
    [InlineData(ForegroundOwner.Self, true, false, true)]
    [InlineData(ForegroundOwner.Game, false, false, true)]
    public void ForegroundAndZOrderChangesRequireGameBarToBeAbsent(
        ForegroundOwner owner, bool widgetVisible, bool surfacePresent, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.CanChangeForegroundOrZOrder(owner,
            new GameBarForegroundClaims(WidgetVisible: widgetVisible, SurfacePresent: surfacePresent,
                ColdStart: false, ConnectPending: false, Connecting: false, Stale: false)));
    }

    [Theory]
    [InlineData(ForegroundOwner.Other, false, false, false)]
    [InlineData(ForegroundOwner.Other, true, false, true)]
    [InlineData(ForegroundOwner.Other, true, true, false)]
    [InlineData(ForegroundOwner.GameBar, false, false, true)]
    public void NativeSurfaceBlocksForegroundChangesWithGameBarOwnerOrFreshWidgetClaim(
        ForegroundOwner owner, bool widgetVisible, bool stale, bool expectedBlocked)
    {
        var claims = new GameBarForegroundClaims(false, false, false, widgetVisible, SurfacePresent: true, Stale: stale);
        Assert.Equal(!expectedBlocked, FrontendFocusArbitrator.CanChangeForegroundOrZOrder(owner, claims));
    }

    [Theory]
    [InlineData(ForegroundOwner.Other, false, false, true, false, "qam")]
    [InlineData(ForegroundOwner.GameBar, false, false, true, false, null)]
    [InlineData(ForegroundOwner.GameBar, false, false, false, false, null)]
    [InlineData(ForegroundOwner.Other, true, false, false, false, null)]
    [InlineData(ForegroundOwner.Other, false, true, true, false, null)]
    [InlineData(ForegroundOwner.Other, false, true, true, true, "qam")]
    [InlineData(ForegroundOwner.Other, false, true, false, false, "qam")]
    public void QamNavigationAndReassertionFollowGameBarOpenSignals(
        ForegroundOwner owner, bool inputHubOverlayOpen, bool widgetVisible, bool surfacePresent, bool stale, string? expectedTarget)
    {
        var claims = new GameBarForegroundClaims(false, false, false, widgetVisible, surfacePresent, stale);
        bool gameBarOpen = FrontendFocusArbitrator.IsGameBarOpen(owner, inputHubOverlayOpen, claims);

        Assert.Equal(expectedTarget, FrontendFocusArbitrator.ResolveActiveUiTarget(
            qamInteractiveVisible: true, qamActiveOrForeground: true, mainVisible: false,
            mainActiveOrForeground: false, desktopHasNoForeground: false, gameBarOpen: gameBarOpen));
        Assert.Equal(expectedTarget == "qam", FrontendFocusArbitrator.ShouldReassertQamForeground(
            qamInteractiveVisible: true, msSinceShown: 100, foregroundHwnd: (nint)1,
            qamIsForeground: false, gameBarOpen: gameBarOpen));
    }

    [Theory]
    [InlineData(0L, true)]
    [InlineData(4999L, true)]
    [InlineData(5000L, false)]
    [InlineData(5001L, false)]
    public void StartupAndConnectionClaimsStopBlockingAtFiveSeconds(long elapsedMs, bool expectedBlocked)
    {
        bool active = FrontendFocusArbitrator.IsGameBarConnectionClaimActive(elapsedMs);
        Assert.Equal(expectedBlocked, FrontendFocusArbitrator.IsGameBarProtected(ForegroundOwner.XboxShell,
            default(GameBarForegroundClaims) with { ColdStart = active }));
        Assert.Equal(expectedBlocked, FrontendFocusArbitrator.IsGameBarProtected(ForegroundOwner.XboxShell,
            default(GameBarForegroundClaims) with { ConnectPending = active }));
        Assert.Equal(expectedBlocked, FrontendFocusArbitrator.IsGameBarProtected(ForegroundOwner.XboxShell,
            default(GameBarForegroundClaims) with { Connecting = active }));
    }

    [Theory]
    [InlineData(true, false, 999L, false)]
    [InlineData(true, false, 1000L, true)]
    [InlineData(true, false, 1001L, true)]
    [InlineData(true, true, 1001L, false)]
    [InlineData(false, false, 1001L, false)]
    public void WidgetVisibilityBecomesStaleAfterOneSecondWithoutSurface(
        bool widgetVisible, bool surfacePresent, long missingSurfaceMs, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.ShouldMarkGameBarWidgetVisibilityStale(
            widgetVisible, surfacePresent, missingSurfaceMs));
    }

    [Theory]
    [InlineData(ForegroundOwner.GameBar, false, false, true, false)]
    [InlineData(ForegroundOwner.XboxShell, true, true, true, false)]
    [InlineData(ForegroundOwner.XboxShell, true, false, true, true)]
    [InlineData(ForegroundOwner.Other, false, false, false, false)]
    [InlineData(ForegroundOwner.Other, false, true, true, true)]
    [InlineData(ForegroundOwner.Game, false, false, true, true)]
    public void ExplicitHandoffWaitsForGameBarForegroundOrActiveWidgetClaim(
        ForegroundOwner owner, bool widgetVisible, bool surfacePresent, bool hasForeground, bool expected)
    {
        var claims = new GameBarForegroundClaims(false, false, false, widgetVisible, surfacePresent, false);
        Assert.Equal(expected, FrontendFocusArbitrator.HasGameBarReleasedForeground(owner, claims, hasForeground));
    }

    [Theory]
    [InlineData(ForegroundOwner.GameBar, false, false, false, true)]
    [InlineData(ForegroundOwner.XboxShell, true, true, true, true)]
    [InlineData(ForegroundOwner.XboxShell, true, false, true, false)]
    [InlineData(ForegroundOwner.XboxShell, true, true, false, false)]
    [InlineData(ForegroundOwner.XboxShell, false, true, true, false)]
    [InlineData(ForegroundOwner.Game, true, true, true, false)]
    public void ExplicitHandoffSendsTheToggleOnlyWhenGameBarIsActive(
        ForegroundOwner owner, bool widgetVisible, bool surfacePresent, bool widgetActive, bool expected)
    {
        var claims = new GameBarForegroundClaims(false, false, false, widgetVisible, surfacePresent, false);
        Assert.Equal(expected, FrontendFocusArbitrator.ShouldRequestGameBarDismissal(owner, claims, widgetActive));
    }

    [Fact]
    public void GameBarInhibitsQamReassertionEvenInsideTheFocusGracePeriod()
    {
        Assert.False(FrontendFocusArbitrator.ShouldReassertQamForeground(true, 100, (nint)1, false, gameBarOpen: true));
        Assert.True(FrontendFocusArbitrator.ShouldReassertQamForeground(true, 100, (nint)1, false));
        Assert.False(FrontendFocusArbitrator.ShouldReassertQamForeground(false, 100, (nint)1, false));
    }
}
