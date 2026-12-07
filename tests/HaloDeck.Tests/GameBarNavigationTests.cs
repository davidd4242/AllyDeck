using AllyDeck.GameBarWidget;
using HaloDeck.App.Bridge.GameBar;
using HaloDeck.Core.Services;
using Xunit;

namespace HaloDeck.Tests;

public sealed class GameBarNavigationTests
{
    [Fact]
    public void A_controller_and_the_current_widget_route_are_required_to_grant_navigation()
    {
        var session = new GameBarNavigationSession();
        Assert.True(session.Update(1, 10, requested: true));
        Assert.Equal(GameBarNavigationReason.NoController, session.Decide(false, true));
        Assert.Equal(GameBarNavigationReason.TargetChanged, session.Decide(true, false));
        Assert.Equal(GameBarNavigationReason.Granted, session.Decide(true, true));

        Assert.Equal(GameBarNavigationReason.NotGranted, session.CheckDelivery(10, true));
        session.ApplyDecision(GameBarNavigationReason.Granted);
        Assert.Equal(GameBarNavigationReason.Granted, session.CheckDelivery(10, true));
        Assert.Equal(GameBarNavigationReason.TargetChanged, session.CheckDelivery(10, false));
        Assert.Equal(GameBarNavigationReason.ScopeChanged, session.CheckDelivery(20, true));
    }

    [Fact]
    public void Stale_visibility_and_fallback_cannot_change_the_current_scope()
    {
        var session = new GameBarNavigationSession();
        Assert.True(session.Update(2, 10, requested: true));
        Assert.False(session.Update(1, 11, requested: false));
        Assert.False(session.Decline(1));
        Assert.Equal(GameBarNavigationReason.Granted, session.Decide(true, true));

        Assert.True(session.Decline(2));
        Assert.False(session.Update(2, 11, requested: true));
        Assert.Equal(GameBarNavigationReason.WidgetFallback, session.Decide(true, true));

        Assert.True(session.Update(3, 12, requested: true));
        Assert.Equal(GameBarNavigationReason.Granted, session.Decide(true, true));
    }

    [Fact]
    public void A_queued_action_cannot_survive_revocation_and_regrant()
    {
        var session = new GameBarNavigationSession();
        Assert.True(session.Update(1, 10, requested: true));
        session.ApplyDecision(GameBarNavigationReason.Granted);
        long originalGrant = session.GrantVersion;
        session.ApplyDecision(GameBarNavigationReason.NoController);
        session.ApplyDecision(GameBarNavigationReason.Granted);

        Assert.Equal(GameBarNavigationReason.ScopeChanged, session.CheckDelivery(10, true, originalGrant));
        Assert.Equal(GameBarNavigationReason.Granted, session.CheckDelivery(10, true, session.GrantVersion));
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, "gamebar")]
    public void An_open_Game_Bar_blocks_desktop_routes_even_if_the_widget_is_inactive(bool widgetActive, string? expected)
    {
        Assert.Null(FrontendFocusArbitrator.ResolveActiveUiTarget(
            qamInteractiveVisible: true, qamActiveOrForeground: false,
            mainVisible: false, mainActiveOrForeground: false, desktopHasNoForeground: false,
            qamFocusBlockedByElevation: true, gameBarOpen: true));
        Assert.Null(FrontendFocusArbitrator.ResolveActiveUiTarget(
            qamInteractiveVisible: false, qamActiveOrForeground: false,
            mainVisible: true, mainActiveOrForeground: false, desktopHasNoForeground: false,
            consoleAboveXboxShellAfterSummon: true, gameBarOpen: true));
        Assert.Equal(expected, FrontendFocusArbitrator.ResolveActiveGamepadTarget("qam", gameBarOpen: true, widgetActive: widgetActive));
        Assert.Equal(expected, FrontendFocusArbitrator.ResolveActiveGamepadTarget("console", gameBarOpen: true, widgetActive: widgetActive));
        Assert.False(FrontendFocusArbitrator.ShouldRetryConsoleForeground(true, true, false, false, ForegroundOwner.XboxShell,
            new GameBarForegroundClaims { WidgetVisible = true, SurfacePresent = true }));
        Assert.Equal("console", FrontendFocusArbitrator.ResolveActiveGamepadTarget("console", gameBarOpen: false, widgetActive: false));
    }

    [Fact]
    public void The_first_press_uses_local_navigation_before_any_grant()
    {
        var actions = new List<string>();
        var input = new GameBarNavigationInput(actions.Add, () => Assert.Fail("Unexpected timeout"));
        input.ObserveHost("A", 1, 1);
        input.ObserveLocal("DOWN", 10);

        Assert.Equal(new[] { "DOWN" }, actions);
        Assert.False(input.IsCentral);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Local_and_host_arrivals_are_paired_once_in_either_order(bool hostFirst)
    {
        var actions = new List<string>();
        var input = new GameBarNavigationInput(actions.Add, () => Assert.Fail("Unexpected timeout"));
        input.StartCentral();
        if (hostFirst) input.ObserveHost("A", 1, 0);
        else input.ObserveLocal("A", 0);

        Assert.Empty(actions);
        if (hostFirst) input.ObserveLocal("A", 10);
        else input.ObserveHost("A", 1, 10);

        input.ObserveHost("A", 1, 11);
        input.ObserveLocal("A", 40);
        Assert.Equal(new[] { "A" }, actions);
        input.ObserveHost("A", 2, 51);
        Assert.Equal(new[] { "A", "A" }, actions);
        Assert.True(input.IsCentral);
    }

    [Fact]
    public void Timeout_replays_in_order_and_ignores_a_late_host_action()
    {
        var actions = new List<string>();
        int timeouts = 0;
        var input = new GameBarNavigationInput(actions.Add, () => timeouts++);
        input.StartCentral();
        input.ObserveLocal("UP", 0);
        input.ObserveLocal("A", 20);
        input.ObserveHost("A", 1, 30);
        input.Advance(149);
        Assert.Empty(actions);

        // The reply arrives on the deadline before the dispatcher timer has ticked.
        input.ObserveHost("UP", 2, 150);
        input.ObserveHost("A", 3, 151);
        input.ObserveLocal("UP", 260);
        Assert.Equal(new[] { "UP", "A", "UP" }, actions);
        Assert.Equal(1, timeouts);
        Assert.False(input.IsCentral);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Revocation_can_replay_while_focused_or_discard_when_hidden(bool stillFocused)
    {
        var actions = new List<string>();
        var input = new GameBarNavigationInput(actions.Add, () => Assert.Fail("Unexpected timeout"));
        input.StartCentral();
        input.ObserveLocal("RB", 10);
        input.UseLocal(replayPending: stillFocused);
        input.ObserveHost("RB", 1, 30);
        input.Advance(500);

        Assert.Equal(stillFocused ? new[] { "RB" } : Array.Empty<string>(), actions);
        Assert.False(input.IsCentral);
    }

    [Fact]
    public void An_old_unpaired_host_action_cannot_confirm_a_new_press()
    {
        var actions = new List<string>();
        int timeouts = 0;
        var input = new GameBarNavigationInput(actions.Add, () => timeouts++);
        input.StartCentral();
        input.ObserveHost("DOWN", 1, 0);
        input.ObserveLocal("DOWN", 151);
        Assert.Empty(actions);
        input.Advance(301);
        Assert.Equal(new[] { "DOWN" }, actions);
        Assert.Equal(1, timeouts);
    }
}
