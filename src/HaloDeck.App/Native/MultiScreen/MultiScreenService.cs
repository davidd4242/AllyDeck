using System.IO;
using HaloDeck.Core.Config;
using HaloDeck.Core.MultiScreen;
using static HaloDeck.App.Native.MultiScreen.MultiScreenNative;

namespace HaloDeck.App.Native.MultiScreen;

/// <summary>
/// 多屏模块的调度层：把 DisplayService / WindowService / PlacementEngine / RuleStore / RuleRunner 组合起来，
/// 给 WebUiBridge 提供 RPC 实现和推送事件。所有公开方法都可能阻塞（Win32 调用），调用方应放到线程池。
/// </summary>
internal sealed class MultiScreenService : IDisposable
{
    private const int DisplayDebounceMs = 500;
    private const int RuleDelayMs = 300;
    private const int ReconnectSettleMs = 1000;

    private readonly Action<string> _log;
    private readonly IDisplaySource _displaySource;
    private readonly Win32WindowEnumerator _enumerator = new();
    private readonly Win32WindowOps _ops;
    private readonly PlacementEngine _placement;
    private readonly RuleStore _rules;
    private readonly RuleRunnerCore _runner = new();
    private readonly MultiScreenHost _host;
    private readonly System.Threading.Timer _debounce;
    private readonly object _snapGate = new();
    private readonly int _selfPid = Environment.ProcessId;
    private DisplaySnapshot? _snapshot;
    private string _snapshotSig = "";
    private long _lastEligibleForeground;
    private volatile bool _hasEnabledRules;
    private volatile bool _disposed;

    public event Action<MsDisplaysChangedEvent>? DisplaysChanged;
    public event Action<MsRuleAppliedEvent>? RuleApplied;

    public MultiScreenService(Action<string> log, string? rulesPath = null)
    {
        _log = log;
        _displaySource = new Win32DisplaySource();
        _ops = new Win32WindowOps(() => Interlocked.Read(ref _lastEligibleForeground));
        _placement = new PlacementEngine(_ops);
        _rules = new RuleStore(rulesPath ?? Path.Combine(HaloDeckPaths.ResolveAppDataRoot(), RuleStore.FileName));
        _rules.Changed += UpdateRuleFlag;
        _host = new MultiScreenHost(log);
        _host.DisplayChangeSignal += reason => RequestDisplayRefresh(reason);
        _host.WindowEvent += OnWindowEvent;
        _debounce = new System.Threading.Timer(_ => SafeRun("display refresh", () => RefreshDisplays(fromEvent: true)), null, Timeout.Infinite, Timeout.Infinite);
    }

    public string RulesPath => _rules.FilePath;

    public void Start()
    {
        UpdateRuleFlag();
        if (_rules.LastLoadRecoveredFromCorruption) _log("multiscreen: rules file was corrupt, backed up to .bad");
        SafeRun("initial display query", () => RefreshDisplays(fromEvent: false));
        _host.Start();
        long fg = GetForegroundWindow();
        if (fg != 0) TrackForeground(fg);
    }

    private void UpdateRuleFlag()
    {
        try { _hasEnabledRules = _rules.GetAll().Any(r => r.Enabled); }
        catch (Exception ex) { _log($"multiscreen: load rules failed {ex.Message}"); }
    }

    // ───────────── 显示器 ─────────────

    public MultiScreenSummary Summary
    {
        get
        {
            var s = _snapshot ?? SafeQuery();
            return new MultiScreenSummary(s.DisplayCount, s.Mirrored);
        }
    }

    private DisplaySnapshot SafeQuery()
    {
        try { return RefreshDisplays(fromEvent: false); }
        catch { return DisplaySnapshot.Empty; }
    }

    public MsDisplaysResult GetDisplays() => MsDisplaysResult.From(RefreshDisplays(fromEvent: false));

    private DisplaySnapshot CurrentDisplays() => _snapshot ?? RefreshDisplays(fromEvent: false);

    public void RequestDisplayRefresh(string reason)
    {
        if (_disposed) return;
        _debounce.Change(DisplayDebounceMs, Timeout.Infinite);
    }

