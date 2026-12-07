using System.IO;
using System.Threading.Channels;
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
    private const int ForegroundDebounceMs = 300;

    private readonly Action<string> _log;
    private readonly DisplayMonitor _displays = new(new Win32DisplaySource());
    private readonly Win32WindowEnumerator _enumerator = new();
    private readonly Win32WindowOps _ops;
    private readonly PlacementEngine _placement;
    private readonly RuleStore _rules;
    private readonly RuleRunnerCore _runner = new();
    private readonly MultiScreenHost _host;
    private readonly System.Threading.Timer _debounce;
    private readonly System.Threading.Timer _fgDebounce;
    private readonly object _lifetime = new();
    private Task? _startup;
    private readonly Channel<Action> _foregroundQueue = Channel.CreateUnbounded<Action>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly Task _foregroundPump;
    private long _displayDue;
    private long _foregroundDue;
    private readonly ForegroundHistory _history = new();
    private readonly int _selfPid = Environment.ProcessId;
    private string? _lastForegroundDiagnostic;
    private volatile bool _disposed;

    public event Action<MsDisplaysChangedEvent>? DisplaysChanged;
    public event Action<MsRuleAppliedEvent>? RuleApplied;
    public event Action<MsForegroundResult>? ForegroundChanged;

    public MultiScreenService(Action<string> log, string? rulesPath = null)
    {
        _log = log;
        _ops = new Win32WindowOps(() => _history.Last);
        _placement = new PlacementEngine(_ops);
        _rules = new RuleStore(rulesPath ?? Path.Combine(HaloDeckPaths.ResolveAppDataRoot(), RuleStore.FileName));
        _host = new MultiScreenHost(log);
        _host.DisplayChangeSignal += reason => RequestDisplayRefresh(reason);
        _host.WindowEvent += OnWindowEvent;
        _debounce = new System.Threading.Timer(_ => SafeRun("display refresh", PublishDisplays), null, Timeout.Infinite, Timeout.Infinite);
        _fgDebounce = new System.Threading.Timer(_ => _foregroundQueue.Writer.TryWrite(BroadcastForegroundIfChanged),
            null, Timeout.Infinite, Timeout.Infinite);
        _foregroundPump = Task.Run(async () =>
        {
            await foreach (var action in _foregroundQueue.Reader.ReadAllAsync().ConfigureAwait(false))
                SafeRun("foreground", action);
        });
    }

    public string RulesPath => _rules.FilePath;

    public Task StartAsync()
    {
        lock (_lifetime)
        {
            if (_disposed) return Task.CompletedTask;
            return _startup ??= Task.Run(() => SafeRun("start", () =>
            {
                SafeRun("load rules", () => _rules.GetAll());
                if (_rules.LastLoadRecoveredFromCorruption) _log("multiscreen: rules file was corrupt, backed up to .bad");
                SafeRun("initial display query", () => _displays.Publish(() => !_disposed, CommitDisplays));
                SafeRun("initial foreground", () =>
                {
                    var initial = GetForeground();
                    _foregroundQueue.Writer.TryWrite(() => _history.SetBaseline(initial));
                });
                _host.Start();
            }));
        }
    }

    // ───────────── 显示器 ─────────────

    public MultiScreenSummary Summary
    {
        get
        {
            var snap = CurrentDisplays();
            return new MultiScreenSummary(snap.DisplayCount, snap.Mirrored);
        }
    }

    public MsDisplaysResult GetDisplays() => MsDisplaysResult.From(_displays.Query());

    private DisplaySnapshot CurrentDisplays() => _displays.Current;

    public void RequestDisplayRefresh(string reason)
    {
        lock (_lifetime)
        {
            if (_disposed) return;
            Interlocked.Exchange(ref _displayDue, Environment.TickCount64 + DisplayDebounceMs);
            _debounce.Change(DisplayDebounceMs, Timeout.Infinite);
        }
    }

    private void PublishDisplays()
    {
        long due;
        lock (_lifetime)
        {
            due = _displayDue;
            if (_disposed || due == 0) return;
            long remaining = due - Environment.TickCount64;
            if (remaining > 0)
            {
                _debounce.Change(remaining, Timeout.Infinite);
                return;
            }
        }
        _displays.Publish(() => !_disposed && Interlocked.CompareExchange(ref _displayDue, 0, due) == due, CommitDisplays);
    }

    private void CommitDisplays(DisplaySnapshot snap, bool changed)
    {
        var reconnected = _runner.OnDisplaysChanged(snap);
        if (changed)
        {
            _log($"multiscreen: displays changed -> {snap.DisplayCount} (mirrored={snap.Mirrored})");
            try { DisplaysChanged?.Invoke(MsDisplaysChangedEvent.From(snap)); } catch { }
            ScheduleForegroundCheck();
        }
        if (reconnected.Count > 0 && _rules.MayHaveEnabledRules)
        {
            _ = Task.Delay(ReconnectSettleMs).ContinueWith(_ => SafeRun("reconnect reapply", () => ReapplyForReconnect(reconnected)));
        }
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

    private Win32WindowEnumerator.RawWindow? ReadExternalWindow(long hwnd, Dictionary<int, string?>? exeCache)
    {
        // 同进程 GetWindowText 会同步发送 WM_GETTEXT；退出时 UI 线程可能正在等待前台消费者。
        GetWindowThreadProcessId((nint)hwnd, out uint ownerPid);
        return ownerPid == _selfPid ? null : _enumerator.Read(hwnd, exeCache);
    }

    private bool TryReadEligible(long hwnd, Dictionary<int, string?>? exeCache, out Win32WindowEnumerator.RawWindow raw)
    {
        raw = ReadExternalWindow(hwnd, exeCache)!;
        return raw is not null && WindowFilter.IsEligible(raw.Candidate, _selfPid,
            WindowFilter.IsShellCloak(raw.Candidate.Cloak) && IsFseSessionActive(exeCache));
    }

    private bool IsFseSessionActive(Dictionary<int, string?>? exeCache = null)
        => _enumerator.GetFseSessionSource(exeCache: exeCache) != FseSessionSource.None;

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
            Name = _enumerator.GetDisplayName(raw.ExePath, raw.Candidate.ProcessName),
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
        var handles = _enumerator.EnumerateTopLevel();
        var fse = _enumerator.GetFseSessionSource(handles, cache);
        int visible = 0, minimized = 0, shellCloaked = 0, appCloaked = 0, inheritedCloak = 0, otherDesktop = 0, unknown = 0, failed = 0;
        int excludedCloak = 0, excludedOtherDesktop = 0, excludedNoTitle = 0, excludedOwnerOrTool = 0;
        foreach (var h in handles)
        {
            try
            {
                var raw = ReadExternalWindow(h, cache);
                if (raw is null) continue;
                var c = raw.Candidate;
                if (c.IsVisible) visible++;
                if (c.IsOnCurrentVirtualDesktop == false) otherDesktop++;
                if (c.Cloak == WindowCloak.Unknown) unknown++;
                else
                {
                    if ((c.Cloak & WindowCloak.Shell) != 0) shellCloaked++;
                    if ((c.Cloak & WindowCloak.App) != 0) appCloaked++;
                    if ((c.Cloak & WindowCloak.Inherited) != 0) inheritedCloak++;
                }
                switch (WindowFilter.GetExclusionReason(c, _selfPid, fse != FseSessionSource.None))
                {
                    case WindowExclusionReason.None: break;
                    case WindowExclusionReason.Cloak: excludedCloak++; continue;
                    case WindowExclusionReason.OtherDesktop: excludedOtherDesktop++; continue;
                    case WindowExclusionReason.NoTitle: excludedNoTitle++; continue;
                    case WindowExclusionReason.OwnerOrTool: excludedOwnerOrTool++; continue;
                    default: continue;
                }
                var info = BuildInfo(raw, snap, includeIcons);
                if (info.State == "minimized") minimized++;
                list.Add(info);
            }
            catch
            {
                failed++;
            }
        }
        string fseSource = fse switch
        {
            FseSessionSource.Ft => "ft",
            FseSessionSource.FullscreenShell => "fullscreenShell",
            _ => "none"
        };
        _log($"multiscreen windows: total={handles.Count} visible={visible} eligible={list.Count} minimized={minimized} " +
            $"shellCloaked={shellCloaked} appCloaked={appCloaked} inheritedCloak={inheritedCloak} otherDesktop={otherDesktop} " +
            $"unknownCloak={unknown} failed={failed} fseActive={fse != FseSessionSource.None} fseSource={fseSource} " +
            $"excludedCloak={excludedCloak} excludedOtherDesktop={excludedOtherDesktop} " +
            $"excludedNoTitle={excludedNoTitle} excludedOwner/tool={excludedOwnerOrTool}");
        return new MsWindowsResult { SelfElevated = _ops.IsSelfElevated, Windows = list };
    }

    public WindowInfo AddWindowIcon(WindowInfo window)
    {
        nint hwnd = (nint)window.Handle;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid != (uint)window.ProcessId &&
            (!window.IsUwp || Win32WindowEnumerator.ReadClass(hwnd) != WindowFilter.UwpFrameClass ||
             Win32WindowEnumerator.FindUwpCorePid(hwnd, (int)pid) != window.ProcessId)) return window;
        return window with { Icon = _enumerator.GetIconDataUri(window.Handle, window.ExePath) };
    }

    /// <summary>
    /// “当前程序”：当前前台合格 → current；否则最近跟踪到的合格前台 → last；已关闭则 Z 序第一个合格窗口 → zorder；都没有 → desktop。
    /// </summary>
    public MsForegroundResult GetForeground()
    {
        var snap = CurrentDisplays();
        var cache = new Dictionary<int, string?>();
        var eligible = new Dictionary<long, Win32WindowEnumerator.RawWindow?>();
        long fg = GetForegroundWindow();
        var handles = new Lazy<IReadOnlyList<long>>(_enumerator.EnumerateTopLevel);
        var fse = new Lazy<bool>(() => _enumerator.GetFseSessionSource(handles.Value, cache) != FseSessionSource.None);
        Win32WindowEnumerator.RawWindow? current = null;
        bool IsEligible(long h)
        {
            if (!eligible.TryGetValue(h, out var r))
            {
                var raw = ReadExternalWindow(h, cache);
                if (h == fg) current = raw;
                r = raw is not null && WindowFilter.IsEligible(raw.Candidate, _selfPid,
                    WindowFilter.IsShellCloak(raw.Candidate.Cloak) && fse.Value) ? raw : null;
                eligible[h] = r;
            }
            return r is not null;
        }

        IEnumerable<(long Hwnd, bool Minimized)> ZOrder()
        {
            foreach (var h in handles.Value)
            {
                if (IsEligible(h)) yield return (h, _ops.IsMinimized(h));
            }
        }

        var pick = ForegroundResolver.Pick(fg, IsEligible, _history.Last, ZOrder());
        bool fseActive = (fse.IsValueCreated || current?.Candidate.IsFseShell == true) && fse.Value;
        string diagnostic = $"multiscreen foreground: process={current?.Candidate.ProcessName} class={current?.Candidate.ClassName} " +
            $"shell={current?.Candidate.IsFseShell == true} fseChecked={fse.IsValueCreated} fseActive={fseActive} " +
            $"foundProgram={pick is not null}";
        if (Interlocked.Exchange(ref _lastForegroundDiagnostic, diagnostic) != diagnostic) _log(diagnostic);
        if (pick is null)
        {
            string? primary = (snap.Displays.FirstOrDefault(d => d.IsPrimary) ?? snap.Displays.FirstOrDefault())?.Id;
            return MsForegroundResult.Desktop(primary);
        }

        var (hwnd, source) = pick.Value;
        return MsForegroundResult.ForWindow(BuildInfo(eligible[hwnd]!, snap, true), source);
    }

    private void ScheduleForegroundCheck()
    {
        lock (_lifetime)
        {
            if (_disposed) return;
            Interlocked.Exchange(ref _foregroundDue, Environment.TickCount64 + ForegroundDebounceMs);
            _fgDebounce.Change(ForegroundDebounceMs, Timeout.Infinite);
        }
    }

    // 与前台钩子共用一个有序消费者，发布只按上次广播的 kind/hwnd/displayId 去重。
    private void BroadcastForegroundIfChanged()
    {
        long due;
        lock (_lifetime)
        {
            if (_disposed) return;
            due = _foregroundDue;
            long remaining = due - Environment.TickCount64;
            if (remaining > 0)
            {
                _fgDebounce.Change(remaining, Timeout.Infinite);
                return;
            }
        }
        var result = GetForeground();
        if (_disposed || due != Interlocked.Read(ref _foregroundDue) || !_history.RecordPublication(result)) return;
        try { ForegroundChanged?.Invoke(result); } catch { }
    }

    public bool IsWindowOnDisplay(long hwnd, string displayId)
    {
        var target = _displays.Query().FindById(displayId);
        return target is not null && _ops.IsWindow(hwnd) && target.MonitorHandles.Contains(_ops.GetMonitor(hwnd));
    }

    public bool PlacementNeedsActivation(long hwnd, PlacementMode mode)
        => mode == PlacementMode.Maximize || _ops.IsMinimized(hwnd) || _ops.IsMaximized(hwnd);

    public MsMoveResult MoveWindow(long hwnd, string displayId, PlacementMode mode, bool remember, string? titleContains,
        Func<bool>? identityMatches = null, uint? expectedProcessId = null)
    {
        string hText = HwndText.Format(hwnd);
        var snap = _displays.Query();
        var raw = ReadExternalWindow(hwnd, null);
        if (raw is null || (expectedProcessId is uint expected &&
            expected != raw.Candidate.ProcessId && expected != raw.ProcessHandleOwnerPid))
        {
            return new MsMoveResult { Ok = false, ErrorCode = MsErrorCodes.WindowGone, Message = "窗口已关闭", Hwnd = hText, DisplayId = displayId, Mode = PlacementModes.ToWire(mode) };
        }

        if (PlacementNeedsActivation(hwnd, mode) && !ForegroundGuard.TryAllow("MultiScreenService.MoveWindow"))
            return new MsMoveResult { Ok = false, ErrorCode = "ForegroundBlocked", Message = "请先收起 Game Bar 再移动此窗口", Hwnd = hText, DisplayId = displayId };

        var target = snap.FindById(displayId);
        bool allowShellCloak = target is not null && IsFseSessionActive();
        var result = target is null || identityMatches is null
            ? _placement.Move(hwnd, target, mode, allowShellCloak)
            : _placement.MoveWhen(hwnd, mode, () => target, identityMatches, allowShellCloak)
                ?? PlacementResult.Fail(MsErrorCodes.WindowGone, "目标窗口已关闭或已被替换");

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

        ScheduleForegroundCheck();
        _log($"multiscreen move: process={raw.Candidate.ProcessName} class={raw.Candidate.ClassName} " +
            $"shellCloakedBefore={WindowFilter.IsShellCloak(raw.Candidate.Cloak)} ok={result.Ok} " +
            $"visibilityBlocked={result.ErrorCode is MsErrorCodes.WindowCloaked or MsErrorCodes.WindowOnOtherDesktop}");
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
                _foregroundQueue.Writer.TryWrite(() => TrackForeground(hwnd));
                break;
            case EVENT_SYSTEM_MOVESIZEEND:
                _foregroundQueue.Writer.TryWrite(() => RecheckWindow(hwnd, destroyed: false));
                break;
            case EVENT_OBJECT_SHOW:
            case EVENT_OBJECT_UNCLOAKED:
                _foregroundQueue.Writer.TryWrite(() =>
                {
                    if (_history.NeedsRecheck(hwnd, destroyed: false, whenDesktop: true)) ScheduleForegroundCheck();
                });
                if (_rules.MayHaveEnabledRules && _runner.OnWindowShown(hwnd, out long appearance))
                {
                    _ = Task.Delay(RuleDelayMs).ContinueWith(_ => SafeRun("rule evaluate", () => EvaluateShown(hwnd, appearance)));
                }
                break;
            case EVENT_OBJECT_HIDE:
            case EVENT_OBJECT_CLOAKED:
                _runner.OnWindowGone(hwnd);
                _foregroundQueue.Writer.TryWrite(() => RecheckWindow(hwnd, destroyed: false));
                break;
            case EVENT_OBJECT_DESTROY:
                _runner.OnWindowGone(hwnd);
                _placement.Forget(hwnd);
                _foregroundQueue.Writer.TryWrite(() => RecheckWindow(hwnd, destroyed: true));
                break;
        }
    }

    private void TrackForeground(long hwnd)
    {
        _history.Observe(hwnd, hwnd != 0 && TryReadEligible(hwnd, null, out _));
        ScheduleForegroundCheck();
    }

    private void RecheckWindow(long hwnd, bool destroyed)
    {
        if (_history.NeedsRecheck(hwnd, destroyed)) ScheduleForegroundCheck();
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
            IsBorderlessByUs = _placement.IsBorderless(h),
            HasSavedStyles = _placement.HasSavedStyles(h)
        };
    }

    private void EvaluateShown(long hwnd, long appearance)
    {
        var snap = CurrentDisplays();
        RuleWindowState? state = null;
        Win32WindowEnumerator.RawWindow? raw = null;
        if (TryReadEligible(hwnd, null, out var r))
        {
            raw = r;
            state = ToState(r, snap);
        }
        var decision = _runner.EvaluateShown(hwnd, state, _rules.GetAll(), snap, appearance);
        if (decision is not null && raw is not null) Apply(decision, raw, RuleTriggers.WindowShown, appearance);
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
        var target = DisplayResolver.ResolveRuleTarget(snap, rule.DisplayId, rule.DisplayEdidKey);
        if (target is null) return;
        PlacementModes.TryParse(rule.Mode, out var mode);
        var decision = new RuleDecision(rule, target, mode);
        var cache = new Dictionary<int, string?>();
        foreach (var h in _enumerator.EnumerateTopLevel())
        {
            if (!_rules.IsCurrent(rule)) return;
            if (!TryReadEligible(h, cache, out var raw)) continue;
            if (RuleMatcher.Match(new[] { rule }, raw.Candidate.ProcessName, raw.Candidate.Title) is not null)
                Apply(decision, raw, RuleTriggers.RuleSaved);
        }
    }

    private void Apply(RuleDecision decision, Win32WindowEnumerator.RawWindow raw, string trigger, long? appearance = null)
    {
        long h = raw.Candidate.Handle;
        if (PlacementNeedsActivation(h, decision.Mode) && !ForegroundGuard.TryAllow("MultiScreenService.ApplyRule")) return;
        bool Current() => !_disposed && _rules.IsCurrent(decision.Rule)
            && (appearance is null || _runner.IsCurrentAppearance(h, appearance.Value));
        DisplayInfo? SelectTarget()
        {
            if (!TryReadEligible(h, null, out var live) || live.Candidate.ProcessId != raw.Candidate.ProcessId) return null;
            var snap = CurrentDisplays();
            var fresh = _runner.EvaluateForRule(ToState(live, snap), decision.Rule, snap);
            return fresh is not null && fresh.Target.Id == decision.Target.Id ? fresh.Target : null;
        }
        var result = _placement.MoveWhen(h, decision.Mode, SelectTarget, Current, IsFseSessionActive());
        if (result?.Ok == true) ScheduleForegroundCheck();
        if (result is null || _disposed) return;
        _rules.IfCurrent(decision.Rule, () => PublishRuleApplied(decision, raw, trigger, result));
    }

    private void PublishRuleApplied(RuleDecision decision, Win32WindowEnumerator.RawWindow raw, string trigger, PlacementResult result)
    {
        _log($"multiscreen rule: process={raw.Candidate.ProcessName} class={raw.Candidate.ClassName} ok={result.Ok}");
        try
        {
            RuleApplied?.Invoke(new MsRuleAppliedEvent
            {
                Ok = result.Ok,
                ErrorCode = result.ErrorCode,
                Message = result.Message,
                RuleId = decision.Rule.Id,
                ProcessName = raw.Candidate.ProcessName,
                Hwnd = HwndText.Format(raw.Candidate.Handle),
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
        catch
        {
            _log($"multiscreen: {what} failed=true");
        }
    }

    public void Dispose()
    {
        Task? startup;
        lock (_lifetime)
        {
            if (_disposed) return;
            _disposed = true;
            startup = _startup;
        }
        _host.Dispose();
        startup?.GetAwaiter().GetResult();
        _foregroundQueue.Writer.TryComplete();
        _foregroundPump.GetAwaiter().GetResult();
        _debounce.Dispose();
        _fgDebounce.Dispose();
    }
}
