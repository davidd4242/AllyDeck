namespace HaloDeck.Core.MultiScreen;

public static class RuleMatcher
{
    /// <summary>
    /// 找第一条匹配的启用规则：进程名不区分大小写（有无 .exe 都行），标题关键字为不区分大小写的子串。
    /// 带标题关键字的规则比不带的更具体，优先。
    /// </summary>
    public static MultiScreenRule? Match(IEnumerable<MultiScreenRule> rules, string? processName, string? title)
    {
        string proc = WindowFilter.NormalizeProcessName(processName);
        if (proc.Length == 0) return null;
        string t = title ?? "";
        return rules
            .Where(r => r.Enabled)
            .Where(r => string.Equals(WindowFilter.NormalizeProcessName(r.ProcessName), proc, StringComparison.OrdinalIgnoreCase))
            .Where(r => string.IsNullOrWhiteSpace(r.TitleContains) || t.Contains(r.TitleContains.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => string.IsNullOrWhiteSpace(r.TitleContains) ? 0 : 1)
            .ThenBy(r => r.CreatedAt)
            .FirstOrDefault();
    }

    public static string StatusOf(MultiScreenRule rule, DisplaySnapshot displays)
    {
        if (!rule.Enabled) return RuleStatuses.Disabled;
        return DisplayResolver.ResolveRuleTarget(displays, rule.DisplayId, rule.DisplayEdidKey) is null
            ? RuleStatuses.WaitingDisplay
            : RuleStatuses.Active;
    }

    public static RuleView ToView(MultiScreenRule r, DisplaySnapshot displays) => new()
    {
        Id = r.Id,
        ProcessName = r.ProcessName,
        TitleContains = r.TitleContains,
        DisplayId = r.DisplayId,
        DisplayName = r.DisplayName,
        DisplayEdidKey = r.DisplayEdidKey,
        Mode = r.Mode,
        Enabled = r.Enabled,
        Status = StatusOf(r, displays),
        CreatedAt = r.CreatedAt,
        UpdatedAt = r.UpdatedAt
    };
}

/// <summary>规则套用的决定。</summary>
public sealed record RuleDecision(MultiScreenRule Rule, DisplayInfo Target, PlacementMode Mode);

/// <summary>窗口在评估时的状态（由 App 层采集）。</summary>
public sealed record RuleWindowState
{
    public long Handle { get; init; }
    public string ProcessName { get; init; } = "";
    public string Title { get; init; } = "";
    public string? DisplayId { get; init; }
    public bool IsMaximized { get; init; }
    public bool IsBorderlessByUs { get; init; }
    public bool HasSavedStyles { get; init; }
}

/// <summary>
/// RuleRunner 的纯状态机（无 Win32、无计时器）：
/// - 每个窗口每次出现只套用一次（OnWindowShown → 排队；隐藏 / 销毁后重置）；
/// - 目标屏幕没连接时规则暂停；
/// - 屏幕重新接上时找出“新接上的屏”，由调用方对已打开的匹配窗口补套一次。
/// 线程安全。
/// </summary>
public sealed class RuleRunnerCore
{
    private readonly object _gate = new();
    private readonly Dictionary<long, (long Generation, bool Handled)> _appearances = new();
    private long _nextAppearance;
    private HashSet<string>? _connectedIds;

    /// <summary>窗口出现。返回 true 表示需要排队（延迟后调用 <see cref="EvaluateShown"/>）。</summary>
    public bool OnWindowShown(long hwnd) => OnWindowShown(hwnd, out _);

    public bool OnWindowShown(long hwnd, out long generation)
    {
        lock (_gate)
        {
            generation = 0;
            if (hwnd == 0 || _appearances.ContainsKey(hwnd)) return false;
            generation = ++_nextAppearance;
            _appearances.Add(hwnd, (generation, false));
            return true;
        }
    }

    /// <summary>窗口隐藏或销毁：下次再出现算新的一次出现。</summary>
    public void OnWindowGone(long hwnd)
    {
        lock (_gate) _appearances.Remove(hwnd);
    }

