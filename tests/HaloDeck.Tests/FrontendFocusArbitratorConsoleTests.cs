using HaloDeck.Core.Services;
using Xunit;

namespace HaloDeck.Tests;

public sealed class FrontendFocusArbitratorConsoleTests
{
    [Theory]
    [InlineData(true, false, false, true, false, false, "console")]
    [InlineData(true, false, false, false, false, false, null)]
    [InlineData(false, false, false, true, false, false, null)]
    [InlineData(true, true, false, false, false, false, "console")]
    [InlineData(true, false, true, false, false, false, "console")]
    [InlineData(true, false, false, true, true, false, null)]
    [InlineData(true, false, false, true, false, true, "qam")]
    public void ResolvesConsoleOnlyWhileInteractiveAndEligible(
        bool mainVisible, bool mainFocused, bool noForeground, bool shellFallback,
        bool tabTipVisible, bool qamFocused, string? expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.ResolveActiveUiTarget(
            qamInteractiveVisible: qamFocused,
            qamActiveOrForeground: qamFocused,
            mainVisible: mainVisible,
            mainActiveOrForeground: mainFocused,
            desktopHasNoForeground: noForeground,
            tabTipVisible: tabTipVisible,
            consoleAboveXboxShellAfterSummon: shellFallback));
    }

    [Theory]
    [InlineData(true, true, false, true)]  // The user just opened the console over Xbox.
    [InlineData(true, false, true, true)] // The same Xbox window still owns native foreground.
    [InlineData(true, false, false, false)] // Xbox returned after the handoff ended.
    [InlineData(false, true, false, false)] // A game or another app owns foreground.
    [InlineData(false, false, true, false)]
    public void ShellFallbackStartsOnSummonAndContinuesOnlyOverTheSameXboxWindow(
        bool xboxForeground, bool withinSummonWindow, bool sameShell, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.CanKeepConsoleNavigationOverXboxShell(
            xboxForeground, withinSummonWindow, sameShell));
    }

    [Theory]
    [InlineData(true, true, false, false, ForegroundOwner.XboxShell, false, false, true)]
    [InlineData(true, true, false, false, ForegroundOwner.XboxShell, true, false, true)]
    [InlineData(true, true, false, false, ForegroundOwner.XboxShell, true, true, false)]
    [InlineData(true, true, false, false, ForegroundOwner.GameBar, false, false, false)]
    [InlineData(true, true, false, false, ForegroundOwner.Game, false, false, false)]
    [InlineData(true, true, false, false, ForegroundOwner.Other, false, false, false)]
    [InlineData(true, true, false, false, ForegroundOwner.Self, false, false, false)]
    [InlineData(false, true, false, false, ForegroundOwner.XboxShell, false, false, false)]
    [InlineData(true, false, false, false, ForegroundOwner.XboxShell, false, false, false)]
    [InlineData(true, true, true, false, ForegroundOwner.XboxShell, false, false, false)]
    [InlineData(true, true, false, true, ForegroundOwner.XboxShell, false, false, false)]
    public void RetryRequiresAnInteractiveConsoleRecentSummonAndXboxForeground(
        bool withinSummonWindow, bool consoleInteractive, bool mainFocused, bool tabTipVisible,
        ForegroundOwner owner, bool widgetVisible, bool surfacePresent, bool expected)
    {
        var claims = new GameBarForegroundClaims(false, false, false, widgetVisible, surfacePresent, false);
        Assert.Equal(expected, FrontendFocusArbitrator.ShouldRetryConsoleForeground(
            withinSummonWindow, consoleInteractive, mainFocused, tabTipVisible, owner, claims));
    }
}