    /// <summary>重新查询显示器；内容变化时广播 msDisplaysChanged，并对新接上的屏补套规则。</summary>
    private DisplaySnapshot RefreshDisplays(bool fromEvent)
    {
        var snap = DisplayResolver.Resolve(_displaySource.QueryTargets(), _displaySource.QueryMonitors());
        bool changed;
        lock (_snapGate)
        {
            string sig = snap.Signature();
            changed = _snapshot is not null && sig != _snapshotSig;
            _snapshot = snap;
            _snapshotSig = sig;
        }

        var reconnected = _runner.OnDisplaysChanged(snap);
        if (changed)
        {
            _log($"multiscreen: displays changed -> {snap.DisplayCount} (mirrored={snap.Mirrored})");
            try { DisplaysChanged?.Invoke(MsDisplaysChangedEvent.From(snap)); } catch { }
        }
        if (reconnected.Count > 0 && _hasEnabledRules)
        {
            _ = Task.Delay(ReconnectSettleMs).ContinueWith(_ => SafeRun("reconnect reapply", () => ReapplyForReconnect(reconnected)));
        }
        return snap;
    }

    public MsSimpleResult SetTopologyExtend()
    {
        int rc = Win32DisplaySource.SetTopologyExtend();
        RequestDisplayRefresh("topology");
        return rc == 0
            ? MsSimpleResult.Success()
            : MsSimpleResult.Fail(MsErrorCodes.TopologyFailed, $"SetDisplayConfig 失败（错误 {rc}）", rc);
    }

    // ───────────── 窗口 ─────────────

    private bool TryReadEligible(long hwnd, Dictionary<int, string?>? exeCache, out Win32WindowEnumerator.RawWindow raw)
    {
        raw = null!;
        var r = _enumerator.Read(hwnd, exeCache);
        if (r is null || !WindowFilter.IsEligible(r.Candidate, _selfPid)) return false;
        raw = r;
        return true;
    }

    private WindowInfo BuildInfo(Win32WindowEnumerator.RawWindow raw, DisplaySnapshot snap, bool includeIcon)
    {
        long h = raw.Candidate.Handle;
        bool min = _ops.IsMinimized(h);
        bool max = !min && _ops.IsMaximized(h);
        bool elevated = _ops.IsTargetElevated(h);
        return new WindowInfo
        {
            Handle = h,
            Hwnd = HwndText.Format(h),
            Title = raw.Candidate.Title,
            ProcessName = raw.Candidate.ProcessName,
            ProcessId = raw.Candidate.ProcessId,
            ExePath = raw.ExePath,
            Icon = includeIcon ? _enumerator.GetIconDataUri(h, raw.ExePath) : null,
            DisplayId = snap.FindByMonitor(_ops.GetMonitor(h))?.Id,
            State = min ? "minimized" : max ? "maximized" : "normal",
            Bounds = _ops.GetRect(h),
            IsElevated = elevated,
            CanMove = !(elevated && !_ops.IsSelfElevated),
            ExclusiveFullscreen = _ops.IsExclusiveFullscreen(h),
            IsBorderless = _placement.IsBorderless(h),
            IsUwp = raw.IsUwp
        };
    }

    public MsWindowsResult GetWindows(bool includeIcons)
    {
        var snap = CurrentDisplays();
        var cache = new Dictionary<int, string?>();
        var list = new List<WindowInfo>();
        foreach (var h in _enumerator.EnumerateTopLevel())
        {
            try
            {
                if (TryReadEligible(h, cache, out var raw)) list.Add(BuildInfo(raw, snap, includeIcons));
            }
            catch (Exception ex)
            {
                _log($"multiscreen: read window {h:X} failed {ex.Message}");
            }
        }
        return new MsWindowsResult { SelfElevated = _ops.IsSelfElevated, Windows = list };
    }

    public MsForegroundResult GetForeground()
    {
        var snap = CurrentDisplays();
        long fg = GetForegroundWindow();
        if (fg != 0 && TryReadEligible(fg, null, out var raw))
        {
            Interlocked.Exchange(ref _lastEligibleForeground, fg);
            return new MsForegroundResult { Window = BuildInfo(raw, snap, true), Source = "current" };
        }
        long last = Interlocked.Read(ref _lastEligibleForeground);
        if (last != 0 && TryReadEligible(last, null, out var lastRaw))
        {
            return new MsForegroundResult { Window = BuildInfo(lastRaw, snap, true), Source = "last" };
        }
        return new MsForegroundResult { Window = null, Source = null };
    }