    public bool IsHandled(long hwnd)
    {
        lock (_gate) return _appearances.TryGetValue(hwnd, out var entry) && entry.Handled;
    }

    public bool IsCurrentAppearance(long hwnd, long generation)
    {
        lock (_gate) return _appearances.TryGetValue(hwnd, out var entry) && entry.Generation == generation;
    }

    /// <summary>
    /// 延迟到期后评估新窗口。无论是否命中，都把窗口标为“本次出现已处理”。
    /// state 为 null（窗口已消失或不合格）时只结束排队。
    /// </summary>
    public RuleDecision? EvaluateShown(long hwnd, RuleWindowState? state, IReadOnlyList<MultiScreenRule> rules, DisplaySnapshot displays, long? generation = null)
    {
        lock (_gate)
        {
            if (!_appearances.TryGetValue(hwnd, out var entry) || entry.Handled
                || (generation.HasValue && generation.Value != entry.Generation)) return null;
            _appearances[hwnd] = (entry.Generation, true);
        }
        if (state is null) return null;
        return Decide(state, rules, displays, onlyTargets: null);
    }

    /// <summary>
    /// 屏幕列表变化。返回“新接上的屏”（上一次没有、这次有的稳定 ID）。第一次调用只记录基线，返回空。
    /// </summary>
    public IReadOnlyList<DisplayInfo> OnDisplaysChanged(DisplaySnapshot displays)
    {
        var now = new HashSet<string>(displays.Displays.SelectMany(d => d.AllTargetIds), StringComparer.OrdinalIgnoreCase);
        lock (_gate)
        {
            var before = _connectedIds;
            _connectedIds = now;
            if (before is null) return Array.Empty<DisplayInfo>();
            return displays.Displays.Where(d => d.AllTargetIds.Any(id => !before.Contains(id))).ToList();
        }
    }

    /// <summary>屏幕重连补套：只对目标是 reconnected 中某块屏的规则做决定。</summary>
    public RuleDecision? EvaluateForReconnect(RuleWindowState state, IReadOnlyList<MultiScreenRule> rules, DisplaySnapshot displays, IReadOnlyList<DisplayInfo> reconnected)
    {
        if (reconnected.Count == 0) return null;
        var ids = new HashSet<string>(reconnected.Select(d => d.Id), StringComparer.OrdinalIgnoreCase);
        return Decide(state, rules, displays, ids);
    }

    /// <summary>规则刚保存时对已打开窗口套用一次。</summary>
    public RuleDecision? EvaluateForRule(RuleWindowState state, MultiScreenRule rule, DisplaySnapshot displays)
        => Decide(state, new[] { rule }, displays, onlyTargets: null);

    private static RuleDecision? Decide(RuleWindowState state, IReadOnlyList<MultiScreenRule> rules, DisplaySnapshot displays, HashSet<string>? onlyTargets)
    {
        var rule = RuleMatcher.Match(rules, state.ProcessName, state.Title);
        if (rule is null) return null;
        var target = DisplayResolver.ResolveRuleTarget(displays, rule.DisplayId, rule.DisplayEdidKey);
        if (target is null) return null; // 目标屏未连接：规则暂停
        if (onlyTargets is not null && !onlyTargets.Contains(target.Id)) return null;
        PlacementModes.TryParse(rule.Mode, out var mode);

        // 已经在目标屏且状态符合：不动（不和程序 / 用户抢位置）
        bool onTarget = string.Equals(state.DisplayId, target.Id, StringComparison.OrdinalIgnoreCase);
        if (onTarget)
        {
            if (mode == PlacementMode.Keep && !state.IsBorderlessByUs && !state.HasSavedStyles) return null;
            if (mode == PlacementMode.Maximize && state.IsMaximized && !state.HasSavedStyles) return null;
            if (mode == PlacementMode.Borderless && state.IsBorderlessByUs) return null;
        }
        return new RuleDecision(rule, target, mode);
    }
}
