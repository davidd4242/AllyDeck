namespace HaloDeck.App.Bridge.GameBar;

internal enum GameBarNavigationReason
{
    Granted,
    WidgetInactive,
    NoController,
    TargetChanged,
    WidgetFallback,
    NoChannel,
    ScopeChanged,
    NotGranted,
    ChannelClosed
}

/// <summary>One widget's navigation request on one AppService channel.</summary>
internal sealed class GameBarNavigationSession
{
    public long WidgetSequence { get; private set; }
    public long RouteId { get; private set; }
    public bool Requested { get; private set; }
    public bool FellBack { get; private set; }
    public GameBarNavigationReason? LastDecision { get; private set; }
    public long GrantVersion { get; private set; }

    public bool Update(long widgetSequence, long routeId, bool requested)
    {
        if (widgetSequence <= WidgetSequence) return false;
        WidgetSequence = widgetSequence;
        RouteId = routeId;
        Requested = requested;
        FellBack = false;
        ApplyDecision(null);
        return true;
    }

    public bool Decline(long widgetSequence)
    {
        if (widgetSequence != WidgetSequence || FellBack) return false;
        FellBack = true;
        return true;
    }

    public GameBarNavigationReason Decide(bool controllerAvailable, bool widgetIsTarget)
    {
        if (FellBack) return GameBarNavigationReason.WidgetFallback;
        if (!Requested) return GameBarNavigationReason.WidgetInactive;
        if (!controllerAvailable) return GameBarNavigationReason.NoController;
        return widgetIsTarget ? GameBarNavigationReason.Granted : GameBarNavigationReason.TargetChanged;
    }

    public void ApplyDecision(GameBarNavigationReason? decision)
    {
        LastDecision = decision;
        GrantVersion++;
    }

    public GameBarNavigationReason CheckDelivery(long sampledRouteId, bool widgetIsTarget, long? grantVersion = null)
    {
        if (sampledRouteId != RouteId || (grantVersion.HasValue && grantVersion.Value != GrantVersion))
            return GameBarNavigationReason.ScopeChanged;
        if (!widgetIsTarget) return GameBarNavigationReason.TargetChanged;
        return LastDecision == GameBarNavigationReason.Granted
            ? GameBarNavigationReason.Granted : GameBarNavigationReason.NotGranted;
    }
}