    public MsMoveResult MoveWindow(long hwnd, string displayId, PlacementMode mode, bool remember, string? titleContains)
    {
        string hText = HwndText.Format(hwnd);
        var snap = RefreshDisplays(fromEvent: false);
        var raw = _enumerator.Read(hwnd);
        if (raw is null)
        {
            return new MsMoveResult { Ok = false, ErrorCode = MsErrorCodes.WindowGone, Message = "窗口已关闭", Hwnd = hText, DisplayId = displayId, Mode = PlacementModes.ToWire(mode) };
        }

        var target = snap.FindById(displayId);
        var result = _placement.Move(hwnd, target, mode);

        RuleView? ruleView = null;
        if (remember && result.ErrorCode != MsErrorCodes.WindowGone && !string.IsNullOrWhiteSpace(raw.Candidate.ProcessName))
        {
            var save = _rules.Save(new MultiScreenRule
            {
                ProcessName = raw.Candidate.ProcessName,
                TitleContains = titleContains,
                DisplayId = target?.Id ?? displayId,
                DisplayName = target?.Name ?? "",
                DisplayEdidKey = target?.EdidKey,
                Mode = PlacementModes.ToWire(mode),
                Enabled = true
            });
            if (save.Rule is not null) ruleView = RuleMatcher.ToView(save.Rule, snap);
        }

        _log($"multiscreen: move {hText} ({raw.Candidate.ProcessName}) -> {displayId} {mode}: {(result.Ok ? "ok" : result.ErrorCode)}");
        return new MsMoveResult
        {
            Ok = result.Ok,
            ErrorCode = result.ErrorCode,
            Message = result.Message,
            Hwnd = hText,
            DisplayId = target?.Id ?? displayId,
            Mode = PlacementModes.ToWire(mode),
            Bounds = result.Bounds,
            Rule = ruleView
        };
    }

    public MsSimpleResult FlashWindow(long hwnd)
    {
        if (!_ops.IsWindow(hwnd)) return MsSimpleResult.Fail(MsErrorCodes.WindowGone, "窗口已关闭");
        try
        {
            var rect = _ops.GetRect(hwnd);
            _host.Flash(rect);
            var fi = new FLASHWINFO
            {
                cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<FLASHWINFO>(),
                hwnd = (nint)hwnd,
                dwFlags = FLASHW_ALL,
                uCount = 3,
                dwTimeout = 0
            };
            FlashWindowEx(ref fi);
            return MsSimpleResult.Success();
        }
        catch (Exception ex)
        {
            return MsSimpleResult.Fail(MsErrorCodes.Unknown, ex.Message);
        }
    }

    // ───────────── 规则 ─────────────

    public MsRulesResult GetRules()
    {
        var snap = CurrentDisplays();
        return new MsRulesResult { Rules = _rules.GetAll().Select(r => RuleMatcher.ToView(r, snap)).ToList() };
    }

    public MsRuleResult SaveRule(MultiScreenRule input)
    {
        var snap = CurrentDisplays();
        var target = DisplayResolver.ResolveRuleTarget(snap, input.DisplayId, input.DisplayEdidKey);
        if (target is not null)
        {
            if (string.IsNullOrWhiteSpace(input.DisplayName)) input.DisplayName = target.Name;
            if (string.IsNullOrWhiteSpace(input.DisplayEdidKey)) input.DisplayEdidKey = target.EdidKey;
        }

        var (status, rule, error) = _rules.Save(input);
        if (status == RuleStore.SaveStatus.Invalid)
            return new MsRuleResult { Ok = false, ErrorCode = MsErrorCodes.InvalidRule, Message = error };
        if (status == RuleStore.SaveStatus.NotFound)
            return new MsRuleResult { Ok = false, ErrorCode = MsErrorCodes.NotFound, Message = error };

        if (rule!.Enabled && target is not null)
        {
            var saved = rule;
            _ = Task.Run(() => SafeRun("apply saved rule", () => ApplyRuleToOpenWindows(saved)));
        }
        return new MsRuleResult { Ok = true, Rule = RuleMatcher.ToView(rule, snap) };
    }

    public MsSimpleResult DeleteRule(string id)
        => _rules.Delete(id) ? MsSimpleResult.Success() : MsSimpleResult.Fail(MsErrorCodes.NotFound, $"规则不存在: {id}");

    // ───────────── RuleRunner ─────────────

