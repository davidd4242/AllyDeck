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
        Assert.Equal(expected, FrontendFocusArbitrator.CanRaiseConsoleOverXboxShell(
            xboxForeground, withinSummonWindow, sameShell));
    }

    [Theory]
    [InlineData(true, false, false, true, false, true, true)]  // Xbox or Game Bar takes focus during the handoff.
    [InlineData(true, false, false, false, true, false, true)] // The original app still has focus.
    [InlineData(true, false, false, false, true, true, false)] // The original app got focus back.
    [InlineData(true, false, false, false, false, false, false)] // A different app got focus.
    [InlineData(false, false, false, true, false, false, false)]
    [InlineData(true, true, false, true, false, false, false)]
    [InlineData(true, false, true, true, false, false, false)]
    public void ForegroundRetryStopsWhenAnotherAppTakesOverOrTheAttemptEnds(
        bool withinSummonWindow, bool mainFocused, bool tabTipVisible, bool shellOrGameBar,
        bool originalForegroundUnchanged, bool consolePreviouslyTookFocus, bool expected)
    {
        Assert.Equal(expected, FrontendFocusArbitrator.ShouldRetryConsoleForeground(
            withinSummonWindow, mainFocused, tabTipVisible, shellOrGameBar,
            originalForegroundUnchanged, consolePreviouslyTookFocus));
    }
}
