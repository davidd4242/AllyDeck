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
    [InlineData(64L, 64L, true, WindowCloak.None, false, false, false, true)]
    [InlineData(1L, 1L, true, WindowCloak.None, false, false, false, false)]
    [InlineData(63L, 64L, true, WindowCloak.None, false, false, false, false)]
    [InlineData(64L, 63L, true, WindowCloak.None, false, false, false, false)]
    [InlineData(64L, 64L, false, WindowCloak.None, false, false, false, false)]
    [InlineData(64L, 64L, true, WindowCloak.Unknown, false, false, false, false)]
    [InlineData(64L, 64L, true, WindowCloak.App, false, false, false, false)]
    [InlineData(64L, 64L, true, WindowCloak.None, true, true, true, false)]
    [InlineData(64L, 64L, true, WindowCloak.None, true, true, false, true)]
    [InlineData(64L, 64L, true, WindowCloak.None, true, false, true, true)]
    [InlineData(64L, 64L, true, WindowCloak.None, false, true, true, true)]
    public void RequiresAnOnScreenUncloakedGameBarSurfaceOfAtLeast64PixelsPerSide(
        long width, long height, bool intersectsMonitor, WindowCloak cloak,
        bool isTransparent, bool isLayered, bool isIconic, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.IsVisibleGameBarSurface(
            width, height, intersectsMonitor, cloak, isTransparent, isLayered, isIconic));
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
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void VisibleNativeSurfaceBlocksRegardlessOfTheWidgetClaim(bool widgetVisible, bool stale, bool expectedClaim)
    {
        var claims = new GameBarForegroundClaims(false, false, false, widgetVisible, SurfacePresent: true, Stale: stale);
        Assert.Equal(expectedClaim, FrontendFocusArbitrator.HasGameBarForegroundClaim(ForegroundOwner.XboxShell, claims));
        Assert.False(FrontendFocusArbitrator.CanChangeForegroundOrZOrder(ForegroundOwner.XboxShell, claims));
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
    [InlineData(ForegroundOwner.Game, false, false, true, true)]
    public void ExplicitHandoffWaitsForNativeSurfaceAndForegroundToRelease(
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