    private void OnWindowEvent(uint eventType, long hwnd)
    {
        // 宿主线程：只做集合操作和排队
        switch (eventType)
        {
            case EVENT_SYSTEM_FOREGROUND:
                ThreadPool.QueueUserWorkItem(_ => SafeRun("foreground", () => TrackForeground(hwnd)));
                break;
            case EVENT_OBJECT_SHOW:
            case EVENT_OBJECT_UNCLOAKED:
                if (_hasEnabledRules && _runner.OnWindowShown(hwnd))
                {
                    _ = Task.Delay(RuleDelayMs).ContinueWith(_ => SafeRun("rule evaluate", () => EvaluateShown(hwnd)));
                }
                break;
            case EVENT_OBJECT_HIDE:
            case EVENT_OBJECT_CLOAKED:
                _runner.OnWindowGone(hwnd);
                break;
            case EVENT_OBJECT_DESTROY:
                _runner.OnWindowGone(hwnd);
                _placement.Forget(hwnd);
                break;
        }
    }

    private void TrackForeground(long hwnd)
    {
        if (TryReadEligible(hwnd, null, out _)) Interlocked.Exchange(ref _lastEligibleForeground, hwnd);
    }

    private RuleWindowState ToState(Win32WindowEnumerator.RawWindow raw, DisplaySnapshot snap)
    {
        long h = raw.Candidate.Handle;
        return new RuleWindowState
        {
            Handle = h,
            ProcessName = raw.Candidate.ProcessName,
            Title = raw.Candidate.Title,
            DisplayId = snap.FindByMonitor(_ops.GetMonitor(h))?.Id,
            IsMaximized = _ops.IsMaximized(h),
            IsBorderlessByUs = _placement.IsBorderless(h)
        };
    }

    private void EvaluateShown(long hwnd)
    {
        var snap = CurrentDisplays();
        RuleWindowState? state = null;
        Win32WindowEnumerator.RawWindow? raw = null;
        if (TryReadEligible(hwnd, null, out var r))
        {
            raw = r;
            state = ToState(r, snap);
        }
        var decision = _runner.EvaluateShown(hwnd, state, _rules.GetAll(), snap);
        if (decision is not null && raw is not null) Apply(decision, raw, RuleTriggers.WindowShown);
    }

    private void ReapplyForReconnect(IReadOnlyList<DisplayInfo> reconnected)
    {
        var snap = CurrentDisplays();
        var rules = _rules.GetAll();
        var cache = new Dictionary<int, string?>();
        foreach (var h in _enumerator.EnumerateTopLevel())
        {
            if (!TryReadEligible(h, cache, out var raw)) continue;
            var decision = _runner.EvaluateForReconnect(ToState(raw, snap), rules, snap, reconnected);
            if (decision is not null) Apply(decision, raw, RuleTriggers.DisplayReconnected);
        }
    }

    private void ApplyRuleToOpenWindows(MultiScreenRule rule)
    {
        var snap = CurrentDisplays();
        var cache = new Dictionary<int, string?>();
        foreach (var h in _enumerator.EnumerateTopLevel())
        {
            if (!TryReadEligible(h, cache, out var raw)) continue;
            var decision = _runner.EvaluateForRule(ToState(raw, snap), rule, snap);
            if (decision is not null) Apply(decision, raw, RuleTriggers.RuleSaved);
        }
    }

    private void Apply(RuleDecision decision, Win32WindowEnumerator.RawWindow raw, string trigger)
    {
        long h = raw.Candidate.Handle;
        var result = _placement.Move(h, decision.Target, decision.Mode);
        _log($"multiscreen: rule {decision.Rule.Id} ({trigger}) {raw.Candidate.ProcessName} -> {decision.Target.Id}: {(result.Ok ? "ok" : result.ErrorCode)}");
        try
        {
            RuleApplied?.Invoke(new MsRuleAppliedEvent
            {
                Ok = result.Ok,
                ErrorCode = result.ErrorCode,
                Message = result.Message,
                RuleId = decision.Rule.Id,
                ProcessName = raw.Candidate.ProcessName,
                Hwnd = HwndText.Format(h),
                Title = raw.Candidate.Title,
                DisplayId = decision.Target.Id,
                DisplayName = decision.Target.Name,
                Mode = PlacementModes.ToWire(decision.Mode),
                Trigger = trigger
            });
        }
        catch
        {
            // 广播失败不影响套用
        }
    }

    private void SafeRun(string what, Action action)
    {
        if (_disposed) return;
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _log($"multiscreen: {what} failed {ex.GetType().Name}: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _rules.Changed -= UpdateRuleFlag;
        _debounce.Dispose();
        _host.Dispose();
    }
}
