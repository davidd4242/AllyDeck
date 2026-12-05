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
    [InlineData(ForegroundOwner.GameBar, false, false)]
    [InlineData(ForegroundOwner.GameBar, true, false)]
    [InlineData(ForegroundOwner.XboxShell, true, false)]
    [InlineData(ForegroundOwner.Game, true, false)]
    [InlineData(ForegroundOwner.Other, true, false)]
    [InlineData(ForegroundOwner.Self, true, false)]
    [InlineData(ForegroundOwner.Game, false, true)]
    [InlineData(ForegroundOwner.XboxShell, false, true)]
    public void EitherGameBarSignalBlocksForegroundAndZOrderChanges(
        ForegroundOwner owner, bool widgetVisible, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.CanChangeForegroundOrZOrder(owner, widgetVisible));
    }

    [Theory]
    [InlineData(ForegroundOwner.GameBar, false, true, false)]
    [InlineData(ForegroundOwner.XboxShell, true, true, false)]
    [InlineData(ForegroundOwner.Other, false, false, false)]
    [InlineData(ForegroundOwner.Game, false, true, true)]
    [InlineData(ForegroundOwner.XboxShell, false, true, true)]
    public void ExplicitHandoffWaitsForWidgetAndNativeForegroundToRelease(
        ForegroundOwner owner, bool widgetVisible, bool hasForeground, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.HasGameBarReleasedForeground(owner, widgetVisible, hasForeground));
    }

    [Theory]
    [InlineData(ForegroundOwner.GameBar, false, false, true)]
    [InlineData(ForegroundOwner.XboxShell, true, true, true)]
    [InlineData(ForegroundOwner.XboxShell, true, false, false)]
    [InlineData(ForegroundOwner.XboxShell, false, true, false)]
    [InlineData(ForegroundOwner.Game, true, true, false)]
    public void ExplicitHandoffSendsTheToggleOnlyWhenGameBarIsActive(
        ForegroundOwner owner, bool widgetVisible, bool widgetActive, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.ShouldRequestGameBarDismissal(owner, widgetVisible, widgetActive));
    }

    [Fact]
    public void GameBarInhibitsQamReassertionEvenInsideTheFocusGracePeriod()
    {
        Assert.False(FrontendFocusArbitrator.ShouldReassertQamForeground(true, 100, (nint)1, false, gameBarOpen: true));
        Assert.True(FrontendFocusArbitrator.ShouldReassertQamForeground(true, 100, (nint)1, false));
        Assert.False(FrontendFocusArbitrator.ShouldReassertQamForeground(false, 100, (nint)1, false));
    }
}
