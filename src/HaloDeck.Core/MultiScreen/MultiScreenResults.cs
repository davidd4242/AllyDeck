namespace HaloDeck.Core.MultiScreen;

// RPC 返回 / 事件载荷（序列化为 camelCase，契约见 docs/plans/multiscreen-rpc.md）。

public sealed record MsDisplaysResult
{
    public bool Ok { get; init; } = true;
    public IReadOnlyList<DisplayInfo> Displays { get; init; } = Array.Empty<DisplayInfo>();
    public int DisplayCount { get; init; }
    public bool Mirrored { get; init; }
    public bool CanExtend { get; init; }

    public static MsDisplaysResult From(DisplaySnapshot s) => new()
    {
        Displays = s.Displays,
        DisplayCount = s.DisplayCount,
        Mirrored = s.Mirrored,
        CanExtend = s.CanExtend
    };
}

/// <summary>msDisplaysChanged 事件（与 msGetDisplays 相同，但没有 ok）。</summary>
public sealed record MsDisplaysChangedEvent
{
    public IReadOnlyList<DisplayInfo> Displays { get; init; } = Array.Empty<DisplayInfo>();
    public int DisplayCount { get; init; }
    public bool Mirrored { get; init; }
    public bool CanExtend { get; init; }

    public static MsDisplaysChangedEvent From(DisplaySnapshot s) => new()
    {
        Displays = s.Displays,
        DisplayCount = s.DisplayCount,
        Mirrored = s.Mirrored,
        CanExtend = s.CanExtend
    };
}

public sealed record MsWindowsResult
{
    public bool Ok { get; init; } = true;
    public string? ErrorCode { get; init; }
    public string? Message { get; init; }
    public string? SnapshotId { get; init; }
    public int? NextOffset { get; init; }
    public bool SelfElevated { get; init; }
    public IReadOnlyList<WindowInfo> Windows { get; init; } = Array.Empty<WindowInfo>();
}

/// <summary>msGetForeground 结果，也是 msForegroundChanged 事件载荷。</summary>
public sealed record MsForegroundResult
{
    public bool Ok { get; init; } = true;
    /// <summary>window | desktop</summary>
    public string Kind { get; init; } = "desktop";
    public string? Source { get; init; }
    public string? Hwnd { get; init; }
    public string? Name { get; init; }
    public string? Icon { get; init; }
    public string? DisplayId { get; init; }
    public WindowInfo? Window { get; init; }

    /// <summary>用于“变化时才广播”的比较键。</summary>
    public string ChangeKey() => $"{Kind}|{Hwnd}|{DisplayId}";

    public static MsForegroundResult ForWindow(WindowInfo w, string source) => new()
    {
        Kind = "window",
        Source = source,
        Hwnd = w.Hwnd,
        Name = w.Name,
        Icon = w.Icon,
        DisplayId = w.DisplayId,
        Window = w
    };

    public static MsForegroundResult Desktop(string? displayId) => new() { Kind = "desktop", DisplayId = displayId };
}

public sealed record MsMoveResult
{
    public bool Ok { get; init; }
    public string? ErrorCode { get; init; }
    public string? Message { get; init; }
    public string Hwnd { get; init; } = "";
    public string? DisplayId { get; init; }
    public string? Mode { get; init; }
    public RectI? Bounds { get; init; }
    public RuleView? Rule { get; init; }
}

public sealed record MsSimpleResult
{
    public bool Ok { get; init; }
    public string? ErrorCode { get; init; }
    public string? Message { get; init; }
    public int? Win32Error { get; init; }

    public static MsSimpleResult Success() => new() { Ok = true };
    public static MsSimpleResult Fail(string code, string message, int? win32Error = null)
        => new() { Ok = false, ErrorCode = code, Message = message, Win32Error = win32Error };
}

public sealed record MsRulesResult
{
    public bool Ok { get; init; } = true;
    public IReadOnlyList<RuleView> Rules { get; init; } = Array.Empty<RuleView>();
}

public sealed record MsRuleResult
{
    public bool Ok { get; init; }
    public string? ErrorCode { get; init; }
    public string? Message { get; init; }
    public RuleView? Rule { get; init; }
}

public static class RuleTriggers
{
    public const string WindowShown = "windowShown";
    public const string DisplayReconnected = "displayReconnected";
    public const string RuleSaved = "ruleSaved";
}

/// <summary>msRuleApplied 事件。</summary>
public sealed record MsRuleAppliedEvent
{
    public bool Ok { get; init; }
    public string? ErrorCode { get; init; }
    public string? Message { get; init; }
    public string RuleId { get; init; } = "";
    public string ProcessName { get; init; } = "";
    public string Hwnd { get; init; } = "";
    public string Title { get; init; } = "";
    public string DisplayId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Mode { get; init; } = "keep";
    public string Trigger { get; init; } = RuleTriggers.WindowShown;
}

/// <summary>快照里的轻量字段。</summary>
public sealed record MultiScreenSummary(int DisplayCount, bool Mirrored);
