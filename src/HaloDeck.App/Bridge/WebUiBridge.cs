using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;
using HaloDeck.App.Bridge.Channels;
using HaloDeck.App.Bridge.GameBar;
using HaloDeck.App.Native;
using HaloDeck.App.Native.MultiScreen;
using HaloDeck.App.Plugins;
using HaloDeck.Core.Analysis;
using HaloDeck.Core.Components;
using HaloDeck.Core.Config;
using HaloDeck.Core.Discovery;
using HaloDeck.Core.Injection;
using HaloDeck.Core.Models;
using HaloDeck.Core.MultiScreen;
using HaloDeck.Core.Plugins;
using HaloDeck.Core.Process;
using HaloDeck.Core.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace HaloDeck.App.Bridge;

public sealed class WebUiBridge : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SettingsStore _settingsStore;
    private readonly ComponentManager _componentManager;
    private readonly InjectionEngine _injectionEngine;
    private readonly GameLibraryService _libraryService;
    private readonly RunningGameTracker _runningTracker;
    private readonly BackgroundAutoInjector _backgroundAutoInjector;
    private readonly InputHubService _inputHub;
    private readonly Dispatcher _dispatcher;
    private static readonly bool IsVerifyOrCaptureCliRun = Environment.GetCommandLineArgs()
        .Any(a => a.StartsWith("--verify-", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(a, "--capture-docs", StringComparison.OrdinalIgnoreCase));

    private readonly SystemControlService _systemControl;
    private readonly PowerControlQueue _powerControlQueue = new();
    private readonly GpdControllerService _gpdController = new();
    private readonly HandheldToolboxService _toolbox = new();
    private readonly GameXInputIsolator _xinputIsolator = new();
    private readonly RtssSharedMemoryClient _rtssClient = new();
    private readonly GyroMotionService _gyroService;
    private readonly PluginStoreService _pluginStore = new();
    private readonly PluginProcessHost _pluginHost;
    private readonly PluginRegistryClient _pluginRegistry = new();
    private readonly SemaphoreSlim _pluginInstallGate = new(1, 1);
    private readonly AppUpdateService _appUpdater = new();
    private readonly SemaphoreSlim _appUpdateGate = new(1, 1);
    private AppUpdateInfo? _latestUpdateInfo;
    private readonly PowerPeripheralOptimizer _powerOptimizer;
    private string? _lastPluginRunningGameId;
    private GameEntry? _lastPluginRunningGame;
    private DateTime _lastPluginIdleReapUtc = DateTime.UtcNow;
    private readonly BackgroundEcoIsolator _steadyEcoIsolator = new();
    private readonly object _steadyEcoLock = new();

    private readonly UiChannelHub _channels = new(BridgeLog.Write);
    private readonly MultiScreenService _multiScreen;
    private readonly LosslessScalingService _lossless = new();
    private DateTime _lastLosslessPollUtc;
    private readonly Dictionary<WebView2, WebView2UiChannel> _webViewChannels = new();
    private Task<CoreWebView2Environment>? _sharedEnvTask;
    private AppSettings _settings;
    private IReadOnlyList<GameEntry> _cachedGames = Array.Empty<GameEntry>();
    private GameEntry? _runningGame;
    private string? _selectedInspectGameId;

    private bool? _lastObservedAcOnline;
    private bool? _pendingAcOnline;
    private int _pendingAcConfirmCount;
    private string? _appliedProfileGameId;
    private int? _preProfileRefreshRateHz;
    private bool? _preProfileDynamicRefreshRate;
    private bool _steadyEcoActive;
    private SteadyEcoPowerOptions? _lastAppliedSteadyPowerOpts;
    private DateTime _lastSteadyGameSeenUtc = DateTime.MinValue;
    private DateTime _lastBackgroundIsolatePassUtc = DateTime.MinValue;
    private int _lastSteadyIsolatedGamePid;
    private DateTime _lastFanCurvePushUtc = DateTime.MinValue;
    private int _lastFanCurveTempC = -999;
    private SystemControlState? _latestSystemState;
    private readonly SemaphoreSlim _tdpFastGate = new(1, 1);
    private readonly SemaphoreSlim _brightFastGate = new(1, 1);
    private readonly SemaphoreSlim _volFastGate = new(1, 1);
    private readonly TdpLockReconciler _tdpReconciler = new();
    private bool _wasHardwareServiceReady;
    private DateTime _lastPollTickUtc = DateTime.MinValue;
    private readonly object _saveLock = new();
    private CancellationTokenSource? _saveCts;
    private readonly object _gyroRecLock = new();
    private CancellationTokenSource? _gyroRecCts;
    private readonly object _qamLearnLock = new();
    private CancellationTokenSource? _qamLearnCts;

    public event Action? RequestHideQam;
    public event Func<Task>? RequestHideQamAsync;
    public event Action? RequestToggleQam;
    public event Func<GameBarUiChannel?, Task<bool>>? RequestShowConsole;
    public event Action? RequestToggleFullscreen;
    public event Action? RequestMinimizeToTray;
    public event Action? RequestStartWindowDrag;
    public event Action? RequestRepositionQam;
    public event Action? RequestExitForRelaunch;
    public event Action? OverlayHudUpdated;
    public event Action<string>? LanguageChanged;
    public event Action<WindowBackdropMode, bool>? WindowBackdropChanged;

    public WindowBackdropMode CurrentWindowBackdrop =>
        UiThemeCatalog.ResolveBackdropMode(_settings.UiTheme, _pluginStore.GetActiveThemeOverride()?.Variables);

    private void NotifyWindowBackdropChanged()
        => WindowBackdropChanged?.Invoke(CurrentWindowBackdrop, UiThemeCatalog.IsLight(_settings.UiTheme));

    public string EffectiveLanguage =>
        UiLanguageResolver.ResolveEffectiveLanguage(_settings.UiLanguage, CultureInfo.CurrentUICulture.Name);

    public void NotifyToast(string kind, string message)
        => BroadcastEvent("toast", new { kind, message });

    public WebUiBridge(
        SettingsStore settingsStore,
        ComponentManager componentManager,
        InjectionEngine injectionEngine,
        GameLibraryService libraryService,
        RunningGameTracker runningTracker,
        BackgroundAutoInjector backgroundAutoInjector,
        InputHubService inputHub,
        Dispatcher dispatcher)
    {
        _settingsStore = settingsStore;
        _componentManager = componentManager;
        _injectionEngine = injectionEngine;
        _libraryService = libraryService;
        _runningTracker = runningTracker;
        _backgroundAutoInjector = backgroundAutoInjector;
        _inputHub = inputHub;
        _dispatcher = dispatcher;
        _pluginHost = new(_pluginStore);
        _settings = _settingsStore.Load();
        AllyDeckFeatureScope.SetPowerAndFanControl(_settings.EnablePowerAndFanControl);
        Win32Interop.IsProcessFrozenPredicate = _toolbox.IsPidFrozen;
        _settings.UiTheme = UiThemeCatalog.Normalize(_settings.UiTheme);
        _settings.UiLayout = string.Equals(_settings.UiLayout, "cockpit", StringComparison.OrdinalIgnoreCase) ? "cockpit" : "bento";
        _settings.UiLanguage = UiLanguageResolver.NormalizeUiLanguage(_settings.UiLanguage);
        if (IsVerifyOrCaptureCliRun)
        {
            string verifyBackup = Path.Combine(Path.GetTempPath(), $"halodeck_verify_steady_{Environment.ProcessId}.json");
            _powerOptimizer = new PowerPeripheralOptimizer(new VerifyMemoryPowerBackend(), verifyBackup);
        }
        else
        {
            _powerOptimizer = new PowerPeripheralOptimizer();
            // Always clean up any stale backup and ensure SteadyEco / CPU cap are rolled back to clean OS defaults
            _powerOptimizer.RecoverIfStaleBackupExists(0);
            if (_settings.CpuMaxFreqMhz != 0 || !string.Equals(_settings.SteadyEcoMode, "off", StringComparison.OrdinalIgnoreCase))
            {
                _settings.CpuMaxFreqMhz = 0;
                _settings.SteadyEcoMode = "off";
                _settingsStore.Save(_settings);
            }
        }
        _systemControl = new SystemControlService(_powerOptimizer);
        _gyroService = new GyroMotionService(_inputHub, enableHardware: !IsVerifyOrCaptureCliRun);
        SyncGyroEffectiveProfile(null);

        _inputHub.GamepadCountChanged += count =>
        {
            lock (_gameBarNavigationGate)
            {
                if (_gameBarNavigationChannel is { } channel) RefreshGameBarNavigation(channel);
            }
            BroadcastEvent("gamepadStatus", new { connectedCount = count });
        };

        _inputHub.UiGamepadAction += PublishGamepadAction;

        _inputHub.BackButtonGamepadRecorded += codes =>
            BroadcastEvent("backButtonGamepadRecorded", new { codes });

        _inputHub.QamKeyCaptured += OnQamKeyCaptured;

        _pluginHost.PluginBackendEvent += (pluginId, eventName, data) =>
            BroadcastEvent("pluginEvent", new { pluginId, eventName, data });

        _multiScreen = new MultiScreenService(MultiScreenLog.Write);
        _multiScreen.DisplaysChanged += ev => BroadcastEvent("msDisplaysChanged", ev);
        _multiScreen.RuleApplied += ev => BroadcastEvent("msRuleApplied", ev);
        _multiScreen.ForegroundChanged += ev => BroadcastEvent("msForegroundChanged", ev);

        if (!IsVerifyOrCaptureCliRun)
        {
            SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;
        }
    }

    public AppSettings Settings => _settings;
    public IReadOnlyList<GameEntry> CachedGames => _cachedGames;
    public GameEntry? RunningGame => _runningGame;
    public RtssSharedMemoryClient RtssClient => _rtssClient;
    public string ActiveOverlayBackend { get; set; } = RtssOsdFormatter.ModeNative;
    public SystemControlState LatestSystemState => _latestSystemState ?? (_latestSystemState = EnrichSystemState(_systemControl.GetState()));
    public int ResumeAllFrozenGames() => _toolbox.ResumeAllFrozenProcesses();
    public bool SuppressHardwareCleanupOnDispose { get; set; }

    public void MuteActiveGameControllerInput(nint externalForegroundHwnd)
    {
        if (ForegroundGuard.IsProtected(Win32Interop.GetForegroundWindow())) return;
        if (!_settings.MuteGameGamepadInOverlay)
        {
            if (_xinputIsolator.HasMutedProcesses)
            {
                _xinputIsolator.RestoreAll();
            }
            return;
        }

        if (_runningGame is { IsCurrentlyRunning: true, RunningPid: > 4 and int runPid })
        {
            bool highRisk = _runningGame.AntiCheat?.RiskLevel == AntiCheatRiskLevel.HighRisk;
            _xinputIsolator.TryMuteProcess(runPid, knownHighRiskAntiCheat: highRisk);
        }

        if (externalForegroundHwnd != 0 && Win32Interop.IsWindow(externalForegroundHwnd) &&
            ForegroundGuard.Classify(externalForegroundHwnd) is ForegroundOwner.Game or ForegroundOwner.Other)
        {
            Win32Interop.GetWindowThreadProcessId(externalForegroundHwnd, out uint fgPid);
            if (fgPid > 4 && fgPid != (uint)Environment.ProcessId)
            {
                bool highRisk = _runningGame is { RunningPid: var rp } && rp == (int)fgPid &&
                                _runningGame.AntiCheat?.RiskLevel == AntiCheatRiskLevel.HighRisk;
                _xinputIsolator.TryMuteProcess((int)fgPid, knownHighRiskAntiCheat: highRisk);
            }
        }
    }

    public void RestoreMutedGameControllerInput()
    {
        _xinputIsolator.RestoreAll();
    }

    public void NotifySystemPowerResume(string source)
    {
        if (IsVerifyOrCaptureCliRun)
        {
            return;
        }

        _tdpReconciler.NotifyPowerResume(DateTime.UtcNow, source);
        _systemControl.InvalidatePowerSchemeCache();
        _lastFanCurvePushUtc = DateTime.MinValue;
    }

    private void OnSystemPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            NotifySystemPowerResume("SystemEvents.Resume");
        }
    }

    public void Dispose()
    {
        if (!IsVerifyOrCaptureCliRun)
        {
            SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
        }
        CancelRecordGyroTrigger();
        _inputHub.QamKeyCaptured -= OnQamKeyCaptured;
        CancelLearnQamKey();
        _gyroService.Dispose();
        _pluginHost.Dispose();
        _pluginRegistry.Dispose();
        _pluginInstallGate.Dispose();
        _appUpdater.Dispose();
        _appUpdateGate.Dispose();
        _rtssClient.Dispose();
        _xinputIsolator.Dispose();
        FlushPendingSettingsSave();
        try
        {
            if (!SuppressHardwareCleanupOnDispose || _steadyEcoActive)
            {
                _steadyEcoIsolator.Dispose();
                _powerOptimizer.Dispose();
            }

            if (AllyDeckFeatureScope.PowerAndFanControlEnabled && !SuppressHardwareCleanupOnDispose && _settings.FanMode != "auto")
            {
                var st = _systemControl.HardwareClient.GetStatus();
                if (st.ServiceRunning && st.EcReady)
                {
                    _systemControl.HardwareClient.SetFan("auto", _settings.ManualFanPercent, 48);
                }
            }
        }
        catch
        {
            // Ignore shutdown restoration failures
        }
        _toolbox.Dispose();
        _systemControl.Dispose();
        _multiScreen.Dispose();
    }

    public async Task InitializeAsync()
    {
        _cachedGames = await _libraryService.ScanAllAsync(_settings.ExcludedGameIds).ConfigureAwait(false);
        _runningGame = _runningTracker.Poll(_cachedGames);
        SyncGyroEffectiveProfile(_runningGame);
        if (!IsVerifyOrCaptureCliRun)
        {
            _ = Task.Run(() => _gyroService.InitializeProbe());
            _ = _multiScreen.StartAsync();
            // 启动同步与 UI 归属切换共用同一个顺序。
            _ = _powerControlQueue.RunAsync(() => SyncPowerControlAsync(_settings.EnablePowerAndFanControl));
        }
        if (_settingsStore.LastLoadWasFreshInstall && _settings.LaunchAtWindowsStartup && !IsVerifyOrCaptureCliRun)
        {
            // 全新安装（settings.json 不存在）：默认开启开机自启并立即注册（打包时走 appExecutionAlias），
            // 然后落盘，之后的启动按已保存的值处理。
            ApplyWindowsStartup(enabled: true, runAsAdmin: _settings.RunAsAdministrator);
            try
            {
                _settingsStore.Save(_settings);
            }
            catch
            {
                // 配置目录不可写时下次启动会再次按全新安装处理，不影响本次运行。
            }
        }
        else if (_settings.LaunchAtWindowsStartup && _settings.RunAsAdministrator && Win32Interop.IsCurrentProcessElevated())
        {
            ApplyWindowsStartup(enabled: true, runAsAdmin: true);
        }
        else if (_settings.LaunchAtWindowsStartup && !_settings.RunAsAdministrator && PackageIdentity.IsPackaged && !IsVerifyOrCaptureCliRun)
        {
            // MSIX：把旧版本写入的 WindowsApps 物理路径修正为稳定的 appExecutionAlias 路径（包更新后仍有效）
            ApplyWindowsStartup(enabled: true, runAsAdmin: false);
        }
        _ = RefreshComponentsCatalogSilentAsync();
        _ = SyncBackButtonHardwareSilentAsync();
        _ = CheckAppUpdateSilentOnStartupAsync();
    }

    private static string CurrentAppVersion
    {
        get
        {
            string? info = typeof(WebUiBridge).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info))
            {
                int plusIdx = info.IndexOf('+');
                if (plusIdx > 0) info = info[..plusIdx];
                return info.Trim();
            }
            return typeof(WebUiBridge).Assembly.GetName().Version?.ToString(3) ?? "0.6.2";
        }
    }

    private async Task CheckAppUpdateSilentOnStartupAsync()
    {
        if (!_settings.AutoCheckUpdatesOnStartup || IsVerifyOrCaptureCliRun) return;
        try
        {
            await Task.Delay(5000).ConfigureAwait(false);
            var info = await _appUpdater.CheckForUpdateAsync(
                CurrentAppVersion,
                includePrerelease: false,
                mirrorPrefix: _settings.PluginDownloadMirrorPrefix).ConfigureAwait(false);
            _latestUpdateInfo = info;
            if (info.HasUpdate)
            {
                BroadcastStateSnapshot();
            }
        }
        catch
        {
            // Quiet background check; never disturb user on offline boot
        }
    }

    private async Task SyncBackButtonHardwareSilentAsync()
    {
        try
        {
            var cfg = await Task.Run(() => _gpdController.ReadConfig(forceRefresh: false)).ConfigureAwait(false);
            if (cfg.Connected)
            {
                SyncInputHubWithGpdConfig(cfg);
            }
        }
        catch
        {
            // Non-GPD systems or HID busy during startup; ignore cleanly
        }
    }

    private void SyncInputHubWithGpdConfig(GpdControllerConfig cfg)
    {
        var assigned = CollectAssignedBackButtonFnCodes(cfg);
        _inputHub.UpdateAssignedBackButtonFnCodes(assigned);
        var (suppressF14, suppressF15) = GpdV2PacketCodec.ComputeGhostPaddleSuppression(cfg);
        // If user explicitly turned on EnableBackButtonHotkeys with no F-key assigned, don't block F14/F15.
        bool manualRawFallback = _settings.EnableBackButtonHotkeys && assigned.Count == 0;
        _inputHub.UpdateFirmwareGhostKeySuppression(
            suppressF14 && !manualRawFallback,
            suppressF15 && !manualRawFallback);
    }

    public async Task AttachWebViewAsync(WebView2 webView, string mode)
    {
        if (webView.CoreWebView2 is null)
        {
            var userDataFolder = Path.Combine(
                HaloDeckPaths.ResolveAppDataRoot(),
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            _sharedEnvTask ??= CoreWebView2Environment.CreateAsync(null, userDataFolder);
            var env = await _sharedEnvTask;
            await webView.EnsureCoreWebView2Async(env);
        }

        var core = webView.CoreWebView2!;
        var webUiDir = Path.Combine(AppContext.BaseDirectory, "WebUI");
        core.SetVirtualHostNameToFolderMapping(
            "app.halodeck.local",
            webUiDir,
            CoreWebView2HostResourceAccessKind.Allow);

        Directory.CreateDirectory(_pluginStore.PluginsRoot);
        core.SetVirtualHostNameToFolderMapping(
            PluginStoreService.PluginVirtualHost,
            _pluginStore.PluginsRoot,
            CoreWebView2HostResourceAccessKind.Allow);

        var steamLibraryCache = SteamLibraryScanner.ResolveSteamLibraryCacheDir();
        if (!string.IsNullOrWhiteSpace(steamLibraryCache) && Directory.Exists(steamLibraryCache))
        {
            core.SetVirtualHostNameToFolderMapping(
                "steamcache.halodeck.local",
                steamLibraryCache,
                CoreWebView2HostResourceAccessKind.Allow);
        }

        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = true;
        core.Settings.IsStatusBarEnabled = false;

        WebView2UiChannel channel;
        bool isNewChannel;
        lock (_webViewChannels)
        {
            isNewChannel = !_webViewChannels.TryGetValue(webView, out var existing);
            channel = existing ?? new WebView2UiChannel(webView, mode, _dispatcher);
            _webViewChannels[webView] = channel;
        }
        if (isNewChannel)
        {
            AttachChannel(channel);
            core.WebMessageReceived += async (_, args) =>
            {
                await HandleChannelMessageAsync(channel, args.WebMessageAsJson);
            };
        }

        core.Navigate($"https://app.halodeck.local/index.html?mode={mode}");
    }

    private GameEntry? ResolveInspectGame()
    {
        if (!string.IsNullOrWhiteSpace(_selectedInspectGameId))
        {
            if (_runningGame is not null &&
                string.Equals(_runningGame.Id, _selectedInspectGameId, StringComparison.OrdinalIgnoreCase))
            {
                return _runningGame;
            }

            var selected = _cachedGames.FirstOrDefault(g =>
                string.Equals(g.Id, _selectedInspectGameId, StringComparison.OrdinalIgnoreCase));
            if (selected is not null)
            {
                return selected;
            }
        }

        return _runningGame ?? _cachedGames.FirstOrDefault();
    }

    public GameEntry? ActiveGameSnapshot => ResolveInspectGame();

    public void RefreshActiveGameForOverlay()
    {
        var current = _runningTracker.Poll(_cachedGames, allowBackgroundScan: true);
        if (current is { IsCurrentlyRunning: true })
        {
            _selectedInspectGameId = current.Id;
        }
        _runningGame = current;
        var target = ResolveInspectGame();
        if (target is not null)
        {
            _libraryService.RefreshInjectionStatus(target);
        }
        BroadcastStateSnapshot();
    }

    public void PollRunningAndAutoInjectTick(bool runAutoInjectPass, bool uiVisible = true, bool osdVisible = false)
    {
        DateTime nowUtc = DateTime.UtcNow;
        if (!IsVerifyOrCaptureCliRun && TdpLockPolicy.IsSleepTimeGap(_lastPollTickUtc, nowUtc))
        {
            NotifySystemPowerResume("PollTimeGap");
        }
        _lastPollTickUtc = nowUtc;

        var updatedRunning = _runningTracker.Poll(_cachedGames, allowBackgroundScan: uiVisible);
        bool changed = !Equals(updatedRunning?.Id, _runningGame?.Id) ||
                       updatedRunning?.IsCurrentlyRunning != _runningGame?.IsCurrentlyRunning ||
                       updatedRunning?.Injection.IsInjected != _runningGame?.Injection.IsInjected;
        if (updatedRunning is { IsCurrentlyRunning: true } &&
            !string.Equals(updatedRunning.Id, _runningGame?.Id, StringComparison.OrdinalIgnoreCase))
        {
            _selectedInspectGameId = updatedRunning.Id;
        }
        _runningGame = updatedRunning;

        var sys = EnrichSystemState(
            _systemControl.GetState(
                targetPid: ResolveTargetRenderPid(),
                uiVisible: uiVisible,
                osdVisible: osdVisible),
            allowWifiHardwareQuery: uiVisible);
        _latestSystemState = sys;

        // Fan heartbeat when daemon is online:
        // - Curve mode: push temperature every >=3.5s or >=2°C delta
        // - Manual mode: sync on startup/mode drift (e.g. after app restart) and refresh temp every >=5s so thermal floor never stays stale
        if (AllyDeckFeatureScope.PowerAndFanControlEnabled && sys.HardwareService.ServiceRunning && sys.HardwareService.EcReady)
        {
            int peakTemp = Math.Max(sys.GpuTempC, sys.CpuTempC);
            if (_settings.FanMode is "curve" or "silent" or "balanced")
            {
                bool modeMismatch = !string.Equals(sys.HardwareService.FanMode, "curve", StringComparison.OrdinalIgnoreCase);
                if (peakTemp > 0 &&
                    (modeMismatch ||
                     (DateTime.UtcNow - _lastFanCurvePushUtc) >= TimeSpan.FromSeconds(3.5) ||
                     Math.Abs(peakTemp - _lastFanCurveTempC) >= 2))
                {
                    var activeCurve = FanCurveEvaluator.ResolveActiveCurve(_settings.FanCurves, _settings.ActiveFanCurveId);
                    _systemControl.HardwareClient.SetFan("curve", _settings.ManualFanPercent, peakTemp, activeCurve.Points);
                    _lastFanCurvePushUtc = DateTime.UtcNow;
                    _lastFanCurveTempC = peakTemp;
                }
            }
            else if (_settings.FanMode == "manual")
            {
                bool modeOrPctMismatch =
                    !string.Equals(sys.HardwareService.FanMode, "manual", StringComparison.OrdinalIgnoreCase) ||
                    sys.HardwareService.ManualFanPercent != _settings.ManualFanPercent;
                if (modeOrPctMismatch || (DateTime.UtcNow - _lastFanCurvePushUtc) >= TimeSpan.FromSeconds(5.0))
                {
                    int safeTemp = peakTemp > 0 ? peakTemp : 48;
                    _systemControl.HardwareClient.SetFan("manual", _settings.ManualFanPercent, safeTemp);
                    _lastFanCurvePushUtc = DateTime.UtcNow;
                    _lastFanCurveTempC = safeTemp;
                }
            }
        }

        // Handle per-game performance profile & AC/Battery power linkage transitions
        ApplyDynamicPowerAutomation(sys, updatedRunning);

        // Ensure hardware SMU TDP lock stays active on startup, after sleep/hibernate resume, and on SMU drift
        // AllyDeck：TDP 交给 Armoury Crate，不再自动锁回 / 重新套用
        if (!IsVerifyOrCaptureCliRun && AllyDeckFeatureScope.PowerAndFanControlEnabled)
        {
            ReconcileHardwareTdpLock(sys, updatedRunning, nowUtc);
        }

        // Notify enabled plugins subscribed to game lifecycle events & reap idle plugin backends
        DispatchPluginGameLifecycleTransitions(updatedRunning);
        if ((DateTime.UtcNow - _lastPluginIdleReapUtc) >= TimeSpan.FromSeconds(30))
        {
            _lastPluginIdleReapUtc = DateTime.UtcNow;
            _pluginHost.ReapIdleWorkers();
        }

        if (uiVisible && nowUtc - _lastLosslessPollUtc >= TimeSpan.FromSeconds(2))
        {
            _lastLosslessPollUtc = nowUtc;
            PublishLosslessStatus();
        }

        if (changed && uiVisible)
        {
            BroadcastStateSnapshot();
        }

        if (runAutoInjectPass && _settings.BackgroundAutoInjectEnabled)
        {
            _ = RunBackgroundAutoInjectAsync();
        }
    }

    private int ResolveTargetRenderPid()
    {
        if (_runningGame is { IsCurrentlyRunning: true, RunningPid: > 0 and var pid })
        {
            return pid;
        }
        return Win32Interop.GetForegroundProcessSnapshot()?.ProcessId ?? 0;
    }

    public SystemControlState PushSystemTelemetryTick()
    {
        var sys = EnrichSystemState(_systemControl.GetState(targetPid: ResolveTargetRenderPid()));
        _latestSystemState = sys;
        BroadcastEvent("systemTelemetry", sys);
        return sys;
    }

    public void BroadcastLatestTelemetry()
    {
        if (_latestSystemState is { } sys)
        {
            BroadcastEvent("systemTelemetry", sys);
        }
    }

    public void CycleOverlayHud()
    {
        _settings.OverlayLevel = (_settings.OverlayLevel + 1) % 5;
        _settingsStore.Save(_settings);
        OverlayHudUpdated?.Invoke();
        BroadcastStateSnapshot();
        BroadcastEvent("toast", new
        {
            kind = "info",
            message = _settings.OverlayLevel == 0
                ? "已关闭游戏内性能悬浮窗 (OSD)"
                : $"性能悬浮窗已切换至 Lv.{_settings.OverlayLevel}"
        });
    }

    public void ToggleGamepadMouseMode()
    {
        _settings.GamepadMouseModeEnabled = !_settings.GamepadMouseModeEnabled;
        _settingsStore.Save(_settings);
        _inputHub.GamepadMouseModeEnabled = _settings.GamepadMouseModeEnabled;
        BroadcastStateSnapshot();
        BroadcastEvent("toast", new
        {
            kind = "info",
            message = _settings.GamepadMouseModeEnabled
                ? "已开启手柄桌面鼠标模式（左摇杆移动 · A左键 · B右键 · 右摇杆滚轮）"
                : "已关闭手柄桌面鼠标模式"
        });
    }

    private void ApplyDynamicPowerAutomation(SystemControlState sys, GameEntry? running)
    {
        string? runningId = running is { IsCurrentlyRunning: true } ? running.Id : null;

        // 1. Per-Game Profile switch
        if (!string.Equals(runningId, _appliedProfileGameId, StringComparison.OrdinalIgnoreCase))
        {
            if (_appliedProfileGameId is not null && runningId is null)
            {
                // Exiting game: restore pre-game Hz (preserving DRR if it was active) and global/power-linked TDP
                bool restoreDyn = _preProfileDynamicRefreshRate ?? false;
                if (_preProfileRefreshRateHz is { } restoreHz &&
                    (sys.RefreshRateHz != restoreHz || sys.IsDynamicRefreshRate != restoreDyn))
                {
                    try { _systemControl.SetRefreshRate(restoreHz, restoreDyn); } catch { }
                }
                _preProfileRefreshRateHz = null;
                _preProfileDynamicRefreshRate = null;
                _appliedProfileGameId = null;

                int fallbackWatts = _settings.PowerLinkageEnabled
                    ? (sys.IsAcOnline ? _settings.AcTdpWatts : _settings.BatteryTdpWatts)
                    : _settings.CurrentTdpWatts;
                if (AllyDeckFeatureScope.PowerAndFanControlEnabled && sys.HardwareService.ServiceRunning)
                {
                    var fallbackTarget = TdpLockPolicy.ComputeStageLimits(
                        fallbackWatts,
                        _settings.FlatPowerLock,
                        _settings.UnlockThreeStagePower,
                        _settings.SlowPptWatts,
                        _settings.FastPptWatts);
                    var (okFallback, _, _) = _systemControl.HardwareClient.SetTdp(
                        fallbackTarget.StapmWatts,
                        fallbackTarget.SlowWatts,
                        fallbackTarget.FastWatts);
                    if (okFallback)
                    {
                        _tdpReconciler.RecordApplied(DateTime.UtcNow, fallbackTarget);
                    }
                }
                SyncGyroEffectiveProfile(null);
            }
            else if (runningId is not null &&
                     _settings.PerGameProfiles.TryGetValue(runningId, out var prof) &&
                     prof.Enabled)
            {
                _preProfileRefreshRateHz ??= sys.RefreshRateHz;
                _preProfileDynamicRefreshRate ??= sys.IsDynamicRefreshRate;
                _appliedProfileGameId = runningId;
                if (prof.RefreshRateHz == -1 && sys.DynamicRefreshSupported && !sys.IsDynamicRefreshRate)
                {
                    try { _systemControl.SetRefreshRate(sys.DynamicCeilingHz > 0 ? sys.DynamicCeilingHz : 120, true); } catch { }
                }
                else if (prof.RefreshRateHz > 0 && (sys.RefreshRateHz != prof.RefreshRateHz || sys.IsDynamicRefreshRate))
                {
                    try { _systemControl.SetRefreshRate(prof.RefreshRateHz, false); } catch { }
                }
                if (AllyDeckFeatureScope.PowerAndFanControlEnabled && sys.HardwareService.ServiceRunning && prof.TdpWatts is >= 8 and <= 120)
                {
                    var profTarget = TdpLockPolicy.ComputeStageLimits(
                        prof.TdpWatts,
                        _settings.FlatPowerLock,
                        unlockThreeStagePower: false,
                        prof.TdpWatts,
                        prof.TdpWatts);
                    var (okProf, _, _) = _systemControl.HardwareClient.SetTdp(
                        profTarget.StapmWatts,
                        profTarget.SlowWatts,
                        profTarget.FastWatts);
                    if (okProf)
                    {
                        _tdpReconciler.RecordApplied(DateTime.UtcNow, profTarget);
                    }
                }
                SyncGyroEffectiveProfile(running);
                string hzTag = prof.RefreshRateHz == -1 ? " · 动态Hz" : (prof.RefreshRateHz > 0 ? $" · {prof.RefreshRateHz}Hz" : "");
                string gyroTag = string.IsNullOrEmpty(prof.GyroModeOverride) ? "" : $" · 陀螺仪:{prof.GyroModeOverride}";
                BroadcastEvent("toast", new
                {
                    kind = "info",
                    message = AllyDeckFeatureScope.PowerAndFanControlEnabled
                        ? $"已应用《{running!.Title}》专属档：{prof.TdpWatts}W{hzTag}{gyroTag}"
                        : $"已应用《{running!.Title}》专属档{hzTag}{gyroTag}"
                });
            }
            else
            {
                _appliedProfileGameId = runningId;
                SyncGyroEffectiveProfile(running);
            }
        }

        if (!AllyDeckFeatureScope.PowerAndFanControlEnabled)
        {
            // AllyDeck：插拔电自动切换 TDP 交给 Armoury Crate
            return;
        }

        // 2. AC/Battery Power Linkage when not overridden by an active per-game TDP profile.
        // Require 2 consecutive polls (~1.6s) on an AC/Battery flip so transient USB-C PD renegotiation
        // blips during Modern Standby wake never spuriously overwrite the user's manual TDP.
        if (_lastObservedAcOnline is null)
        {
            _lastObservedAcOnline = sys.IsAcOnline;
            _pendingAcOnline = null;
            _pendingAcConfirmCount = 0;

            bool hasActiveGameTdp = _appliedProfileGameId is not null &&
                                    _settings.PerGameProfiles.TryGetValue(_appliedProfileGameId, out var gpInit) &&
                                    gpInit.Enabled;
            int? startupTargetWatts = TdpLockPolicy.ResolveStartupPowerLinkageWatts(_settings, sys.IsAcOnline, hasActiveGameTdp);
            bool stateChanged = _settings.LastAcOnlineState != sys.IsAcOnline;
            _settings.LastAcOnlineState = sys.IsAcOnline;

            if (startupTargetWatts.HasValue && startupTargetWatts.Value != _settings.CurrentTdpWatts)
            {
                int targetWatts = startupTargetWatts.Value;
                _settings.CurrentTdpWatts = targetWatts;
                _settingsStore.Save(_settings);
                if (sys.HardwareService.ServiceRunning)
                {
                    var linkTarget = TdpLockPolicy.ComputeStageLimits(
                        targetWatts,
                        _settings.FlatPowerLock,
                        _settings.UnlockThreeStagePower,
                        _settings.SlowPptWatts,
                        _settings.FastPptWatts);
                    var (okLink, _, _) = _systemControl.HardwareClient.SetTdp(
                        linkTarget.StapmWatts,
                        linkTarget.SlowWatts,
                        linkTarget.FastWatts);
                    if (okLink)
                    {
                        _tdpReconciler.RecordApplied(DateTime.UtcNow, linkTarget);
                    }
                }
                BroadcastEvent("toast", new
                {
                    kind = "info",
                    message = sys.IsAcOnline
                        ? $"开机检测到外接电源 · TDP 已自动切至 {targetWatts}W"
                        : $"开机检测到电池模式 · TDP 已自动切至 {targetWatts}W"
                });
                BroadcastStateSnapshot();
            }
            else if (stateChanged)
            {
                _settingsStore.Save(_settings);
            }
        }
        else if (_lastObservedAcOnline == sys.IsAcOnline)
        {
            _pendingAcOnline = null;
            _pendingAcConfirmCount = 0;
        }
        else
        {
            if (_pendingAcOnline == sys.IsAcOnline)
            {
                _pendingAcConfirmCount++;
            }
            else
            {
                _pendingAcOnline = sys.IsAcOnline;
                _pendingAcConfirmCount = 1;
            }

            if (_pendingAcConfirmCount >= 2)
            {
                _lastObservedAcOnline = sys.IsAcOnline;
                _pendingAcOnline = null;
                _pendingAcConfirmCount = 0;

                bool hasActiveGameTdp = _appliedProfileGameId is not null &&
                                        _settings.PerGameProfiles.TryGetValue(_appliedProfileGameId, out var gp) &&
                                        gp.Enabled;
                bool acStateChanged = _settings.LastAcOnlineState != sys.IsAcOnline;
                _settings.LastAcOnlineState = sys.IsAcOnline;

                if (_settings.PowerLinkageEnabled && !hasActiveGameTdp)
                {
                    int targetWatts = sys.IsAcOnline ? _settings.AcTdpWatts : _settings.BatteryTdpWatts;
                    _settings.CurrentTdpWatts = targetWatts;
                    _settingsStore.Save(_settings);
                    if (sys.HardwareService.ServiceRunning)
                    {
                        var linkTarget = TdpLockPolicy.ComputeStageLimits(
                            targetWatts,
                            _settings.FlatPowerLock,
                            _settings.UnlockThreeStagePower,
                            _settings.SlowPptWatts,
                            _settings.FastPptWatts);
                        var (okLink, _, _) = _systemControl.HardwareClient.SetTdp(
                            linkTarget.StapmWatts,
                            linkTarget.SlowWatts,
                            linkTarget.FastWatts);
                        if (okLink)
                        {
                            _tdpReconciler.RecordApplied(DateTime.UtcNow, linkTarget);
                        }
                    }
                    BroadcastEvent("toast", new
                    {
                        kind = "info",
                        message = sys.IsAcOnline
                            ? $"已切换至外接电源模式 · TDP 自动调至 {targetWatts}W"
                            : $"已切换至电池续航模式 · TDP 自动调至 {targetWatts}W"
                    });
                    BroadcastStateSnapshot();
                }
                else if (acStateChanged)
                {
                    _settingsStore.Save(_settings);
                }
            }
        }
    }

    private void ReconcileHardwareTdpLock(SystemControlState sys, GameEntry? running, DateTime nowUtc)
    {
        if (!(sys.HardwareService.ServiceRunning && sys.HardwareService.SmuReady))
        {
            _wasHardwareServiceReady = false;
            return;
        }

        if (!_wasHardwareServiceReady)
        {
            _wasHardwareServiceReady = true;
            _tdpReconciler.RequestInitialSync();
        }

        var target = TdpLockPolicy.ResolveEffectiveTarget(_settings, running, sys.IsAcOnline);
        bool daemonUnlocked = sys.HardwareService.DaemonVersion >= 5 && !sys.HardwareService.TdpLockActive;
        var decision = _tdpReconciler.Evaluate(
            nowUtc,
            target,
            sys.HardwareService.HwStapmLimitWatts,
            sys.HardwareService.HwSlowLimitWatts,
            sys.HardwareService.HwFastLimitWatts,
            forceSyncRequired: daemonUnlocked);
        if (!decision.ShouldApply)
        {
            return;
        }

        if (!_tdpFastGate.Wait(0))
        {
            return;
        }

        try
        {
            target = TdpLockPolicy.ResolveEffectiveTarget(_settings, _runningGame, sys.IsAcOnline);

            var (ok, _, nextHw) = _systemControl.HardwareClient.SetTdp(
                target.StapmWatts,
                target.SlowWatts,
                target.FastWatts);
            if (!ok)
            {
                return;
            }

            _tdpReconciler.RecordApplied(
                nowUtc,
                target,
                decision.Reason,
                sys.HardwareService.HwStapmLimitWatts,
                sys.HardwareService.HwSlowLimitWatts,
                sys.HardwareService.HwFastLimitWatts);

            sys.HardwareService.AppliedTdpWatts = nextHw.AppliedTdpWatts;
            sys.HardwareService.AppliedSlowWatts = nextHw.AppliedSlowWatts;
            sys.HardwareService.AppliedFastWatts = nextHw.AppliedFastWatts;
            sys.HardwareService.TdpLockActive = nextHw.TdpLockActive;
            sys.HardwareService.HwStapmLimitWatts = nextHw.HwStapmLimitWatts ?? nextHw.AppliedTdpWatts;
            sys.HardwareService.HwSlowLimitWatts = nextHw.HwSlowLimitWatts ?? nextHw.AppliedSlowWatts;
            sys.HardwareService.HwFastLimitWatts = nextHw.HwFastLimitWatts ?? nextHw.AppliedFastWatts;
            OverlayHudUpdated?.Invoke();
        }
        finally
        {
            _tdpFastGate.Release();
        }
    }

    public async Task SendInsertKeyToGameAsync()
    {
        ushort vk = 0x2D; // VK_INSERT
        var running = _runningGame;
        if (running is not null && !string.IsNullOrWhiteSpace(running.TargetRenderDirectory))
        {
            var iniPath = Path.Combine(running.TargetRenderDirectory, "OptiScaler.ini");
            if (File.Exists(iniPath))
            {
                var ini = IniDocument.Load(iniPath);
                var shortcut = ini.Get("Menu", "ShortcutKey");
                if (!string.IsNullOrWhiteSpace(shortcut) &&
                    !string.Equals(shortcut, "auto", StringComparison.OrdinalIgnoreCase))
                {
                    var trimmed = shortcut.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                        ? shortcut[2..]
                        : shortcut;
                    if (ushort.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
                    {
                        vk = parsed;
                    }
                }
            }
        }

        bool selfElevated = Win32Interop.IsCurrentProcessElevated();
        nint fgHwnd = Win32Interop.GetForegroundWindow();
        bool fgBlockedByUipi = !selfElevated && Win32Interop.IsWindowProcessElevated(fgHwnd);

        await Win32Interop.SendKeyHoldAsync(vk, _settings.InsertHoldDurationMs).ConfigureAwait(false);
        if (fgBlockedByUipi)
        {
            BroadcastEvent("toast", new
            {
                kind = "warn",
                message = $"前台游戏以管理员权限运行，Windows 安全隔离会拦截发送 (0x{vk:X2})；请在「手柄与设置」开启「以管理员权限运行」后重试（注意：联机反作弊游戏请勿注入 OptiScaler）"
            });
        }
        else
        {
            BroadcastEvent("toast", new { kind = "info", message = $"已向当前前台发送呼出键 (0x{vk:X2})" });
        }
    }

    public async Task<bool> SendFgToggleKeyToGameAsync()
    {
        ushort vk = 0x23; // VK_END (OptiScaler default FGShortcutKey)
        var running = _runningGame;
        if (running is not null && !string.IsNullOrWhiteSpace(running.TargetRenderDirectory))
        {
            var iniPath = Path.Combine(running.TargetRenderDirectory, "OptiScaler.ini");
            if (File.Exists(iniPath))
            {
                var ini = IniDocument.Load(iniPath);
                var shortcut = ini.Get("Menu", "FGShortcutKey")?.Trim();
                if (!string.IsNullOrWhiteSpace(shortcut) &&
                    !string.Equals(shortcut, "auto", StringComparison.OrdinalIgnoreCase))
                {
                    if (shortcut == "-1")
                    {
                        BroadcastEvent("toast", new { kind = "warn", message = "当前游戏 OptiScaler.ini 已将 FGShortcutKey 设为 -1（禁用），请改为 auto 或 0x23" });
                        return false;
                    }

                    if (shortcut.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    {
                        if (ushort.TryParse(shortcut[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedHex) && parsedHex > 0)
                        {
                            vk = parsedHex;
                        }
                    }
                    else if (ushort.TryParse(shortcut, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedDec) && parsedDec > 0)
                    {
                        vk = parsedDec;
                    }
                }
            }
        }

        bool selfElevated = Win32Interop.IsCurrentProcessElevated();
        nint fgHwnd = Win32Interop.GetForegroundWindow();
        bool fgBlockedByUipi = !selfElevated && Win32Interop.IsWindowProcessElevated(fgHwnd);

        await Win32Interop.SendKeyHoldAsync(vk, _settings.InsertHoldDurationMs).ConfigureAwait(false);
        if (fgBlockedByUipi)
        {
            BroadcastEvent("toast", new
            {
                kind = "warn",
                message = $"前台游戏以管理员权限运行，Windows 安全隔离会拦截插帧快捷键 (0x{vk:X2})；请在「手柄与设置」开启「以管理员权限运行」后重试"
            });
        }
        else
        {
            BroadcastEvent("toast", new { kind = "info", message = $"已实时切换游戏内帧生成状态 (0x{vk:X2})" });
        }

        return true;
    }

    /// <summary>所有已连接的前端通道（主控台、旧 QAM、Game Bar 小组件）。</summary>
    public UiChannelHub Channels => _channels;

    /// <summary>接入一个非 WPF 的前端通道（例如 Game Bar 小组件）。</summary>
    public void AttachChannel(IUiChannel channel)
    {
        channel.Closed += (_, _) => _inputHub.CancelRecordGamepadCombo(channel);
        _channels.Register(channel);
    }

    public void DetachChannel(IUiChannel channel)
    {
        lock (_gameBarNavigationGate)
        {
            if (ReferenceEquals(channel, _gameBarNavigationChannel))
            {
                _gameBarNavigationChannel = null;
                _inputHub.SetGameBarNavigationState(false, 0);
                BridgeLog.Write("game bar: source=Local handshakeGranted=False reason=ChannelClosed");
            }
        }
        _inputHub.CancelRecordGamepadCombo(channel);
        _channels.Unregister(channel);
    }

    private WebView2UiChannel? FindWebViewChannel(string target)
        => _channels.Snapshot().OfType<WebView2UiChannel>().FirstOrDefault(channel => channel.Kind == target);

    internal void CancelGamepadComboRecordingForWebView(string target)
    {
        if (FindWebViewChannel(target) is { } channel) _inputHub.CancelRecordGamepadCombo(channel, notify: true);
    }

    private void PublishGamepadAction(string action, string target, long gameBarRouteId)
    {
        if (target == "gamebar")
        {
            PublishGameBarAction(action, gameBarRouteId);
            return;
        }
        if (_inputHub.ActiveGamepadTarget != target)
        {
            BridgeLog.Write("game bar: gamepadAction dropped reason=TargetChanged");
            return;
        }
        var data = new { action, target };
        if (target == "console")
        {
            var message = JsonSerializer.Serialize(new { type = "event", eventName = "gamepadAction", data }, JsonOptions);
            FindWebViewChannel(target)?.PostJson(message, () => _inputHub.ActiveGamepadTarget == "console");
            return;
        }

        BroadcastEvent("gamepadAction", data);
    }

    private readonly object _gameBarNavigationGate = new();
    private GameBarUiChannel? _gameBarNavigationChannel;
    private long _gameBarRouteId;
    private long _gameBarActionSequence;

    internal bool SetGameBarWidgetState(GameBarUiChannel channel, long sequence,
        bool visible, bool active, bool overlayOpen, bool requestNavigation)
    {
        lock (_gameBarNavigationGate)
        {
            if (!channel.IsOpen || !channel.Navigation.Update(sequence, ++_gameBarRouteId, active && requestNavigation))
                return false;

            _gameBarNavigationChannel = channel;
            channel.IsVisible = visible;
            channel.NavigationActive = active;
            _inputHub.SetGameBarNavigationState(overlayOpen, active ? channel.Navigation.RouteId : 0);
            RefreshGameBarNavigation(channel);
        }
        if (!active) _inputHub.CancelRecordGamepadCombo(channel);
        return true;
    }

    internal void DeclineGameBarNavigation(GameBarUiChannel channel, long sequence)
    {
        lock (_gameBarNavigationGate)
        {
            if (ReferenceEquals(channel, _gameBarNavigationChannel) && channel.Navigation.Decline(sequence))
                RefreshGameBarNavigation(channel);
        }
    }

    internal void ExpireGameBarWidgetVisibility(GameBarUiChannel channel)
    {
        lock (_gameBarNavigationGate)
        {
            if (!ReferenceEquals(channel, _gameBarNavigationChannel)) return;
            _gameBarNavigationChannel = null;
            channel.NavigationActive = false;
            channel.Navigation.ApplyDecision(null);
            _inputHub.SetGameBarNavigationState(false, 0);
        }
        _inputHub.CancelRecordGamepadCombo(channel);
    }

    // Observation of the widget (for focus and global chords) is independent of
    // whether the current AppService channel has agreed to deliver actions.
    private void RefreshGameBarNavigation(GameBarUiChannel channel)
    {
        var session = channel.Navigation;
        var decision = session.Decide(_inputHub.ConnectedControllerCount > 0,
            _inputHub.GetGamepadTarget(out long routeId) == "gamebar" && routeId == session.RouteId);
        if (decision == session.LastDecision) return;

        bool granted = decision == GameBarNavigationReason.Granted;
        var message = JsonSerializer.Serialize(new
        {
            __allydeck = "navigationState", sequence = session.WidgetSequence, granted
        }, JsonOptions);
        try
        {
            channel.PostJson(message);
            session.ApplyDecision(decision);
            BridgeLog.Write($"game bar: source={(granted ? "Central" : "Local")} handshakeGranted={granted} reason={decision}");
        }
        catch (InvalidOperationException)
        {
            session.ApplyDecision(null);
            BridgeLog.Write("game bar: source=Local handshakeGranted=False reason=ChannelClosed");
        }
    }

    private void PublishGameBarAction(string action, long sampledRouteId)
    {
        lock (_gameBarNavigationGate)
        {
            var channel = _gameBarNavigationChannel;
            if (!CanDeliverGameBarAction(channel, sampledRouteId) || channel is null) return;

            long grantVersion = channel.Navigation.GrantVersion;
            try
            {
                channel.PostNavigationAction(JsonSerializer.Serialize(new
                {
                    __allydeck = "gamepadAction",
                    sequence = channel.Navigation.WidgetSequence,
                    actionSequence = ++_gameBarActionSequence,
                    action
                }, JsonOptions), () =>
                {
                    lock (_gameBarNavigationGate) return CanDeliverGameBarAction(channel, sampledRouteId, grantVersion);
                });
            }
            catch (InvalidOperationException)
            {
                BridgeLog.Write("game bar: gamepadAction dropped reason=ChannelClosed");
            }
        }
    }

    private bool CanDeliverGameBarAction(GameBarUiChannel? channel, long sampledRouteId, long? grantVersion = null)
    {
        var reason = channel is null ? GameBarNavigationReason.NoChannel :
            !channel.IsOpen ? GameBarNavigationReason.ChannelClosed :
            !ReferenceEquals(channel, _gameBarNavigationChannel) ? GameBarNavigationReason.ScopeChanged :
            channel.Navigation.CheckDelivery(sampledRouteId, _inputHub.GetGamepadTarget(out long routeId) == "gamebar" &&
                routeId == sampledRouteId, grantVersion);
        if (reason == GameBarNavigationReason.Granted) return true;
        BridgeLog.Write($"game bar: gamepadAction dropped reason={reason}");
        return false;
    }

    /// <summary>只给指定通道推一份最新快照（小组件重新连上 / 重新可见时用）。</summary>
    public void PushSnapshotTo(IUiChannel channel)
    {
        try
        {
            var payload = JsonSerializer.Serialize(new { type = "event", eventName = "stateChanged", data = BuildSnapshot() }, JsonOptions);
            _channels.Reply(channel, payload);
        }
        catch (Exception ex)
        {
            BridgeLog.Write($"push snapshot to {channel.Id} failed: {ex.Message}");
        }
    }

    /// <summary>
    /// 处理任意通道发来的 RPC 请求 {id, method, payload}。回复只发回 <paramref name="sender"/>，
    /// 方法分发表与改造前完全相同。
    /// </summary>
    public async Task HandleChannelMessageAsync(IUiChannel sender, string json)
    {
        string? requestId = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            requestId = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
            var method = root.TryGetProperty("method", out var mProp) ? mProp.GetString() : null;
            var payload = root.TryGetProperty("payload", out var pProp) ? pProp : default;

            if (string.IsNullOrWhiteSpace(method))
            {
                return;
            }

            object? result = method switch
            {
                "getSnapshot" => BuildSnapshot(),
                "scanGames" => await ScanGamesAsync(),
                "selectRunningFallback" => SelectRunningFallback(payload),
                "injectGame" => await InjectGameAsync(payload, restartRunning: false),
                "injectAndRestartGame" => await InjectGameAsync(payload, restartRunning: true),
                "restoreGame" => await RestoreGameAsync(payload),
                "launchGame" => LaunchGame(payload),
                "openFolder" => OpenFolder(payload),
                "addCustomGameByBrowse" => await AddCustomGameByBrowseAsync(payload),
                "addCustomGamePath" => AddCustomGamePath(payload),
                "removeCustomGame" => RemoveCustomGame(payload),
                "readGameConfigAndLog" => ReadGameConfigAndLog(payload),
                "refreshComponents" => await _componentManager.RefreshCatalogAsync(_settings.PluginDownloadMirrorPrefix),
                "installComponent" => await InstallComponentAsync(payload),
                "importComponentFile" => await ImportComponentFileAsync(payload),
                "importCustomExtension" => await ImportCustomExtensionAsync(),
                "toggleCustomExtension" => ToggleCustomExtension(payload),
                "deleteCustomExtension" => DeleteCustomExtension(payload),
                "saveSettings" => SaveSettings(payload),
                "setPowerAndFanControl" => await SetPowerAndFanControlAsync(payload),
                "beginRecordGamepadCombo" => BeginRecordGamepadCombo(sender, payload),
                "cancelRecordGamepadCombo" => CancelRecordGamepadCombo(sender, payload),
                "beginRecordBackButton" => InvokeBeginRecordBackButton(),
                "cancelRecordBackButton" => InvokeCancelRecordBackButton(),
                "beginLearnQamKey" => BeginLearnQamKey(),
                "cancelLearnQamKey" => CancelLearnQamKey(),
                "runMenuKeyDiagnostic" => await RunMenuKeyDiagnosticAsync(payload),
                "sendInsertKey" => await TriggerInsertFromUiAsync(),
                "toggleLiveFg" => await TriggerFgToggleFromUiAsync(),
                "hideQam" => InvokeUiAction(() => RequestHideQam?.Invoke()),
                "toggleQam" => InvokeUiAction(() => RequestToggleQam?.Invoke()),
                "showConsole" => await ShowConsoleAndNavigateAsync(sender, payload),
                "armouryCrate" => await ArmouryCrateAsync(sender, payload),
                "toggleFullscreen" => InvokeUiAction(() => RequestToggleFullscreen?.Invoke()),
                "minimizeToTray" => InvokeUiAction(() => RequestMinimizeToTray?.Invoke()),
                "runAutoInjectNow" => await RunBackgroundAutoInjectAsync(),
                "expandPagefile" => await ExpandPagefileAsync(),
                "enableWindowedVrr" => EnableWindowedVrr(),
                "getSystemControl" => RefreshAndCacheSystemState(),
                "setRefreshRate" => ApplyRefreshRate(payload),
                "setResolution" => ApplyResolution(payload),
                "setBrightness" => await SetBrightnessFastAsync(payload),
                "setVolume" => await SetVolumeFastAsync(payload),
                "setMute" => BroadcastSystemState(_systemControl.SetMute(payload.GetProperty("muted").GetBoolean())),
                "setCpuBoost" => AllyDeckFeatureScope.PowerAndFanControlEnabled
                    ? BroadcastSystemState(_systemControl.SetCpuBoostMode(payload.GetProperty("mode").GetString() ?? "aggressive"))
                    : PowerManagedExternallyResult(),
                "setCpuMaxFreq" => AllyDeckFeatureScope.PowerAndFanControlEnabled ? SetCpuMaxFreq(payload) : PowerManagedExternallyResult(),
                "setTdp" => AllyDeckFeatureScope.PowerAndFanControlEnabled ? await SetTdpAsync(payload) : PowerManagedExternallyResult(),
                "savePowerConfig" => AllyDeckFeatureScope.PowerAndFanControlEnabled ? SavePowerConfig(payload) : PowerManagedExternallyResult(),
                "setPowerLinkage" => AllyDeckFeatureScope.PowerAndFanControlEnabled ? SetPowerLinkage(payload) : PowerManagedExternallyResult(),
                "setFanMode" => AllyDeckFeatureScope.PowerAndFanControlEnabled ? SetFanMode(payload) : PowerManagedExternallyResult(),
                "saveFanCurves" => AllyDeckFeatureScope.PowerAndFanControlEnabled ? SaveFanCurves(payload) : PowerManagedExternallyResult(),
                "openSettingsJson" => OpenSettingsJson(),
                "reloadSettingsJson" => await ReloadSettingsJsonAsync(),
                "setOverlayHud" => await SetOverlayHudAsync(payload),
                "ensureRtssReady" => await EnsureRtssReadyAsync(),
                "setRtssFpsLimit" => await SetRtssFpsLimitAsync(payload),
                "saveCustomQuickActions" => SaveCustomQuickActions(payload),
                "pickCustomActionFile" => await PickCustomActionFileAsync(),
                "launchCustomAction" => await LaunchCustomActionAsync(payload),
                "setGamepadMouseMode" => SetGamepadMouseMode(payload),
                "updateGyroSettings" => UpdateGyroSettings(payload),
                "calibrateGyro" => await CalibrateGyroAsync().ConfigureAwait(false),
                "getGyroLiveReading" => _gyroService.GetLiveReading(),
                "beginRecordGyroTrigger" => BeginRecordGyroTrigger(),
                "cancelRecordGyroTrigger" => CancelRecordGyroTrigger(),
                "installHardwareService" => await InstallHardwareServiceAsync(),
                "toggleGpdService" => await ToggleGpdServiceAsync(payload),
                "runToolboxAction" => await RunToolboxActionAsync(payload),
                "getGpdController" => await ReadGpdControllerAsync(payload),
                "saveGpdController" => await SaveGpdControllerAsync(payload),
                "saveGamePerfProfile" => SaveGamePerfProfile(payload),
                "setSteadyEco" => AllyDeckFeatureScope.SteadyEcoEnabled ? await SetSteadyEcoAsync(payload) : PowerManagedExternallyResult(),
                "toggleOfflineWifi" => await ToggleOfflineWifiAsync(payload),
                "setUiTheme" => SetUiTheme(payload),
                "setUiLayout" => SetUiLayout(payload),
                "setUiLanguage" => SetUiLanguage(payload),
                "startWindowDrag" => InvokeUiAction(() => RequestStartWindowDrag?.Invoke()),
                "openPawnIoDownload" => OpenPawnIoDownloadPage(),
                "relaunchAsAdmin" => RelaunchAsAdmin(payload),
                "listPlugins" => ListPluginsWithStatus(),
                "installPluginZip" => await InstallPluginZipAsync(payload),
                "installPluginFolder" => await InstallPluginFolderAsync(payload),
                "setPluginEnabled" => SetPluginEnabled(payload),
                "uninstallPlugin" => UninstallPlugin(payload),
                "openPluginsFolder" => OpenPluginsFolder(),
                "openPluginDirectory" => OpenPluginDirectory(payload),
                "restartPluginBackend" => RestartPluginBackend(payload),
                "getPluginLogs" => GetPluginLogs(payload),
                "fetchPluginStore" => await FetchPluginStoreAsync(),
                "installPluginFromUrl" => await InstallPluginFromUrlAsync(payload),
                "updateAllPlugins" => await UpdateAllPluginsAsync(),
                "addPluginStoreUrl" => AddPluginStoreUrl(payload),
                "removePluginStoreUrl" => RemovePluginStoreUrl(payload),
                "setCommunityPluginIndex" => SetCommunityPluginIndex(payload),
                "updatePluginPreferences" => UpdatePluginPreferences(payload),
                "setDownloadMirror" => SetDownloadMirror(payload),
                "getDiagnosticReport" => BuildDiagnosticReport(),
                "runHardwareCompatProbe" => await RunHardwareCompatProbeAsync(),
                "openLogsDirectory" => OpenLogsDirectory(),
                "openUserDataDirectory" => OpenUserDataDirectory(),
                "openComponentsDirectory" => OpenComponentsDirectory(),
                "openExternalUrl" => OpenExternalUrl(payload),
                "checkAppUpdate" => await CheckAppUpdateAsync(payload),
                "downloadAndApplyAppUpdate" => await DownloadAndApplyAppUpdateAsync(payload),
                "pluginHostApi" => await DispatchPluginHostApiAsync(payload),
                "msGetDisplays" => await Task.Run(() => _multiScreen.GetDisplays()),
                "msGetWindows" => await Task.Run(() => MsGetWindows(sender, requestId, payload)),
                "msGetForeground" => await Task.Run(() => _multiScreen.GetForeground()),
                "msMoveWindow" => await MsMoveWindowAsync(sender, payload),
                "msFlashWindow" => await MsFlashWindowAsync(payload),
                "msGetRules" => await Task.Run(() => _multiScreen.GetRules()),
                "msSaveRule" => await MsSaveRuleAsync(payload),
                "msDeleteRule" => await MsDeleteRuleAsync(payload),
                "msSetTopologyExtend" => await Task.Run(() => _multiScreen.SetTopologyExtend()),
                "runLosslessProbe" => await RunLosslessProbeAsync(sender, payload),
                "lsGetStatus" => await Task.Run(() => LosslessSummarySafe(MsReadBool(payload, "refresh", false))),
                "lsToggle" => await LsToggleAsync(sender, payload),
                _ => throw new InvalidOperationException($"未知命令: {method}")
            };

            if (!string.IsNullOrWhiteSpace(requestId))
            {
                ReplyToSender(sender, requestId, ok: true, result: result, error: null);
            }
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrWhiteSpace(requestId))
            {
                ReplyToSender(sender, requestId, ok: false, result: null, error: ex.Message);
            }
        }
    }

    private DeviceCapabilityProfile DetectCurrentDeviceProfile(SystemControlState sysState)
    {
        return DeviceProfileDetector.Detect(
            manufacturer: _systemControl.DmiManufacturer,
            productName: _systemControl.DmiProductName,
            baseboardProduct: _systemControl.DmiBaseboardProduct,
            gpuName: string.IsNullOrWhiteSpace(sysState.GpuName) ? _systemControl.GpuAdapterName : sysState.GpuName,
            gpdV2Connected: _gpdController.CachedConfig?.Connected ?? false,
            ecReady: sysState.HardwareService.EcReady);
    }

    private object BuildSnapshot()
    {
        var activeGame = ResolveInspectGame();
        var sysState = EnrichSystemState(_systemControl.GetState(targetPid: ResolveTargetRenderPid()));
        _latestSystemState = sysState;
        var profile = DetectCurrentDeviceProfile(sysState);
        return new
        {
            runningGame = _runningGame,
            activeInspectGame = activeGame,
            games = _cachedGames,
            presets = PresetCatalog.GetPresets(),
            components = _componentManager.GetComponents(),
            customExtensions = _componentManager.GetCustomExtensions(_settings.DisabledCustomDlls),
            settings = _settings,
            systemLanguage = CultureInfo.CurrentUICulture.Name,
            effectiveLanguage = EffectiveLanguage,
            settingsFilePath = _settingsStore.SettingsFilePath,
            userDataDirectory = HaloDeckPaths.ResolveAppDataRoot(),
            logDirectory = HaloDeckPaths.ResolveLogsDirectory(),
            componentsDirectory = _componentManager.ComponentsRoot,
            dedicatedVramMb = DxgiVramDetector.TryDetectDedicatedVramMb(),
            proxyOptions = InjectionEngine.SupportedProxyNames,
            connectedControllers = _inputHub.ConnectedControllerCount,
            isElevated = Win32Interop.IsCurrentProcessElevated(),
            appVersion = CurrentAppVersion,
            latestUpdate = _latestUpdateInfo,
            isPackaged = PackageIdentity.IsPackaged,
            powerControlEnabled = AllyDeckFeatureScope.PowerAndFanControlEnabled,
            multiScreen = MsSummarySafe(),
            lossless = LosslessSummarySafe(),
            steadyEcoEnabled = AllyDeckFeatureScope.SteadyEcoEnabled,
            selfUpdateSupported = _appUpdater.SelfUpdateSupported,
            memoryHealth = Win32Interop.GetSystemMemoryHealth(),
            vrrWindowedEnabled = IsWindowedVrrEnabled(),
            systemControl = sysState,
            frozenGames = _toolbox.GetFrozenGames(),
            gpdController = _gpdController.CachedConfig,
            gyroStatus = _gyroService.GetStatus(),
            plugins = ListPluginsWithStatus(),
            activePluginTheme = _pluginStore.GetActiveThemeOverride(),
            windowBackdrop = CurrentWindowBackdrop.ToString(),
            win11BackdropSupported = Win32Interop.IsWin11BackdropSupported(),
            hardwareProfile = new
            {
                deviceName = $"HaloDeck · {profile.DisplayModel}",
                displayModel = profile.DisplayModel,
                shortGpuName = profile.ShortGpuName,
                headerSubtitle = profile.HeaderSubtitle,
                dmiBoard = profile.DmiBoard,
                dmiManufacturer = profile.DmiManufacturer,
                dmiProductName = profile.DmiProductName,
                gpuName = profile.FullGpuName,
                isGpdWin5 = profile.IsGpdWin5,
                supportsGpdBackKeys = profile.SupportsGpdBackKeys,
                supportsEcFan = profile.SupportsEcFan,
                compatModeLabel = profile.CompatModeLabel,
                recommendedArch = profile.IsGpdWin5 ? "AMD Strix Halo · RDNA 3.5" : $"AMD · {profile.ShortGpuName}",
                menuKeyHint = profile.SupportsGpdBackKeys
                    ? "L4/R4 可写 F13(侧栏) / F14(OSD) / Insert(插件)"
                    : "可在「手柄与按键」一键学习本机侧栏快捷键"
            }
        };
    }

    private static bool IsWindowedVrrEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences", writable: false);
            var raw = key?.GetValue("DirectXUserGlobalSettings") as string;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            return raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(token => string.Equals(token, "VRROptimizeEnable=1", StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    private object EnableWindowedVrr()
    {
        const string subKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
        using var key = Registry.CurrentUser.CreateSubKey(subKey, writable: true)
            ?? throw new InvalidOperationException("无法打开 DirectX 图形首选项注册表项。");

        var existingRaw = key.GetValue("DirectXUserGlobalSettings") as string ?? string.Empty;
        var preserved = existingRaw
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t =>
                !t.StartsWith("VRROptimizeEnable=", StringComparison.OrdinalIgnoreCase) &&
                !t.StartsWith("SwapEffectUpgradeEnable=", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var tokens = new List<string>
        {
            "VRROptimizeEnable=1",
            "SwapEffectUpgradeEnable=1"
        };
        tokens.AddRange(preserved);

        var updatedValue = string.Join(";", tokens) + ";";
        key.SetValue("DirectXUserGlobalSettings", updatedValue, RegistryValueKind.String);
        BroadcastStateSnapshot();

        return new
        {
            ok = true,
            vrrWindowedEnabled = true,
            message = "已开启 Win11 窗口化可变刷新率 (VRR) 与翻转模型优化，重开游戏生效。"
        };
    }

    private async Task<object> ExpandPagefileAsync()
    {
        try
        {
            if (Win32Interop.IsCurrentProcessElevated())
            {
                PagefileRegistry.Configure();
            }
            else
            {
                string exePath = Environment.ProcessPath
                    ?? throw new InvalidOperationException("无法定位当前 AllyDeck 程序");
                ForegroundGuard.RequireAllowed("WebUiBridge.ExpandPagefileAsync");
                using var process = Process.Start(new ProcessStartInfo(exePath)
                {
                    Arguments = PagefileRegistry.Command,
                    UseShellExecute = true,
                    Verb = "runas"
                }) ?? throw new InvalidOperationException("无法启动管理员分页文件配置进程");

                await process.WaitForExitAsync().ConfigureAwait(false);
                if (process.ExitCode != 0)
                    throw new InvalidOperationException($"写入系统分页文件注册表失败（退出码 {process.ExitCode}）。");
            }

            return new
            {
                ok = true,
                rebootRequired = true,
                message = "已将系统虚拟内存扩容为 24–40 GB，请重启掌机后生效。",
                memoryHealth = HaloDeck.App.Native.Win32Interop.GetSystemMemoryHealth()
            };
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("用户已取消管理员授权，系统虚拟内存设置未更改。");
        }
    }

    private async Task<object> ScanGamesAsync()
    {
        _cachedGames = await _libraryService.ScanAllAsync(_settings.ExcludedGameIds).ConfigureAwait(false);
        _runningGame = _runningTracker.Poll(_cachedGames);
        SyncGyroEffectiveProfile(_runningGame);
        if (!IsVerifyOrCaptureCliRun)
        {
            _ = Task.Run(() => _gyroService.InitializeProbe());
        }
        BroadcastStateSnapshot();
        return _cachedGames;
    }

    private object? SelectRunningFallback(JsonElement payload)
    {
        var gameId = payload.GetProperty("gameId").GetString();
        var game = _cachedGames.FirstOrDefault(g => string.Equals(g.Id, gameId, StringComparison.OrdinalIgnoreCase));
        if (game is not null)
        {
            _selectedInspectGameId = game.Id;
            _libraryService.RefreshInjectionStatus(game);
            BroadcastStateSnapshot();
            return game;
        }
        return ResolveInspectGame();
    }

    private async Task<InjectionResult> InjectGameAsync(JsonElement payload, bool restartRunning)
    {
        var gameId = payload.GetProperty("gameId").GetString() ?? "";
        var presetId = payload.TryGetProperty("presetId", out var p) ? p.GetString() ?? _settings.DefaultPresetId : _settings.DefaultPresetId;
        var allowAntiCheat = payload.TryGetProperty("allowAntiCheatOverride", out var ac) && ac.GetBoolean();

        OptiScalerConfig config;
        if (payload.TryGetProperty("config", out var cfgElem) && cfgElem.ValueKind == JsonValueKind.Object)
        {
            config = JsonSerializer.Deserialize<OptiScalerConfig>(cfgElem.GetRawText(), JsonOptions)
                     ?? PresetCatalog.GetById(presetId).Config;
        }
        else
        {
            config = PresetCatalog.GetById(presetId).Config;
        }

        var game = FindGameById(gameId)
                   ?? throw new InvalidOperationException("找不到目标游戏记录。");

        var result = restartRunning
            ? await _runningTracker.InjectAndRestartAsync(
                game,
                config,
                _settings.ActiveOptiScalerSlot,
                presetId,
                _settings.DisabledCustomDlls,
                allowAntiCheat).ConfigureAwait(false)
            : await _injectionEngine.InjectAsync(
                game,
                config,
                _settings.ActiveOptiScalerSlot,
                presetId,
                _settings.DisabledCustomDlls,
                allowAntiCheat).ConfigureAwait(false);

        _libraryService.RefreshInjectionStatus(game);
        if (_runningGame?.Id == game.Id)
        {
            _libraryService.RefreshInjectionStatus(_runningGame);
        }

        BroadcastStateSnapshot();
        return result;
    }

    private async Task<InjectionResult> RestoreGameAsync(JsonElement payload)
    {
        var gameId = payload.GetProperty("gameId").GetString() ?? "";
        var game = FindGameById(gameId)
                   ?? throw new InvalidOperationException("找不到目标游戏记录。");

        var result = await _injectionEngine.RestoreCleanAsync(game).ConfigureAwait(false);
        _libraryService.RefreshInjectionStatus(game);
        if (_runningGame?.Id == game.Id)
        {
            _libraryService.RefreshInjectionStatus(_runningGame);
        }

        BroadcastStateSnapshot();
        return result;
    }

    private object LaunchGame(JsonElement payload)
    {
        var gameId = payload.GetProperty("gameId").GetString() ?? "";
        var game = FindGameById(gameId) ?? throw new InvalidOperationException("找不到游戏。");

        if (!string.IsNullOrWhiteSpace(game.LaunchUri))
        {
            ForegroundGuard.RequireAllowed("WebUiBridge.LaunchGame");
            Process.Start(new ProcessStartInfo { FileName = game.LaunchUri, UseShellExecute = true });
        }
        else if (!string.IsNullOrWhiteSpace(game.MainExecutablePath) && File.Exists(game.MainExecutablePath))
        {
            ForegroundGuard.RequireAllowed("WebUiBridge.LaunchGame");
            Process.Start(new ProcessStartInfo
            {
                FileName = game.MainExecutablePath,
                WorkingDirectory = Path.GetDirectoryName(game.MainExecutablePath),
                UseShellExecute = true
            });
        }
        else
        {
            throw new InvalidOperationException("没有可用的启动 URI 或可执行文件路径。");
        }
        return new { launched = true };
    }

    private object OpenFolder(JsonElement payload)
    {
        var path = payload.GetProperty("path").GetString();
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
        {
            ForegroundGuard.RequireAllowed("WebUiBridge.OpenFolder");
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{path}\"", UseShellExecute = true });
        }
        return new { opened = true };
    }

    private async Task<object?> AddCustomGameByBrowseAsync(JsonElement payload)
    {
        var pickFolder = payload.TryGetProperty("pickFolder", out var pf) && pf.GetBoolean();
        string? selectedPath = null;

        await _dispatcher.InvokeAsync(() =>
        {
            if (pickFolder)
            {
                using var dialog = new System.Windows.Forms.FolderBrowserDialog
                {
                    Description = "选择游戏安装根目录"
                };
                ForegroundGuard.RequireAllowed("WebUiBridge.AddCustomGameByBrowseAsync.ShowDialog");
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    selectedPath = dialog.SelectedPath;
                }
            }
            else
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "选择游戏主程序 (.exe)",
                    Filter = "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*"
                };
                ForegroundGuard.RequireAllowed("WebUiBridge.AddCustomGameByBrowseAsync.ShowDialog");
                if (dlg.ShowDialog() == true)
                {
                    selectedPath = dlg.FileName;
                }
            }
        });

        if (string.IsNullOrWhiteSpace(selectedPath))
        {
            return null;
        }

        var entry = _libraryService.AddCustomGame(selectedPath);
        await ScanGamesAsync().ConfigureAwait(false);
        return entry;
    }

    private object AddCustomGamePath(JsonElement payload)
    {
        var path = payload.GetProperty("path").GetString() ?? "";
        var title = payload.TryGetProperty("title", out var t) ? t.GetString() : null;
        var entry = _libraryService.AddCustomGame(path, title);
        _cachedGames = _libraryService.ScanAllAsync(_settings.ExcludedGameIds).GetAwaiter().GetResult();
        BroadcastStateSnapshot();
        return entry;
    }

    private object RemoveCustomGame(JsonElement payload)
    {
        var gameId = payload.GetProperty("gameId").GetString() ?? "";
        _libraryService.RemoveCustomGame(gameId);
        _cachedGames = _libraryService.ScanAllAsync(_settings.ExcludedGameIds).GetAwaiter().GetResult();
        BroadcastStateSnapshot();
        return new { removed = true };
    }

    private object ReadGameConfigAndLog(JsonElement payload)
    {
        var gameId = payload.GetProperty("gameId").GetString() ?? "";
        var game = FindGameById(gameId) ?? throw new InvalidOperationException("未找到游戏");

        var manifest = _injectionEngine.ReadManifest(game.TargetRenderDirectory);
        var logSnippet = InjectionEngine.ReadOptiScalerLogSnippet(game.TargetRenderDirectory, 45);
        var iniPath = Path.Combine(game.TargetRenderDirectory, "OptiScaler.ini");
        string? iniContent = File.Exists(iniPath) ? File.ReadAllText(iniPath) : null;

        return new
        {
            manifest,
            logSnippet,
            iniExists = iniContent is not null,
            iniPreview = iniContent is not null && iniContent.Length > 4000 ? iniContent[..4000] : iniContent
        };
    }

    private async Task<ComponentInfo> InstallComponentAsync(JsonElement payload)
    {
        var slotStr = payload.GetProperty("slot").GetString() ?? "";
        if (!Enum.TryParse<ComponentSlot>(slotStr, out var slot))
        {
            throw new ArgumentException($"未知组件槽位: {slotStr}");
        }

        string mirrorPrefix = _settings.PluginDownloadMirrorPrefix;
        return await Task.Run(async () =>
        {
            var progress = new ThrottledProgress(pct =>
            {
                BroadcastEvent("componentProgress", new { slot = slot.ToString(), percent = Math.Round(pct, 1) });
            });

            var info = await _componentManager.InstallOrUpdateAsync(slot, progress, mirrorPrefix).ConfigureAwait(false);
            BroadcastStateSnapshot();
            return info;
        }).ConfigureAwait(false);
    }

    private async Task<ComponentInfo?> ImportComponentFileAsync(JsonElement payload)
    {
        var slotStr = payload.GetProperty("slot").GetString() ?? "";
        if (!Enum.TryParse<ComponentSlot>(slotStr, out var slot))
        {
            throw new ArgumentException($"未知组件槽位: {slotStr}");
        }

        string? file = null;
        await _dispatcher.InvokeAsync(() =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = $"导入 {slot} 离线包或二进制文件",
                Filter = "组件压缩包或二进制 (*.7z;*.zip;*.dll;*.asi)|*.7z;*.zip;*.dll;*.asi|所有文件 (*.*)|*.*"
            };
            ForegroundGuard.RequireAllowed("WebUiBridge.ImportComponentFileAsync.ShowDialog");
            if (dlg.ShowDialog() == true)
            {
                file = dlg.FileName;
            }
        });

        if (string.IsNullOrWhiteSpace(file))
        {
            return null;
        }

        var info = _componentManager.ImportLocalPackage(slot, file);
        BroadcastStateSnapshot();
        return info;
    }

    private async Task<CustomExtensionFile?> ImportCustomExtensionAsync()
    {
        string? file = null;
        await _dispatcher.InvokeAsync(() =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "导入附加扩展文件 (如 FSR 4 DLL / dlssg-to-fsr3 / 自定义 ASI)",
                Filter = "DLL / ASI / INI (*.dll;*.asi;*.ini)|*.dll;*.asi;*.ini|所有文件 (*.*)|*.*"
            };
            ForegroundGuard.RequireAllowed("WebUiBridge.ImportCustomExtensionAsync.ShowDialog");
            if (dlg.ShowDialog() == true)
            {
                file = dlg.FileName;
            }
        });

        if (string.IsNullOrWhiteSpace(file))
        {
            return null;
        }

        var item = _componentManager.ImportCustomExtensionFile(file);
        BroadcastStateSnapshot();
        return item;
    }

    private object ToggleCustomExtension(JsonElement payload)
    {
        var fileName = payload.GetProperty("fileName").GetString() ?? "";
        var enabled = payload.GetProperty("enabled").GetBoolean();

        _settings.DisabledCustomDlls.RemoveAll(f => string.Equals(f, fileName, StringComparison.OrdinalIgnoreCase));
        if (!enabled)
        {
            _settings.DisabledCustomDlls.Add(fileName);
        }
        _settingsStore.Save(_settings);
        BroadcastStateSnapshot();
        return new { ok = true };
    }

    private object DeleteCustomExtension(JsonElement payload)
    {
        var fileName = payload.GetProperty("fileName").GetString() ?? "";
        _componentManager.DeleteCustomExtensionFile(fileName);
        _settings.DisabledCustomDlls.RemoveAll(f => string.Equals(f, fileName, StringComparison.OrdinalIgnoreCase));
        _settingsStore.Save(_settings);
        BroadcastStateSnapshot();
        return new { ok = true };
    }

    private AppSettings SaveSettings(JsonElement payload)
    {
        var updated = JsonSerializer.Deserialize<AppSettings>(payload.GetRawText(), JsonOptions)
                      ?? throw new ArgumentException("无效的设置格式");

        GamepadChordArbiter.ValidateChanges(_settings, updated);
        bool backHotkeyToggledOn = updated.EnableBackButtonHotkeys && !_settings.EnableBackButtonHotkeys;
        bool startupChanged = updated.LaunchAtWindowsStartup != _settings.LaunchAtWindowsStartup ||
                              updated.RunAsAdministrator != _settings.RunAsAdministrator;
        string prevEffectiveLanguage = EffectiveLanguage;
        updated.UiLanguage = UiLanguageResolver.NormalizeUiLanguage(updated.UiLanguage);
        // “由 AllyDeck 管理功耗与风扇”只通过 setPowerAndFanControl 切换（带确认和运行时同步），通用保存不改它
        updated.EnablePowerAndFanControl = _settings.EnablePowerAndFanControl;
        _settings = updated;
        _settings.BackButtonHotkeysSchemaVersion = 1;
        _settings.GuideMenuButtonSchemaVersion = 1;
        _settingsStore.Save(_settings);
        string nextEffectiveLanguage = EffectiveLanguage;
        if (!string.Equals(prevEffectiveLanguage, nextEffectiveLanguage, StringComparison.OrdinalIgnoreCase))
        {
            LanguageChanged?.Invoke(nextEffectiveLanguage);
        }
        if (backHotkeyToggledOn && CollectAssignedBackButtonFnCodes(_gpdController.CachedConfig).Count == 0)
        {
            // User explicitly enabled F13-F16 hotkey takeover via UI switch
            _inputHub.UpdateAssignedBackButtonFnCodes(null);
            _inputHub.UpdateFirmwareGhostKeySuppression(false, false);
        }
        else if (_gpdController.CachedConfig is { Connected: true } cachedGpd)
        {
            SyncInputHubWithGpdConfig(cachedGpd);
        }
        _inputHub.UpdateSettings(_settings);
        SyncGyroEffectiveProfile(_runningGame);

        if (!_settings.MuteGameGamepadInOverlay && _xinputIsolator.HasMutedProcesses)
        {
            _xinputIsolator.RestoreAll();
        }

        if (startupChanged)
        {
            ApplyWindowsStartup(_settings.LaunchAtWindowsStartup, _settings.RunAsAdministrator);
        }

        BroadcastStateSnapshot();
        return _settings;
    }

    private object RelaunchAsAdmin(JsonElement payload)
    {
        bool persistFlag = !payload.TryGetProperty("persist", out var pp) || pp.GetBoolean();
        if (Win32Interop.IsCurrentProcessElevated())
        {
            if (persistFlag && !_settings.RunAsAdministrator)
            {
                _settings.RunAsAdministrator = true;
                _settingsStore.Save(_settings);
                if (_settings.LaunchAtWindowsStartup)
                {
                    ApplyWindowsStartup(enabled: true, runAsAdmin: true);
                }
                BroadcastStateSnapshot();
            }
            return new { ok = true, alreadyElevated = true, message = "HaloDeck 当前已处于管理员权限模式" };
        }

        string? exePath = PackageIdentity.ResolveSelfLaunchPath(Environment.ProcessPath);
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            throw new InvalidOperationException("无法定位当前 HaloDeck 可执行文件路径。");
        }

        if (persistFlag)
        {
            _settings.RunAsAdministrator = true;
            _settingsStore.Save(_settings);
            BroadcastStateSnapshot();
        }

        try
        {
            ForegroundGuard.RequireAllowed("WebUiBridge.RelaunchAsAdmin");
            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"--relaunch-wait-pid {Environment.ProcessId} --no-auto-elevate",
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? Environment.CurrentDirectory,
                UseShellExecute = true,
                Verb = "runas"
            });
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new { ok = false, cancelled = true, message = "已取消管理员提权授权，保持普通权限运行" };
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(120).ConfigureAwait(false);
            RequestExitForRelaunch?.Invoke();
        });

        return new { ok = true, relaunching = true, message = "正在以管理员权限重启 HaloDeck..." };
    }

    private static object OpenPawnIoDownloadPage()
    {
        const string url = "https://pawnio.eu/";
        ForegroundGuard.RequireAllowed("WebUiBridge.OpenPawnIoDownloadPage");
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        return new { ok = true, url };
    }

    private object BeginRecordGamepadCombo(IUiChannel sender, JsonElement payload)
    {
        string? id = MsReadString(payload, "recordingId");
        if (!Guid.TryParse(id, out _) || !sender.IsOpen || sender.Kind != _inputHub.ActiveGamepadTarget ||
            (sender is GameBarUiChannel widget && !widget.NavigationActive))
            throw new InvalidOperationException("当前页面不可录制手柄组合键");

        bool started = _inputHub.BeginRecordGamepadCombo(sender, id!, buttons =>
        {
            var message = JsonSerializer.Serialize(new
            {
                type = "event",
                eventName = "gamepadComboRecorded",
                data = new { recordingId = id, buttons }
            }, JsonOptions);
            _channels.Reply(sender, message);
        });
        if (!started) throw new InvalidOperationException("另一页面正在录制手柄组合键");
        return new { ok = true };
    }

    private object CancelRecordGamepadCombo(IUiChannel sender, JsonElement payload)
    {
        _inputHub.CancelRecordGamepadCombo(sender, MsReadString(payload, "recordingId"));
        return new { ok = true };
    }

    private object InvokeBeginRecordBackButton()
    {
        _inputHub.BeginRecordBackButtonGamepad();
        return new { recording = true };
    }

    private object InvokeCancelRecordBackButton()
    {
        _inputHub.CancelRecordBackButtonGamepad();
        return new { recording = false };
    }

    private void ScheduleSaveSettings(int delayMs = 350)
    {
        CancellationTokenSource nextCts;
        lock (_saveLock)
        {
            _saveCts?.Cancel();
            _saveCts?.Dispose();
            nextCts = new CancellationTokenSource();
            _saveCts = nextCts;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delayMs, nextCts.Token).ConfigureAwait(false);
                lock (_saveLock)
                {
                    if (!ReferenceEquals(_saveCts, nextCts)) return;
                    _settingsStore.Save(_settings);
                    _saveCts = null;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
                // Best-effort debounced persistence
            }
        });
    }

    private void FlushPendingSettingsSave()
    {
        lock (_saveLock)
        {
            if (_saveCts is null) return;
            _saveCts.Cancel();
            _saveCts.Dispose();
            _saveCts = null;
            _settingsStore.Save(_settings);
        }
    }

    private async Task HideQamAndWaitForGameFocusAsync()
    {
        if (RequestHideQamAsync is { } hideAsync)
        {
            await _dispatcher.InvokeAsync(hideAsync).Task.Unwrap().ConfigureAwait(false);
        }
        else
        {
            await _dispatcher.InvokeAsync(() => RequestHideQam?.Invoke());
            await Task.Delay(120).ConfigureAwait(false);
        }

        // Wait until foreground window actually returns from HaloDeck to the game window,
        // then let Win32 focus/key-release messages settle so OptiInput doesn't double-toggle on poll + WM_KEYUP.
        uint selfPid = (uint)Environment.ProcessId;
        var deadline = DateTime.UtcNow.AddMilliseconds(350);
        while (DateTime.UtcNow < deadline)
        {
            nint fg = Win32Interop.GetForegroundWindow();
            if (fg != 0)
            {
                Win32Interop.GetWindowThreadProcessId(fg, out uint fgPid);
                if (fgPid != 0 && fgPid != selfPid)
                {
                    break;
                }
            }
            await Task.Delay(15).ConfigureAwait(false);
        }

        await Task.Delay(80).ConfigureAwait(false);
    }

    private async Task<object> TriggerInsertFromUiAsync()
    {
        await HideQamAndWaitForGameFocusAsync().ConfigureAwait(false);
        await SendInsertKeyToGameAsync().ConfigureAwait(false);
        return new { sent = true };
    }

    private async Task<object> TriggerFgToggleFromUiAsync()
    {
        await HideQamAndWaitForGameFocusAsync().ConfigureAwait(false);
        var sent = await SendFgToggleKeyToGameAsync().ConfigureAwait(false);
        return new { sent };
    }

    private async Task<object> RunBackgroundAutoInjectAsync()
    {
        var events = await _backgroundAutoInjector.RunPassAsync(_cachedGames, _settings).ConfigureAwait(false);
        if (events.Count > 0)
        {
            foreach (var game in _cachedGames)
            {
                _libraryService.RefreshInjectionStatus(game);
            }
            BroadcastStateSnapshot();
        }
        return events;
    }

    private async Task RefreshComponentsCatalogSilentAsync()
    {
        try
        {
            await _componentManager.RefreshCatalogAsync(_settings.PluginDownloadMirrorPrefix).ConfigureAwait(false);
            BroadcastStateSnapshot();
        }
        catch
        {
            // Offline tolerance
        }
    }

    private GameEntry? FindGameById(string gameId)
    {
        if (_runningGame is not null && string.Equals(_runningGame.Id, gameId, StringComparison.OrdinalIgnoreCase))
        {
            return _runningGame;
        }
        return _cachedGames.FirstOrDefault(g => string.Equals(g.Id, gameId, StringComparison.OrdinalIgnoreCase));
    }

    private object InvokeUiAction(Action action)
    {
        _dispatcher.Invoke(action);
        return new { ok = true };
    }

    private async Task<object> ShowConsoleAndNavigateAsync(IUiChannel sender, JsonElement payload)
    {
        string? targetTab = payload.ValueKind == JsonValueKind.Object &&
                            payload.TryGetProperty("tab", out var tp) &&
                            tp.ValueKind == JsonValueKind.String
            ? tp.GetString()
            : null;
        string? targetSubTab = payload.ValueKind == JsonValueKind.Object &&
                               payload.TryGetProperty("subtab", out var sp) &&
                               sp.ValueKind == JsonValueKind.String
            ? sp.GetString()
            : null;

        var showConsole = RequestShowConsole;
        if (!sender.IsOpen || showConsole is null || !await showConsole(sender as GameBarUiChannel))
            throw new InvalidOperationException("无法打开主控台，请先收起 Game Bar 后再试。");

        if (!string.IsNullOrWhiteSpace(targetTab))
        {
            BroadcastEvent("navigateConsoleTab", new
            {
                tab = targetTab,
                subtab = targetSubTab
            });
        }
        return new { ok = true };
    }

    private SystemControlState ApplyRefreshRate(JsonElement payload)
    {
        bool dynamic = payload.TryGetProperty("dynamic", out var dynProp) &&
                       dynProp.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                       dynProp.GetBoolean();
        int hz = payload.TryGetProperty("hz", out var hzProp) && hzProp.ValueKind == JsonValueKind.Number
            ? hzProp.GetInt32()
            : 120;
        var updated = _systemControl.SetRefreshRate(hz, dynamic);
        _latestSystemState = updated;
        _dispatcher.InvokeAsync(() => RequestRepositionQam?.Invoke());
        BroadcastStateSnapshot();
        return updated;
    }

    private SystemControlState ApplyResolution(JsonElement payload)
    {
        int width;
        int height;
        if (payload.TryGetProperty("resolution", out var resProp) &&
            resProp.GetString() is { } resStr &&
            resStr.Split('x', 'X') is { Length: 2 } parts &&
            int.TryParse(parts[0], out width) &&
            int.TryParse(parts[1], out height))
        {
            // Parsed from "WxH"
        }
        else
        {
            width = payload.GetProperty("width").GetInt32();
            height = payload.GetProperty("height").GetInt32();
        }

        var updated = _systemControl.SetResolution(width, height);
        _dispatcher.InvokeAsync(() => RequestRepositionQam?.Invoke());
        BroadcastStateSnapshot();
        return updated;
    }

    private SystemControlState BroadcastSystemState(SystemControlState updated)
    {
        EnrichSystemState(updated);
        _latestSystemState = updated;
        BroadcastEvent("systemTelemetry", updated);
        return updated;
    }

    private SystemControlState RefreshAndCacheSystemState()
    {
        var st = EnrichSystemState(_systemControl.GetState(includeHardwareRefresh: true));
        _latestSystemState = st;
        return st;
    }

    private SystemControlState EnrichSystemState(SystemControlState state, bool allowWifiHardwareQuery = true)
    {
        state.SteadyEcoActive = _steadyEcoActive;
        state.IsolatedProcessCount = _steadyEcoIsolator.IsolatedCount;
        var (wifiSupported, wifiOff) = _toolbox.GetWifiRadioStatus(forceRefresh: false, allowHardwareQuery: allowWifiHardwareQuery);
        state.WifiRadioSupported = wifiSupported;
        state.WifiRadioOff = wifiOff;
        state.RtssInstalled = _rtssClient.IsRtssInstalled();
        state.RtssRunning = _rtssClient.IsRtssRunning();
        state.RtssFpsLimit = state.RtssInstalled ? _rtssClient.GetGlobalFramerateLimit() : _settings.RtssFpsLimit;
        state.ActiveOverlayBackend = ActiveOverlayBackend;
        return state;
    }

    private async Task<object> SetSteadyEcoAsync(JsonElement payload)
    {
        if (payload.TryGetProperty("mode", out var mProp) && mProp.ValueKind == JsonValueKind.String)
        {
            string rawMode = (mProp.GetString() ?? "off").Trim().ToLowerInvariant();
            _settings.SteadyEcoMode = rawMode is "auto" or "always" ? rawMode : "off";
        }

        if (payload.TryGetProperty("cpuEnabled", out var cpuProp) && cpuProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            _settings.SteadyEcoCpuEnabled = cpuProp.GetBoolean();
        }

        if (payload.TryGetProperty("backgroundEnabled", out var bgProp) && bgProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            _settings.SteadyEcoBackgroundEnabled = bgProp.GetBoolean();
        }

        if (payload.TryGetProperty("peripheralEnabled", out var perProp) && perProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            _settings.SteadyEcoPeripheralEnabled = perProp.GetBoolean();
        }

        if (payload.TryGetProperty("cpuEpp", out var eppProp) && eppProp.ValueKind == JsonValueKind.Number)
        {
            _settings.SteadyEcoCpuEpp = Math.Clamp(eppProp.GetInt32(), 50, 90);
        }

        _settingsStore.Save(_settings);

        await Task.Run(() => UpdateSteadyEcoAutomation(_runningGame, allowAutoToast: false, forceImmediate: true)).ConfigureAwait(false);
        _systemControl.InvalidatePowerSchemeCache();

        var sys = EnrichSystemState(_systemControl.GetState(targetPid: ResolveTargetRenderPid()));
        _latestSystemState = sys;
        BroadcastStateSnapshot();

        string statusMsg = _settings.SteadyEcoMode switch
        {
            "always" => _steadyEcoActive
                ? $"已常驻启用稳帧净空模式（净空 {_steadyEcoIsolator.IsolatedCount} 个后台进程 · EPP {_settings.SteadyEcoCpuEpp}）"
                : "稳帧净空已设为常驻（请至少勾选一项子优化）",
            "auto" => _steadyEcoActive
                ? $"稳帧净空已随当前游戏生效（净空 {_steadyEcoIsolator.IsolatedCount} 个后台进程）"
                : "已开启「随游戏自动」：检测到游戏启动自动稳帧降耗，退游自动还原",
            _ => "已关闭稳帧净空模式，系统电源与后台调度已全部还原默认"
        };

        return new
        {
            ok = true,
            settings = _settings,
            systemControl = sys,
            steadyEcoActive = _steadyEcoActive,
            isolatedProcessCount = _steadyEcoIsolator.IsolatedCount,
            message = statusMsg
        };
    }

    private object SetUiTheme(JsonElement payload)
    {
        string raw = payload.TryGetProperty("theme", out var tp) ? (tp.GetString() ?? "aurora") : "aurora";
        string normalized = UiThemeCatalog.Normalize(raw);
        _settings.UiTheme = normalized;
        if (payload.TryGetProperty("layout", out var lp) && lp.ValueKind == JsonValueKind.String)
        {
            _settings.UiLayout = string.Equals(lp.GetString()?.Trim(), "cockpit", StringComparison.OrdinalIgnoreCase) ? "cockpit" : "bento";
        }
        _settingsStore.Save(_settings);
        NotifyWindowBackdropChanged();
        BroadcastStateSnapshot();
        return new
        {
            ok = true,
            theme = normalized,
            layout = _settings.UiLayout,
            windowBackdrop = CurrentWindowBackdrop.ToString()
        };
    }

    private object SetUiLayout(JsonElement payload)
    {
        string raw = payload.TryGetProperty("layout", out var lp) ? (lp.GetString() ?? "bento") : "bento";
        string normalized = string.Equals(raw.Trim(), "cockpit", StringComparison.OrdinalIgnoreCase) ? "cockpit" : "bento";
        _settings.UiLayout = normalized;
        _settingsStore.Save(_settings);
        BroadcastStateSnapshot();
        return new { ok = true, layout = normalized };
    }

    private object SetUiLanguage(JsonElement payload)
    {
        string raw = payload.TryGetProperty("language", out var lp)
            ? (lp.GetString() ?? UiLanguageResolver.Auto)
            : (payload.TryGetProperty("uiLanguage", out var ulp) ? (ulp.GetString() ?? UiLanguageResolver.Auto) : UiLanguageResolver.Auto);
        string prevEffective = EffectiveLanguage;
        string normalized = UiLanguageResolver.NormalizeUiLanguage(raw);
        _settings.UiLanguage = normalized;
        _settingsStore.Save(_settings);
        string nextEffective = EffectiveLanguage;
        if (!string.Equals(prevEffective, nextEffective, StringComparison.OrdinalIgnoreCase))
        {
            LanguageChanged?.Invoke(nextEffective);
        }
        BroadcastStateSnapshot();
        return new { ok = true, uiLanguage = normalized, effectiveLanguage = nextEffective };
    }

    private async Task<object> ToggleOfflineWifiAsync(JsonElement payload)
    {
        bool? targetOff = payload.ValueKind == JsonValueKind.Object &&
                          payload.TryGetProperty("radioOff", out var ro) &&
                          ro.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? ro.GetBoolean()
            : null;

        string msg = await Task.Run(() => _toolbox.ToggleOfflineWifi(targetOff)).ConfigureAwait(false);
        var (supported, isOff) = _toolbox.GetWifiRadioStatus(forceRefresh: true);
        var sys = EnrichSystemState(_systemControl.GetState(targetPid: ResolveTargetRenderPid()));
        _latestSystemState = sys;
        BroadcastStateSnapshot();
        return new
        {
            ok = true,
            wifiSupported = supported,
            wifiRadioOff = isOff,
            message = msg,
            systemControl = sys
        };
    }

    private void UpdateSteadyEcoAutomation(GameEntry? running, bool allowAutoToast, bool forceImmediate = false)
    {
        if (!AllyDeckFeatureScope.SteadyEcoEnabled)
        {
            return;
        }
        lock (_steadyEcoLock)
        {
            string mode = (_settings.SteadyEcoMode ?? "off").Trim().ToLowerInvariant();
            bool anySubEnabled = _settings.SteadyEcoCpuEnabled ||
                                 _settings.SteadyEcoBackgroundEnabled ||
                                 _settings.SteadyEcoPeripheralEnabled;

            bool gameRunningNow = running is { IsCurrentlyRunning: true };
            if (gameRunningNow)
            {
                _lastSteadyGameSeenUtc = DateTime.UtcNow;
            }

            bool wantActive = false;
            if (anySubEnabled)
            {
                if (mode == "always")
                {
                    wantActive = true;
                }
                else if (mode == "auto")
                {
                    if (gameRunningNow)
                    {
                        wantActive = true;
                    }
                    else if (!forceImmediate &&
                             _steadyEcoActive &&
                             (DateTime.UtcNow - _lastSteadyGameSeenUtc) < TimeSpan.FromSeconds(3.2))
                    {
                        // 3.2s debounce prevents rapid rollback/re-apply during launcher-to-engine handoffs
                        wantActive = true;
                    }
                }
            }

            if (!wantActive)
            {
                if (_steadyEcoActive || _powerOptimizer.IsApplied || _steadyEcoIsolator.IsolatedCount > 0)
                {
                    bool wasActive = _steadyEcoActive;
                    _steadyEcoIsolator.RestoreAll();
                    _powerOptimizer.Restore();
                    _systemControl.InvalidatePowerSchemeCache();
                    _steadyEcoActive = false;
                    _lastAppliedSteadyPowerOpts = null;
                    _lastSteadyIsolatedGamePid = 0;

                    if (wasActive && allowAutoToast && mode == "auto")
                    {
                        BroadcastEvent("toast", new
                        {
                            kind = "info",
                            message = "已退出游戏 · 稳帧净空已自动还原系统默认策略"
                        });
                    }
                }
                return;
            }

            var topo = CpuTopologyInspector.GetCurrent();
            bool isOnlineAntiCheat = gameRunningNow &&
                                     running?.AntiCheat is { RiskLevel: not AntiCheatRiskLevel.None };

            var powerOpts = new SteadyEcoPowerOptions(
                EnableCpuCoreEco: _settings.SteadyEcoCpuEnabled,
                EnablePeripheralEco: _settings.SteadyEcoPeripheralEnabled,
                CpuEppIndex: Math.Clamp(_settings.SteadyEcoCpuEpp, 50, 90),
                TopologyKind: topo.Kind,
                IsOnlineAntiCheatGame: isOnlineAntiCheat);

            bool newlyActivated = !_steadyEcoActive;
            if (newlyActivated || forceImmediate || !Equals(powerOpts, _lastAppliedSteadyPowerOpts))
            {
                _powerOptimizer.Apply(powerOpts);
                _systemControl.InvalidatePowerSchemeCache();
                _lastAppliedSteadyPowerOpts = powerOpts;
            }

            int activePid = gameRunningNow ? (running?.RunningPid ?? 0) : 0;
            if (_settings.SteadyEcoBackgroundEnabled && !IsVerifyOrCaptureCliRun)
            {
                // Run background isolation once on activation or game PID switch (never rescan Process.GetProcesses() periodically mid-game)
                bool duePass = newlyActivated ||
                               forceImmediate ||
                               (activePid > 0 && activePid != _lastSteadyIsolatedGamePid);
                if (duePass)
                {
                    _steadyEcoIsolator.ApplyPass(
                        topo.BackgroundCpuSetIds,
                        activePid,
                        running?.InstallDirectory,
                        running?.TargetRenderDirectory);
                    _lastBackgroundIsolatePassUtc = DateTime.UtcNow;
                    _lastSteadyIsolatedGamePid = activePid;
                }
            }
            else if (!_settings.SteadyEcoBackgroundEnabled && _steadyEcoIsolator.IsolatedCount > 0)
            {
                _steadyEcoIsolator.RestoreAll();
            }

            _steadyEcoActive = true;

            if (newlyActivated && allowAutoToast && mode == "auto" && gameRunningNow)
            {
                BroadcastEvent("toast", new
                {
                    kind = "info",
                    message = $"已随《{running!.Title}》开启稳帧省电 · CPU EPP 与净空隔离生效"
                });
            }
        }
    }

    private sealed class VerifyMemoryPowerBackend : IPowerSchemeBackend
    {
        private readonly Guid _scheme = new("381b4222-f694-41f0-9685-ff5bb260df2e");
        private readonly Dictionary<(Guid, Guid), (uint Ac, uint Dc)> _values = new();
        private Guid _overlay = new("ded574b5-45a0-4f42-8737-46345c09c238");

        public Guid GetActiveScheme() => _scheme;

        public bool TryReadAcDcValues(Guid scheme, Guid subGroup, Guid setting, out uint acValue, out uint dcValue)
        {
            if (_values.TryGetValue((subGroup, setting), out var pair))
            {
                acValue = pair.Ac;
                dcValue = pair.Dc;
                return true;
            }
            acValue = 50u;
            dcValue = 50u;
            return true;
        }

        public bool TryWriteAcDcValues(Guid scheme, Guid subGroup, Guid setting, uint acValue, uint dcValue)
        {
            _values[(subGroup, setting)] = (acValue, dcValue);
            return true;
        }

        public bool ActivateScheme(Guid scheme) => true;

        public bool TryGetOverlayScheme(out Guid overlayScheme)
        {
            overlayScheme = _overlay;
            return true;
        }

        public bool TrySetOverlayScheme(Guid overlayScheme)
        {
            _overlay = overlayScheme;
            return true;
        }
    }

    private object SetCpuMaxFreq(JsonElement payload)
    {
        int mhz = payload.GetProperty("mhz").GetInt32();
        int normalized = mhz <= 0 ? 0 : Math.Clamp(mhz, 1600, 5500);
        var updated = _systemControl.SetCpuMaxFreqMhz(normalized);
        _settings.CpuMaxFreqMhz = normalized;
        _settingsStore.Save(_settings);
        BroadcastSystemState(updated);
        BroadcastStateSnapshot();
        return updated;
    }

    private async Task<object> SetBrightnessFastAsync(JsonElement payload)
    {
        int percent = Math.Clamp(payload.GetProperty("percent").GetInt32(), 0, 100);
        await _brightFastGate.WaitAsync().ConfigureAwait(false);
        try
        {
            int applied = await Task.Run(() => _systemControl.SetBrightnessFast(percent)).ConfigureAwait(false);
            if (_latestSystemState is { } snap)
            {
                snap.BrightnessPercent = applied;
                _systemControl.RecomputePowerFlow(snap);
                BroadcastEvent("controlValuePatched", new
                {
                    kind = "brightness",
                    brightnessPercent = applied,
                    systemDrawWatts = snap.SystemDrawWatts,
                    estimatedStandbyMinutes = snap.EstimatedStandbyMinutes,
                    estimatedChargerWatts = snap.EstimatedChargerWatts,
                    batteryEtaMinutes = snap.BatteryEtaMinutes
                });
            }
            else
            {
                BroadcastEvent("controlValuePatched", new
                {
                    kind = "brightness",
                    brightnessPercent = applied
                });
            }
            return new { ok = true, brightnessPercent = applied };
        }
        finally
        {
            _brightFastGate.Release();
        }
    }

    private async Task<object> SetVolumeFastAsync(JsonElement payload)
    {
        int percent = Math.Clamp(payload.GetProperty("percent").GetInt32(), 0, 100);
        await _volFastGate.WaitAsync().ConfigureAwait(false);
        try
        {
            var (vol, muted) = await Task.Run(() => _systemControl.SetVolumeFast(percent)).ConfigureAwait(false);
            if (_latestSystemState is { } snap)
            {
                snap.VolumePercent = vol;
                snap.IsMuted = muted;
            }
            BroadcastEvent("controlValuePatched", new
            {
                kind = "volume",
                volumePercent = vol,
                isMuted = muted
            });
            return new { ok = true, volumePercent = vol, isMuted = muted };
        }
        finally
        {
            _volFastGate.Release();
        }
    }

    private async Task<object> SetTdpAsync(JsonElement payload)
    {
        int watts = Math.Clamp(payload.GetProperty("watts").GetInt32(), 8, 120);
        _settings.CurrentTdpWatts = watts;

        // If a running game has an active per-game profile, sync its TDP so it never silently snaps back to an old watt limit
        if (_runningGame is { IsCurrentlyRunning: true } &&
            _settings.PerGameProfiles.TryGetValue(_runningGame.Id, out var runningProf) &&
            runningProf.Enabled)
        {
            runningProf.TdpWatts = watts;
        }

        if (payload.TryGetProperty("unlockThreeStage", out var ulProp))
        {
            _settings.UnlockThreeStagePower = ulProp.GetBoolean();
        }

        if (payload.TryGetProperty("flatPowerLock", out var flatProp) && flatProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            _settings.FlatPowerLock = flatProp.GetBoolean();
        }

        if (_settings.UnlockThreeStagePower)
        {
            if (payload.TryGetProperty("slowWatts", out var sp) && sp.ValueKind == JsonValueKind.Number)
            {
                _settings.SlowPptWatts = Math.Clamp(sp.GetInt32(), 8, 130);
            }
            if (payload.TryGetProperty("fastWatts", out var fp) && fp.ValueKind == JsonValueKind.Number)
            {
                _settings.FastPptWatts = Math.Clamp(fp.GetInt32(), 8, 140);
            }
        }
        else
        {
            _settings.SlowPptWatts = watts;
            _settings.FastPptWatts = _settings.FlatPowerLock ? watts : Math.Min(140, watts + 2);
        }

        ScheduleSaveSettings();

        await _tdpFastGate.WaitAsync().ConfigureAwait(false);
        try
        {
            var hw = _latestSystemState?.HardwareService ?? _systemControl.HardwareClient.GetStatus(forceRefresh: false);
            bool hardwareApplied = false;
            int appliedW = watts;
            int appliedSlow = _settings.SlowPptWatts;
            int appliedFast = _settings.FastPptWatts;
            string note = $"已记录目标功耗 {watts}W（未启用底层硬件服务，请先点击上方一键启用）";

            if (hw.ServiceRunning)
            {
                var stageTarget = TdpLockPolicy.ComputeStageLimits(
                    watts,
                    _settings.FlatPowerLock,
                    _settings.UnlockThreeStagePower,
                    _settings.SlowPptWatts,
                    _settings.FastPptWatts);
                var (ok, err, nextHw) = await Task.Run(() => _systemControl.HardwareClient.SetTdp(
                    stageTarget.StapmWatts,
                    stageTarget.SlowWatts,
                    stageTarget.FastWatts)).ConfigureAwait(false);
                if (!ok)
                {
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(err) ? "下发 SMU TDP 失败" : err);
                }
                _tdpReconciler.RecordApplied(DateTime.UtcNow, stageTarget);
                hardwareApplied = true;
                appliedW = nextHw.AppliedTdpWatts;
                appliedSlow = nextHw.AppliedSlowWatts;
                appliedFast = nextHw.AppliedFastWatts;

                if (_latestSystemState is { } snap)
                {
                    snap.HardwareService.AppliedTdpWatts = nextHw.AppliedTdpWatts;
                    snap.HardwareService.AppliedSlowWatts = nextHw.AppliedSlowWatts;
                    snap.HardwareService.AppliedFastWatts = nextHw.AppliedFastWatts;
                    snap.HardwareService.TdpLockActive = nextHw.TdpLockActive;
                    snap.HardwareService.HwStapmLimitWatts = nextHw.HwStapmLimitWatts ?? nextHw.AppliedTdpWatts;
                    snap.HardwareService.HwSlowLimitWatts = nextHw.HwSlowLimitWatts ?? nextHw.AppliedSlowWatts;
                    snap.HardwareService.HwFastLimitWatts = nextHw.HwFastLimitWatts ?? nextHw.AppliedFastWatts;
                }

                bool v1Clamped = nextHw.DaemonVersion < 2 && (watts < 12 || watts > 85);
                note = v1Clamped
                    ? $"旧版硬件服务已钳位应用 {nextHw.AppliedTdpWatts}W（点击「升级重启硬件服务」解锁 8–120W 与三段功耗读回）"
                    : (_settings.UnlockThreeStagePower
                        ? $"已下发 SMU 三段功耗：SPL {nextHw.AppliedTdpWatts}W / sPPT {nextHw.AppliedSlowWatts}W / fPPT {nextHw.AppliedFastWatts}W"
                        : $"Strix Halo APU 功耗上限已即时调整为 {nextHw.AppliedTdpWatts}W");
            }

            OverlayHudUpdated?.Invoke();
            BroadcastEvent("powerSettingsPatched", new
            {
                currentTdpWatts = _settings.CurrentTdpWatts,
                unlockThreeStagePower = _settings.UnlockThreeStagePower,
                slowPptWatts = _settings.SlowPptWatts,
                fastPptWatts = _settings.FastPptWatts,
                hardwareApplied,
                appliedTdpWatts = appliedW,
                appliedSlowWatts = appliedSlow,
                appliedFastWatts = appliedFast,
                message = note
            });

            if (hardwareApplied)
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(280).ConfigureAwait(false);
                    try { PushSystemTelemetryTick(); } catch { }
                });
            }

            return new
            {
                ok = true,
                hardwareApplied,
                watts = appliedW,
                currentTdpWatts = _settings.CurrentTdpWatts,
                slowWatts = appliedSlow,
                fastWatts = appliedFast,
                message = note
            };
        }
        finally
        {
            _tdpFastGate.Release();
        }
    }

    private object SavePowerConfig(JsonElement payload)
    {
        if (payload.TryGetProperty("customTdpPresets", out var listProp) && listProp.ValueKind == JsonValueKind.Array)
        {
            var nextPresets = new List<int>();
            foreach (var el in listProp.EnumerateArray())
            {
                if (el.ValueKind == JsonValueKind.Number)
                {
                    nextPresets.Add(Math.Clamp(el.GetInt32(), 8, 120));
                }
            }
            if (nextPresets.Count > 0)
            {
                _settings.CustomTdpPresets = nextPresets.Distinct().OrderBy(w => w).ToList();
            }
        }

        if (payload.TryGetProperty("flatPowerLock", out var flProp) && flProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            _settings.FlatPowerLock = flProp.GetBoolean();
            if (_settings.FlatPowerLock && !_settings.UnlockThreeStagePower)
            {
                _settings.SlowPptWatts = _settings.CurrentTdpWatts;
                _settings.FastPptWatts = _settings.CurrentTdpWatts;
            }
        }

        if (payload.TryGetProperty("unlockThreeStagePower", out var ulProp))
        {
            _settings.UnlockThreeStagePower = ulProp.GetBoolean();
        }
        if (payload.TryGetProperty("slowPptWatts", out var spProp) && spProp.ValueKind == JsonValueKind.Number)
        {
            _settings.SlowPptWatts = Math.Clamp(spProp.GetInt32(), 8, 130);
        }
        if (payload.TryGetProperty("fastPptWatts", out var fpProp) && fpProp.ValueKind == JsonValueKind.Number)
        {
            _settings.FastPptWatts = Math.Clamp(fpProp.GetInt32(), 8, 140);
        }

        _settingsStore.Save(_settings);

        bool applyNow = payload.TryGetProperty("applyNow", out var apProp) && apProp.GetBoolean();
        if (applyNow)
        {
            var hw = _systemControl.HardwareClient.GetStatus(forceRefresh: true);
            if (hw.ServiceRunning)
            {
                var stageTarget = TdpLockPolicy.ComputeStageLimits(
                    _settings.CurrentTdpWatts,
                    _settings.FlatPowerLock,
                    _settings.UnlockThreeStagePower,
                    _settings.SlowPptWatts,
                    _settings.FastPptWatts);
                var (ok, err, _) = _systemControl.HardwareClient.SetTdp(
                    stageTarget.StapmWatts,
                    stageTarget.SlowWatts,
                    stageTarget.FastWatts);
                if (!ok)
                {
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(err) ? "下发 SMU 三段功耗失败" : err);
                }
                _tdpReconciler.RecordApplied(DateTime.UtcNow, stageTarget);
            }
        }

        var nextSys = _systemControl.GetState(includeHardwareRefresh: applyNow);
        BroadcastSystemState(nextSys);
        BroadcastStateSnapshot();
        return new { ok = true, settings = _settings, systemControl = nextSys };
    }

    private object SetPowerLinkage(JsonElement payload)
    {
        bool enabled = payload.TryGetProperty("enabled", out var enProp) ? enProp.GetBoolean() : _settings.PowerLinkageEnabled;
        int batteryW = payload.TryGetProperty("batteryWatts", out var bwProp) ? Math.Clamp(bwProp.GetInt32(), 8, 120) : _settings.BatteryTdpWatts;
        int acW = payload.TryGetProperty("acWatts", out var awProp) ? Math.Clamp(awProp.GetInt32(), 8, 120) : _settings.AcTdpWatts;

        _settings.PowerLinkageEnabled = enabled;
        _settings.BatteryTdpWatts = batteryW;
        _settings.AcTdpWatts = acW;

        var curSys = _systemControl.GetState();
        _settings.LastAcOnlineState = curSys.IsAcOnline;
        if (enabled)
        {
            int target = curSys.IsAcOnline ? acW : batteryW;
            _settings.CurrentTdpWatts = target;
            if (curSys.HardwareService.ServiceRunning)
            {
                var linkTarget = TdpLockPolicy.ComputeStageLimits(
                    target,
                    _settings.FlatPowerLock,
                    _settings.UnlockThreeStagePower,
                    _settings.SlowPptWatts,
                    _settings.FastPptWatts);
                var (okLink, _, _) = _systemControl.HardwareClient.SetTdp(
                    linkTarget.StapmWatts,
                    linkTarget.SlowWatts,
                    linkTarget.FastWatts);
                if (okLink)
                {
                    _tdpReconciler.RecordApplied(DateTime.UtcNow, linkTarget);
                }
            }
        }

        _settingsStore.Save(_settings);
        BroadcastStateSnapshot();
        return new { ok = true, settings = _settings };
    }

    private object SetFanMode(JsonElement payload)
    {
        string rawMode = (payload.TryGetProperty("mode", out var mp) ? mp.GetString() : "auto") ?? "auto";
        int manualPct = payload.TryGetProperty("manualPercent", out var pp)
            ? Math.Clamp(pp.GetInt32(), 20, 100)
            : _settings.ManualFanPercent;

        if (payload.TryGetProperty("curveId", out var cidProp) && cidProp.GetString() is { Length: > 0 } cid)
        {
            _settings.ActiveFanCurveId = cid;
        }

        if (payload.TryGetProperty("curves", out var curvesProp) && curvesProp.ValueKind == JsonValueKind.Array)
        {
            var parsed = JsonSerializer.Deserialize<List<FanCurveProfile>>(curvesProp.GetRawText(), JsonOptions);
            if (parsed is { Count: > 0 })
            {
                _settings.FanCurves = FanCurveEvaluator.NormalizeCurves(parsed);
            }
        }

        string mode = rawMode.Trim().ToLowerInvariant() switch
        {
            "auto" => "auto",
            "manual" => "manual",
            "curve" or "silent" or "balanced" or "turbo" => "curve",
            _ => "auto"
        };

        _settings.FanMode = mode;
        _settings.ManualFanPercent = manualPct;
        var activeCurve = FanCurveEvaluator.ResolveActiveCurve(_settings.FanCurves, _settings.ActiveFanCurveId);
        _settings.ActiveFanCurveId = activeCurve.Id;
        _settingsStore.Save(_settings);

        var curSys = _systemControl.GetState(includeHardwareRefresh: true);
        bool hardwareApplied = false;
        if (curSys.HardwareService.ServiceRunning)
        {
            int tempC = Math.Max(curSys.GpuTempC, curSys.CpuTempC);
            var (ok, err, _) = _systemControl.HardwareClient.SetFan(mode, manualPct, tempC, activeCurve.Points);
            if (!ok)
            {
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(err) ? "下发 EC 风扇策略失败" : err);
            }
            hardwareApplied = true;
        }

        var nextSys = _systemControl.GetState(includeHardwareRefresh: true);
        BroadcastSystemState(nextSys);
        BroadcastStateSnapshot();

        bool gpdConflict = hardwareApplied && mode != "auto" && nextSys.HardwareService.GpdServiceRunning;
        string modeText = mode switch
        {
            "auto" => "EC 自动",
            "manual" => $"直接固定 {manualPct}%",
            _ => $"温度曲线 ({activeCurve.Name})"
        };
        string msg = !hardwareApplied
            ? $"已保存风扇策略：{modeText}（启用底层硬件服务后生效）"
            : gpdConflict
                ? $"风扇已设为 {modeText}（警告：检测到 GPDToolService 正在运行会覆盖风扇转速，请在硬件监控页暂停 GPD 服务）"
                : $"风扇模式已切换为 {modeText}";
        return new
        {
            ok = true,
            hardwareApplied,
            gpdConflict,
            message = msg,
            systemControl = nextSys
        };
    }

    private object SaveFanCurves(JsonElement payload)
    {
        if (payload.TryGetProperty("curves", out var curvesProp) && curvesProp.ValueKind == JsonValueKind.Array)
        {
            var parsed = JsonSerializer.Deserialize<List<FanCurveProfile>>(curvesProp.GetRawText(), JsonOptions);
            _settings.FanCurves = FanCurveEvaluator.NormalizeCurves(parsed);
        }

        if (payload.TryGetProperty("activeCurveId", out var cidProp) && cidProp.GetString() is { Length: > 0 } cid)
        {
            _settings.ActiveFanCurveId = cid;
        }

        var activeCurve = FanCurveEvaluator.ResolveActiveCurve(_settings.FanCurves, _settings.ActiveFanCurveId);
        _settings.ActiveFanCurveId = activeCurve.Id;
        bool activate = payload.TryGetProperty("activate", out var actProp) && actProp.GetBoolean();
        if (activate)
        {
            _settings.FanMode = "curve";
        }
        _settingsStore.Save(_settings);

        var sys = _systemControl.GetState(includeHardwareRefresh: true);
        if (_settings.FanMode == "curve" && sys.HardwareService.ServiceRunning)
        {
            int tempC = Math.Max(sys.GpuTempC, sys.CpuTempC);
            var (ok, err, _) = _systemControl.HardwareClient.SetFan("curve", _settings.ManualFanPercent, tempC, activeCurve.Points);
            if (!ok)
            {
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(err) ? "更新 EC 风扇曲线失败" : err);
            }
            sys = _systemControl.GetState(includeHardwareRefresh: true);
            BroadcastSystemState(sys);
        }

        BroadcastStateSnapshot();
        return new { ok = true, settings = _settings, activeCurve, systemControl = sys };
    }

    private object OpenSettingsJson()
    {
        FlushPendingSettingsSave();
        _settingsStore.Save(_settings);
        ForegroundGuard.RequireAllowed("WebUiBridge.OpenSettingsJson");
        Process.Start(new ProcessStartInfo
        {
            FileName = "notepad.exe",
            Arguments = $"\"{_settingsStore.SettingsFilePath}\"",
            UseShellExecute = true
        });
        return new { ok = true, path = _settingsStore.SettingsFilePath, message = "已打开 settings.json，修改保存后点击「重载」即可立即生效" };
    }

    private async Task<object> ReloadSettingsJsonAsync()
    {
        return await _powerControlQueue.RunAsync(async () =>
        {
            var reloaded = _settingsStore.Load();
            GamepadChordArbiter.ValidateChanges(_settings, reloaded);
            if (!await SyncPowerControlAsync(reloaded.EnablePowerAndFanControl))
                throw new InvalidOperationException("硬件服务未确认重载后的功耗与风扇归属");
            return ApplyReloadedSettings(reloaded);
        });
    }

    private object ApplyReloadedSettings(AppSettings reloaded)
    {
        string prevEffectiveLanguage = EffectiveLanguage;
        _settings = reloaded;
        ApplyPowerAndFanControlSwitch(_settings.EnablePowerAndFanControl);
        Win32Interop.IsProcessFrozenPredicate = _toolbox.IsPidFrozen;
        _settings.UiTheme = UiThemeCatalog.Normalize(_settings.UiTheme);
        _settings.UiLayout = string.Equals(_settings.UiLayout, "cockpit", StringComparison.OrdinalIgnoreCase) ? "cockpit" : "bento";
        _settings.UiLanguage = UiLanguageResolver.NormalizeUiLanguage(_settings.UiLanguage);
        NotifyWindowBackdropChanged();
        string nextEffectiveLanguage = EffectiveLanguage;
        if (!string.Equals(prevEffectiveLanguage, nextEffectiveLanguage, StringComparison.OrdinalIgnoreCase))
        {
            LanguageChanged?.Invoke(nextEffectiveLanguage);
        }
        var sys = _systemControl.GetState(includeHardwareRefresh: true);
        if (AllyDeckFeatureScope.PowerAndFanControlEnabled && sys.HardwareService.ServiceRunning)
        {
            var stageTarget = TdpLockPolicy.ResolveEffectiveTarget(_settings, _runningGame, sys.IsAcOnline);
            try
            {
                var (okReload, _, _) = _systemControl.HardwareClient.SetTdp(
                    stageTarget.StapmWatts,
                    stageTarget.SlowWatts,
                    stageTarget.FastWatts);
                if (okReload)
                {
                    _tdpReconciler.RecordApplied(DateTime.UtcNow, stageTarget);
                }
            }
            catch { }

            var activeCurve = FanCurveEvaluator.ResolveActiveCurve(_settings.FanCurves, _settings.ActiveFanCurveId);
            try { _systemControl.HardwareClient.SetFan(_settings.FanMode, _settings.ManualFanPercent, Math.Max(sys.GpuTempC, sys.CpuTempC), activeCurve.Points); } catch { }
            sys = _systemControl.GetState(includeHardwareRefresh: true);
        }

        ApplyWindowsStartup(_settings.LaunchAtWindowsStartup, _settings.RunAsAdministrator);
        _inputHub.GamepadMouseModeEnabled = _settings.GamepadMouseModeEnabled;
        _inputHub.UpdateSettings(_settings);
        SyncGyroEffectiveProfile(_runningGame);
        OverlayHudUpdated?.Invoke();
        BroadcastSystemState(sys);
        BroadcastStateSnapshot();
        return new { ok = true, settings = _settings, systemControl = sys, message = "已重新载入 settings.json 并同步电源与风扇配置" };
    }

    public void TriggerPhysicalOskToggle(bool forceClose = false)
    {
        try
        {
            string msg = HandheldToolboxService.ToggleOnScreenKeyboard(
                _settings.PreferredOskMode,
                fromUiClick: false,
                forceClose: forceClose,
                fromPhysicalChord: true);
            BroadcastEvent("toast", new { kind = "info", message = msg });
        }
        catch (Exception ex)
        {
            BroadcastEvent("toast", new { kind = "warn", message = $"屏幕键盘切换失败: {ex.Message}" });
        }
    }

    private async Task<object> SetOverlayHudAsync(JsonElement payload)
    {
        if (payload.TryGetProperty("level", out var lvlProp))
        {
            _settings.OverlayLevel = Math.Clamp(lvlProp.GetInt32(), 0, 4);
        }
        if (payload.TryGetProperty("position", out var posProp) && posProp.GetString() is { Length: > 0 } pos)
        {
            _settings.OverlayPosition = pos is "top-left" or "top-center" or "top-right" ? pos : "top-center";
        }
        if (payload.TryGetProperty("opacity", out var opProp))
        {
            _settings.OverlayOpacity = Math.Clamp(opProp.GetDouble(), 0.35, 1.0);
        }

        bool rendererRequested = false;
        if (payload.TryGetProperty("renderer", out var rndProp) && rndProp.GetString() is { Length: > 0 } rnd)
        {
            _settings.OverlayRenderer = RtssOsdFormatter.NormalizeRendererMode(rnd);
            rendererRequested = true;
        }

        _settingsStore.Save(_settings);

        RtssEnsureResult? rtssResult = null;
        bool autoPrepare = rendererRequested &&
                           (!payload.TryGetProperty("autoPrepareRtss", out var prepProp) || prepProp.GetBoolean());
        if (autoPrepare && _settings.OverlayRenderer is RtssOsdFormatter.ModeAutoRtss or RtssOsdFormatter.ModeRtss)
        {
            rtssResult = await _rtssClient.EnsureRtssRunningAsync(allowInstall: true).ConfigureAwait(false);
        }

        OverlayHudUpdated?.Invoke();
        BroadcastStateSnapshot();

        bool running = rtssResult?.Running ?? _rtssClient.IsRtssRunning(forceProbe: rendererRequested);
        bool installed = rtssResult?.Installed ?? _rtssClient.IsRtssInstalled();
        return new
        {
            ok = true,
            settings = _settings,
            rtssRunning = running,
            rtssInstalled = installed,
            launched = rtssResult?.Launched ?? false,
            installedNow = rtssResult?.InstalledNow ?? false,
            message = rtssResult?.Message ?? string.Empty,
            activeOverlayBackend = ActiveOverlayBackend
        };
    }

    private async Task<object> SetRtssFpsLimitAsync(JsonElement payload)
    {
        int raw = payload.TryGetProperty("limit", out var lp) ? lp.GetInt32() : 0;
        int limit = raw <= 0 ? 0 : Math.Clamp(raw, 15, 300);
        bool allowInstall = payload.TryGetProperty("allowInstall", out var ip) && ip.GetBoolean();

        if (!_rtssClient.IsRtssInstalled(forceProbe: true))
        {
            if (allowInstall)
            {
                var ensureRes = await _rtssClient.EnsureRtssRunningAsync(allowInstall: true).ConfigureAwait(false);
                if (!ensureRes.Running)
                {
                    BroadcastStateSnapshot();
                    return new
                    {
                        ok = false,
                        rtssInstalled = ensureRes.Installed,
                        rtssRunning = ensureRes.Running,
                        limit = _settings.RtssFpsLimit,
                        message = ensureRes.Message
                    };
                }
            }
            else
            {
                return new
                {
                    ok = false,
                    rtssInstalled = false,
                    rtssRunning = false,
                    limit = 0,
                    message = "未检测到 RTSS，请先安装或启动 RivaTuner Statistics Server 后使用锁帧。"
                };
            }
        }
        else if (limit > 0 && !_rtssClient.IsRtssRunning(forceProbe: true))
        {
            var startRes = await _rtssClient.EnsureRtssRunningAsync(allowInstall: false).ConfigureAwait(false);
            if (!startRes.Running)
            {
                BroadcastStateSnapshot();
                return new
                {
                    ok = false,
                    rtssInstalled = true,
                    rtssRunning = false,
                    limit = _settings.RtssFpsLimit,
                    message = startRes.Message
                };
            }
        }

        if (!_rtssClient.SetGlobalFramerateLimit(limit, out string err))
        {
            return new
            {
                ok = false,
                rtssInstalled = _rtssClient.IsRtssInstalled(),
                rtssRunning = _rtssClient.IsRtssRunning(),
                limit = _settings.RtssFpsLimit,
                message = string.IsNullOrWhiteSpace(err) ? "设置 RTSS 锁帧失败" : err
            };
        }

        _settings.RtssFpsLimit = limit;
        _settingsStore.Save(_settings);
        var nextSys = RefreshAndCacheSystemState();
        BroadcastSystemState(nextSys);
        BroadcastStateSnapshot();

        return new
        {
            ok = true,
            rtssInstalled = nextSys.RtssInstalled,
            rtssRunning = nextSys.RtssRunning,
            limit,
            message = limit > 0 ? $"已开启 RTSS 全局锁帧：{limit} FPS" : "已关闭 RTSS 全局锁帧（不限帧）"
        };
    }

    private object SaveCustomQuickActions(JsonElement payload)
    {
        var list = new List<CustomQuickAction>();
        if (payload.TryGetProperty("actions", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                if (list.Count >= 4) break;
                string path = item.TryGetProperty("path", out var pp) ? (pp.GetString() ?? "").Trim().Trim('"') : "";
                if (string.IsNullOrWhiteSpace(path)) continue;
                string name = item.TryGetProperty("name", out var np) ? (np.GetString() ?? "").Trim() : "";
                if (string.IsNullOrWhiteSpace(name))
                {
                    try { name = Path.GetFileNameWithoutExtension(path); } catch { name = path; }
                }
                if (name.Length > 18) name = name[..18];
                string args = item.TryGetProperty("arguments", out var ap) ? (ap.GetString() ?? "").Trim() : "";
                string id = item.TryGetProperty("id", out var idp) ? (idp.GetString() ?? "").Trim() : "";
                if (string.IsNullOrWhiteSpace(id)) id = $"qa_{Guid.NewGuid():N}"[..11];

                list.Add(new CustomQuickAction
                {
                    Id = id,
                    Name = name,
                    Path = path,
                    Arguments = args
                });
            }
        }

        _settings.CustomQuickActions = list;
        _settingsStore.Save(_settings);
        BroadcastStateSnapshot();
        return new { ok = true, actions = list, message = $"已保存 {list.Count} 个自定义快捷程序" };
    }

    private async Task<object> PickCustomActionFileAsync()
    {
        string? picked = await _dispatcher.InvokeAsync(() =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择要添加到快捷栏的程序或快捷方式",
                Filter = "可执行程序与快捷方式 (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|所有文件 (*.*)|*.*",
                CheckFileExists = true,
                DereferenceLinks = false
            };
            System.Windows.Window? owner = null;
            if (System.Windows.Application.Current?.Windows is { } wins)
            {
                foreach (System.Windows.Window w in wins)
                {
                    if (w.IsVisible && w.IsActive)
                    {
                        owner = w;
                        break;
                    }
                    if (owner == null && w.IsVisible)
                    {
                        owner = w;
                    }
                }
            }
            ForegroundGuard.RequireAllowed("WebUiBridge.PickCustomActionFileAsync.ShowDialog");
            bool? ok = owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
            return ok == true ? dlg.FileName : null;
        });

        if (string.IsNullOrWhiteSpace(picked))
        {
            return new { ok = false, cancelled = true };
        }

        string suggestedName = Path.GetFileNameWithoutExtension(picked);
        if (suggestedName.Length > 18) suggestedName = suggestedName[..18];
        return new { ok = true, path = picked, suggestedName };
    }

    private async Task<object> LaunchCustomActionAsync(JsonElement payload)
    {
        string id = payload.TryGetProperty("id", out var idp) ? (idp.GetString() ?? "").Trim() : "";
        bool fromQam = payload.TryGetProperty("fromQam", out var qamProp) && qamProp.GetBoolean();

        var entry = _settings.CustomQuickActions.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
        string targetPath = entry?.Path ?? (payload.TryGetProperty("path", out var pp) ? (pp.GetString() ?? "").Trim().Trim('"') : "");
        string args = entry?.Arguments ?? (payload.TryGetProperty("arguments", out var ap) ? (ap.GetString() ?? "").Trim() : "");
        string label = entry?.Name ?? Path.GetFileNameWithoutExtension(targetPath);

        if (string.IsNullOrWhiteSpace(targetPath))
        {
            throw new ArgumentException("未配置目标程序路径。");
        }

        bool isUri = targetPath.Contains("://", StringComparison.Ordinal) ||
                     targetPath.StartsWith("ms-", StringComparison.OrdinalIgnoreCase);
        if (!isUri && !File.Exists(targetPath) && !Directory.Exists(targetPath))
        {
            throw new FileNotFoundException($"未找到目标程序：{targetPath}", targetPath);
        }

        if (fromQam)
        {
            InvokeUiAction(() => RequestHideQam?.Invoke());
            await Task.Delay(90).ConfigureAwait(false);
        }

        var psi = new ProcessStartInfo
        {
            FileName = targetPath,
            Arguments = args,
            UseShellExecute = true
        };
        if (!isUri && File.Exists(targetPath))
        {
            string? dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
            {
                psi.WorkingDirectory = dir;
            }
        }

        ForegroundGuard.RequireAllowed("WebUiBridge.LaunchCustomActionAsync");
        Process.Start(psi);
        return new { ok = true, message = $"已启动「{label}」" };
    }

    private async Task<object> EnsureRtssReadyAsync()
    {
        var res = await _rtssClient.EnsureRtssRunningAsync(allowInstall: true).ConfigureAwait(false);
        OverlayHudUpdated?.Invoke();
        BroadcastStateSnapshot();
        return new
        {
            ok = res.Running,
            rtssRunning = res.Running,
            rtssInstalled = res.Installed,
            launched = res.Launched,
            installedNow = res.InstalledNow,
            message = res.Message,
            activeOverlayBackend = ActiveOverlayBackend
        };
    }

    private object SetGamepadMouseMode(JsonElement payload)
    {
        bool enabled = payload.GetProperty("enabled").GetBoolean();
        _settings.GamepadMouseModeEnabled = enabled;
        _settingsStore.Save(_settings);
        _inputHub.GamepadMouseModeEnabled = enabled;
        BroadcastStateSnapshot();
        return new { ok = true, enabled };
    }

    private async Task<object> InstallHardwareServiceAsync()
    {
        string exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("无法确定当前 HaloDeck.exe 路径。");

        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = "--install-hw-service",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };

        try
        {
            ForegroundGuard.RequireAllowed("WebUiBridge.InstallHardwareServiceAsync");
            using var proc = Process.Start(psi)
                ?? throw new InvalidOperationException("无法拉起管理员安装进程。");
            await proc.WaitForExitAsync().ConfigureAwait(false);
            if (proc.ExitCode != 0)
            {
                throw new InvalidOperationException($"注册 HaloDeckHardwareSvc 失败（退出码 {proc.ExitCode}）。请确认已安装 PawnIO 驱动或杀毒软件未拦截服务注册。");
            }
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("已取消管理员授权，将继续以普通用户态模式运行。");
        }

        await Task.Delay(350).ConfigureAwait(false);
        var sys = _systemControl.GetState(includeHardwareRefresh: true);
        if (sys.HardwareService.ServiceRunning)
        {
            var stageTarget = TdpLockPolicy.ResolveEffectiveTarget(_settings, _runningGame, sys.IsAcOnline);
            var (okInstall, _, _) = _systemControl.HardwareClient.SetTdp(
                stageTarget.StapmWatts,
                stageTarget.SlowWatts,
                stageTarget.FastWatts);
            if (okInstall)
            {
                _tdpReconciler.RecordApplied(DateTime.UtcNow, stageTarget);
            }
            var activeCurve = FanCurveEvaluator.ResolveActiveCurve(_settings.FanCurves, _settings.ActiveFanCurveId);
            _systemControl.HardwareClient.SetFan(_settings.FanMode, _settings.ManualFanPercent, Math.Max(sys.GpuTempC, sys.CpuTempC), activeCurve.Points);
            sys = _systemControl.GetState(includeHardwareRefresh: true);
        }

        BroadcastSystemState(sys);
        BroadcastStateSnapshot();
        return new
        {
            ok = sys.HardwareService.SmuReady,
            smuReady = sys.HardwareService.SmuReady,
            systemControl = sys,
            message = sys.HardwareService.SmuReady
                ? "已成功启用 HaloDeck 底层硬件服务（后续免 UAC 直控 TDP 与风扇）"
                : $"服务已启动但底层驱动未就绪：{sys.HardwareService.LastError}"
        };
    }

    private async Task<object> ToggleGpdServiceAsync(JsonElement payload)
    {
        bool paused = payload.GetProperty("paused").GetBoolean();
        var hw = _systemControl.HardwareClient.GetStatus(forceRefresh: true);

        if (hw.ServiceRunning)
        {
            var (ok, err, nextHw) = _systemControl.HardwareClient.SetGpdServicePaused(paused);
            if (!ok) throw new InvalidOperationException(string.IsNullOrWhiteSpace(err) ? "切换 GPDToolService 失败" : err);
            var sys = _systemControl.GetState(includeHardwareRefresh: true);
            BroadcastSystemState(sys);
            BroadcastStateSnapshot();
            return new { ok = true, paused, hardwareService = nextHw, message = paused ? "已暂停 GPDToolService（避免冲突）" : "已恢复运行 GPDToolService" };
        }

        string exePath = Environment.ProcessPath ?? throw new InvalidOperationException("找不到主程序路径");
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = paused ? "--pause-gpd-service" : "--resume-gpd-service",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        try
        {
            ForegroundGuard.RequireAllowed("WebUiBridge.ToggleGpdServiceAsync");
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("无法请求管理员权限。");
            await proc.WaitForExitAsync().ConfigureAwait(false);
            if (proc.ExitCode != 0) throw new InvalidOperationException($"切换 GPDToolService 失败 (退出码 {proc.ExitCode})");
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("用户已取消管理员授权。");
        }

        var nextSys = _systemControl.GetState(includeHardwareRefresh: true);
        BroadcastSystemState(nextSys);
        BroadcastStateSnapshot();
        return new { ok = true, paused, systemControl = nextSys, message = paused ? "已暂停 GPDToolService" : "已恢复运行 GPDToolService" };
    }

    private async Task<object> RunToolboxActionAsync(JsonElement payload)
    {
        string action = payload.GetProperty("action").GetString() ?? "";
        int pid = payload.TryGetProperty("pid", out var pidProp) ? pidProp.GetInt32() : 0;
        bool fromQam = payload.TryGetProperty("fromQam", out var qamProp) && qamProp.GetBoolean();

        if (pid <= 0 && _runningGame is { IsCurrentlyRunning: true })
        {
            pid = _runningGame.RunningPid ?? 0;
        }

        string? gameName = _runningGame?.Title;
        bool hasAntiCheat = _runningGame?.AntiCheat?.RiskLevel == AntiCheatRiskLevel.HighRisk;

        if (action == "toggle_fridge" && _frozenFallbackPid() is int frozenPid)
        {
            // If any game is already frozen, clicking Game Fridge ALWAYS prioritizes thawing it
            // (even if Windows minimized it after sleep so foreground/running PID changed).
            if (pid <= 0 || pid == frozenPid || _toolbox.IsPidFrozen(frozenPid))
            {
                pid = frozenPid;
                gameName = _toolbox.GetFrozenGames().FirstOrDefault(f => f.Pid == frozenPid)?.GameName;
                hasAntiCheat = false;
            }
        }

        bool? forceCloseOsk = action == "osk" ? HandheldToolboxService.ShouldCloseOnUiClick() : null;

        if (fromQam && action is "show_desktop" or "task_view" or "screenshot" or "taskmgr")
        {
            InvokeUiAction(() => RequestHideQam?.Invoke());
            await Task.Delay(95).ConfigureAwait(false);
        }

        string msg = await Task.Run(() => _toolbox.ExecuteAction(
            action,
            pid,
            gameName,
            hasAntiCheat,
            _settings.PreferredOskMode,
            fromUiClick: action == "osk",
            forceCloseOsk: forceCloseOsk)).ConfigureAwait(false);
        BroadcastStateSnapshot();
        return new { ok = true, message = msg, frozenGames = _toolbox.GetFrozenGames() };

        int? _frozenFallbackPid() => _toolbox.GetFrozenGames().FirstOrDefault()?.Pid;
    }

    private static List<ushort>? ParseComboCodes(JsonElement payload, string propName)
    {
        if (!payload.TryGetProperty(propName, out var arr) || arr.ValueKind != JsonValueKind.Array)
            return null;

        var list = new List<ushort>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int v) && v > 0 && v <= ushort.MaxValue)
            {
                list.Add((ushort)v);
            }
        }
        return list.Count > 0 ? list : null;
    }

    private static List<ushort> CollectAssignedBackButtonFnCodes(GpdControllerConfig? cfg)
    {
        var codes = new HashSet<ushort>();
        if (cfg is not { Connected: true }) return [];

        static void AddIfFn(HashSet<ushort> dst, ushort code)
        {
            if (code is >= 0x0068 and <= 0x006B) dst.Add(code);
        }

        if (cfg.L4ComboCodes is { Count: >= 2 })
        {
            foreach (var c in cfg.L4ComboCodes) AddIfFn(codes, c);
        }
        else if (cfg.L4Slots > 0 && cfg.L4KeyCode != 0)
        {
            AddIfFn(codes, cfg.L4KeyCode);
        }

        if (cfg.R4ComboCodes is { Count: >= 2 })
        {
            foreach (var c in cfg.R4ComboCodes) AddIfFn(codes, c);
        }
        else if (cfg.R4Slots > 0 && cfg.R4KeyCode != 0)
        {
            AddIfFn(codes, cfg.R4KeyCode);
        }

        return codes.ToList();
    }

    private async Task<GpdControllerConfig> ReadGpdControllerAsync(JsonElement payload)
    {
        bool force = payload.TryGetProperty("forceRefresh", out var fr) && fr.GetBoolean();
        var cfg = await Task.Run(() => _gpdController.ReadConfig(force)).ConfigureAwait(false);
        if (cfg.Connected)
        {
            SyncInputHubWithGpdConfig(cfg);
        }
        return cfg;
    }

    private async Task<GpdControllerConfig> SaveGpdControllerAsync(JsonElement payload)
    {
        var req = new GpdControllerUpdateRequest
        {
            L4SingleHidCode = payload.TryGetProperty("l4Key", out var l4p) && l4p.ValueKind == JsonValueKind.Number ? l4p.GetInt32() : null,
            R4SingleHidCode = payload.TryGetProperty("r4Key", out var r4p) && r4p.ValueKind == JsonValueKind.Number ? r4p.GetInt32() : null,
            L4ComboCodes = ParseComboCodes(payload, "l4Combo"),
            R4ComboCodes = ParseComboCodes(payload, "r4Combo"),
            RumbleLevel = payload.TryGetProperty("rumble", out var rp) ? Math.Clamp(rp.GetInt32(), 0, 2) : 1,
            LeftDeadzone = payload.TryGetProperty("leftDeadzone", out var ldz) ? Math.Clamp(ldz.GetInt32(), -10, 10) : 0,
            RightDeadzone = payload.TryGetProperty("rightDeadzone", out var rdz) ? Math.Clamp(rdz.GetInt32(), -10, 10) : 0
        };

        var updated = await Task.Run(() => _gpdController.WriteConfig(req)).ConfigureAwait(false);

        // Bidirectional sync: only keep F13..F16 takeover enabled for the exact F-keys flashed to L4/R4.
        // Setting back buttons to "关闭背键" (0x0000) or normal gamepad/keyboard keys immediately releases F13..F16!
        var assignedFn = CollectAssignedBackButtonFnCodes(updated);
        _settings.EnableBackButtonHotkeys = assignedFn.Count > 0;
        _settings.BackButtonHotkeysSchemaVersion = 1;
        _settingsStore.Save(_settings);
        SyncInputHubWithGpdConfig(updated);
        _inputHub.UpdateSettings(_settings);
        SyncGyroEffectiveProfile(_runningGame);

        BroadcastStateSnapshot();
        return updated;
    }

    private object SaveGamePerfProfile(JsonElement payload)
    {
        string gameId = payload.GetProperty("gameId").GetString() ?? "";
        if (string.IsNullOrWhiteSpace(gameId))
        {
            throw new ArgumentException("缺少游戏 ID");
        }

        _settings.PerGameProfiles.TryGetValue(gameId, out var prevProfile);
        string gyroModeOverride = payload.TryGetProperty("gyroModeOverride", out var gmp) && gmp.ValueKind == JsonValueKind.String
            ? GyroSignalProcessor.NormalizeModeOverride(gmp.GetString())
            : GyroSignalProcessor.NormalizeModeOverride(prevProfile?.GyroModeOverride);
        double gyroSensScale = payload.TryGetProperty("gyroSensitivityScale", out var gsp) && gsp.ValueKind == JsonValueKind.Number
            ? Math.Clamp(gsp.GetDouble(), 0.3, 2.5)
            : (prevProfile is { GyroSensitivityScale: > 0 } ? Math.Clamp(prevProfile.GyroSensitivityScale, 0.3, 2.5) : 1.0);

        var profile = new GamePerformanceProfile
        {
            GameId = gameId,
            GameName = payload.TryGetProperty("gameName", out var np) ? (np.GetString() ?? gameId) : gameId,
            Enabled = payload.TryGetProperty("enabled", out var ep) && ep.GetBoolean(),
            TdpWatts = payload.TryGetProperty("tdpWatts", out var tp) ? Math.Clamp(tp.GetInt32(), 8, 120) : (prevProfile?.TdpWatts ?? 25),
            RefreshRateHz = payload.TryGetProperty("refreshRateHz", out var hp) ? hp.GetInt32() : 0,
            CpuMaxFreqMhz = payload.TryGetProperty("cpuMaxFreqMhz", out var cp) ? (cp.GetInt32() <= 0 ? 0 : Math.Clamp(cp.GetInt32(), 1600, 5500)) : 0,
            GyroModeOverride = gyroModeOverride,
            GyroSensitivityScale = gyroSensScale
        };

        _settings.PerGameProfiles[gameId] = profile;
        _settingsStore.Save(_settings);
        SyncGyroEffectiveProfile(_runningGame);

        if (_runningGame is { IsCurrentlyRunning: true } &&
            string.Equals(_runningGame.Id, gameId, StringComparison.OrdinalIgnoreCase) &&
            profile.Enabled)
        {
            var curSys = _systemControl.GetState(includeHardwareRefresh: false);
            if (profile.RefreshRateHz == -1 && curSys.DynamicRefreshSupported && !curSys.IsDynamicRefreshRate)
            {
                try { _systemControl.SetRefreshRate(curSys.DynamicCeilingHz > 0 ? curSys.DynamicCeilingHz : 120, true); } catch { }
            }
            else if (profile.RefreshRateHz > 0 && (curSys.RefreshRateHz != profile.RefreshRateHz || curSys.IsDynamicRefreshRate))
            {
                try { _systemControl.SetRefreshRate(profile.RefreshRateHz, false); } catch { }
            }
            var hw = _systemControl.HardwareClient.GetStatus();
            if (AllyDeckFeatureScope.PowerAndFanControlEnabled && hw.ServiceRunning)
            {
                int fastW = _settings.FlatPowerLock ? profile.TdpWatts : Math.Min(140, profile.TdpWatts + 2);
                _systemControl.HardwareClient.SetTdp(profile.TdpWatts, profile.TdpWatts, fastW);
            }
        }

        BroadcastStateSnapshot();
        return new { ok = true, profile };
    }

    private void SyncGyroEffectiveProfile(GameEntry? running)
    {
        _settings.Gyro ??= new GyroSettings();
        GamePerformanceProfile? prof = null;
        if (running is { IsCurrentlyRunning: true })
        {
            _settings.PerGameProfiles.TryGetValue(running.Id, out prof);
        }

        bool hasOverride = prof is { Enabled: true } &&
            (!string.IsNullOrEmpty(GyroSignalProcessor.NormalizeModeOverride(prof.GyroModeOverride)) ||
             Math.Abs((prof.GyroSensitivityScale <= 0 ? 1.0 : prof.GyroSensitivityScale) - 1.0) > 0.001);

        var effective = GyroSignalProcessor.ResolveEffectiveSettings(_settings.Gyro, prof);
        _gyroService.UpdateEffectiveSettings(effective, hasOverride);
    }

    private object UpdateGyroSettings(JsonElement payload)
    {
        _settings.Gyro ??= new GyroSettings();
        var g = _settings.Gyro;

        if (payload.TryGetProperty("mode", out var modeProp) && modeProp.ValueKind == JsonValueKind.String)
            g.Mode = modeProp.GetString() ?? g.Mode;

        var (curMouse, curDsu) = GyroSignalProcessor.SplitMode(g.Mode);
        bool hasMouseProp = payload.TryGetProperty("mouseEnabled", out var meProp) && meProp.ValueKind is JsonValueKind.True or JsonValueKind.False;
        bool hasDsuProp = payload.TryGetProperty("dsuEnabled", out var deProp) && deProp.ValueKind is JsonValueKind.True or JsonValueKind.False;
        if (hasMouseProp || hasDsuProp)
        {
            bool nextMouse = hasMouseProp ? meProp.GetBoolean() : curMouse;
            bool nextDsu = hasDsuProp ? deProp.GetBoolean() : curDsu;
            g.Mode = GyroSignalProcessor.ComposeMode(nextMouse, nextDsu);
        }

        if (payload.TryGetProperty("triggerBehavior", out var tbProp) && tbProp.ValueKind == JsonValueKind.String)
            g.TriggerBehavior = tbProp.GetString() ?? g.TriggerBehavior;
        if (payload.TryGetProperty("activation", out var actProp) && actProp.ValueKind == JsonValueKind.String)
            g.Activation = actProp.GetString() ?? g.Activation;
        if (payload.TryGetProperty("horizontalAxis", out var axisProp) && axisProp.ValueKind == JsonValueKind.String)
            g.HorizontalAxis = axisProp.GetString() ?? g.HorizontalAxis;
        if (payload.TryGetProperty("sensitivityX", out var sxProp) && sxProp.ValueKind == JsonValueKind.Number)
            g.SensitivityX = sxProp.GetDouble();
        if (payload.TryGetProperty("sensitivityY", out var syProp) && syProp.ValueKind == JsonValueKind.Number)
            g.SensitivityY = syProp.GetDouble();
        if (payload.TryGetProperty("deadzoneDegPerSec", out var dzProp) && dzProp.ValueKind == JsonValueKind.Number)
            g.DeadzoneDegPerSec = dzProp.GetDouble();
        if (payload.TryGetProperty("smoothing", out var smProp) && smProp.ValueKind == JsonValueKind.Number)
            g.Smoothing = smProp.GetDouble();
        if (payload.TryGetProperty("invertX", out var ixProp) && ixProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
            g.InvertX = ixProp.GetBoolean();
        if (payload.TryGetProperty("invertY", out var iyProp) && iyProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
            g.InvertY = iyProp.GetBoolean();
        if (payload.TryGetProperty("swapXY", out var sxyProp) && sxyProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
            g.SwapXY = sxyProp.GetBoolean();
        if (payload.TryGetProperty("dsuPort", out var portProp) && portProp.ValueKind == JsonValueKind.Number)
            g.DsuPort = portProp.GetInt32();
        if (payload.TryGetProperty("biasX", out var bxProp) && bxProp.ValueKind == JsonValueKind.Number)
            g.BiasX = bxProp.GetDouble();
        if (payload.TryGetProperty("biasY", out var byProp) && byProp.ValueKind == JsonValueKind.Number)
            g.BiasY = byProp.GetDouble();
        if (payload.TryGetProperty("biasZ", out var bzProp) && bzProp.ValueKind == JsonValueKind.Number)
            g.BiasZ = bzProp.GetDouble();

        GyroSignalProcessor.NormalizeSettings(g);

        bool deferSave = payload.TryGetProperty("deferSave", out var dsProp) && dsProp.GetBoolean();
        if (deferSave)
        {
            ScheduleSaveSettings();
        }
        else
        {
            _settingsStore.Save(_settings);
        }

        SyncGyroEffectiveProfile(_runningGame);
        BroadcastStateSnapshot();
        return new { ok = true, gyro = g, gyroStatus = _gyroService.GetStatus() };
    }

    private async Task<object> CalibrateGyroAsync()
    {
        var result = await _gyroService.CalibrateAsync().ConfigureAwait(false);
        _settings.Gyro ??= new GyroSettings();
        _settings.Gyro.BiasX = result.BiasX;
        _settings.Gyro.BiasY = result.BiasY;
        _settings.Gyro.BiasZ = result.BiasZ;
        _settingsStore.Save(_settings);
        SyncGyroEffectiveProfile(_runningGame);
        BroadcastStateSnapshot();

        return new
        {
            ok = true,
            biasX = result.BiasX,
            biasY = result.BiasY,
            biasZ = result.BiasZ,
            sampleCount = result.SampleCount,
            gyroStatus = _gyroService.GetStatus(),
            message = $"陀螺仪零漂校准完成（采样 {result.SampleCount} 帧 · 已持久化）"
        };
    }

    private object BeginRecordGyroTrigger()
    {
        CancellationTokenSource cts;
        lock (_gyroRecLock)
        {
            _gyroRecCts?.Cancel();
            _gyroRecCts?.Dispose();
            cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            _gyroRecCts = cts;
        }

        _inputHub.IsRecordingGyroTrigger = true;
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                static bool ShouldIgnoreVirtualKey(int vk) =>
                    vk is < 0x08 or > 0xFE or 0x10 or 0x11 or 0x12 or 0x14 or 0x90 or 0x91;

                var initialPad = _inputHub.LatestGamepadSnapshot;
                var initialVk = new bool[256];
                for (int vk = 0x08; vk <= 0xFE; vk++)
                {
                    if (!ShouldIgnoreVirtualKey(vk) && (Win32Interop.GetAsyncKeyState(vk) & 0x8000) != 0)
                    {
                        initialVk[vk] = true;
                    }
                }

                // Wait slightly if trigger button/click is still held right when recording begins
                for (int waitMs = 0; waitMs < 400 && !token.IsCancellationRequested; waitMs += 15)
                {
                    bool mouseDown = (Win32Interop.GetAsyncKeyState(0x01) & 0x8000) != 0;
                    if (!mouseDown) break;
                    await Task.Delay(15, token).ConfigureAwait(false);
                }

                string? capturedActivation = null;
                while (!token.IsCancellationRequested)
                {
                    var pad = _inputHub.LatestGamepadSnapshot;
                    var pressedBtn = FindNewlyPressedXInputTrigger(initialPad, pad);
                    if (pressedBtn is not null)
                    {
                        capturedActivation = pressedBtn;
                        break;
                    }

                    // Update baseline for keys that were already held when recording started and now released
                    for (int vk = 0x08; vk <= 0xFE; vk++)
                    {
                        if (ShouldIgnoreVirtualKey(vk)) continue;
                        bool down = (Win32Interop.GetAsyncKeyState(vk) & 0x8000) != 0;
                        if (!down)
                        {
                            initialVk[vk] = false;
                            continue;
                        }
                        if (!initialVk[vk])
                        {
                            if (vk == 0x1B) // Esc cancels recording
                            {
                                BroadcastEvent("gyroTriggerRecorded", new { cancelled = true });
                                return;
                            }
                            capturedActivation = $"vk:0x{vk:X2}";
                            break;
                        }
                    }

                    if (capturedActivation is not null) break;

                    // Refresh initialPad release edge so keys held at entry can be pressed cleanly again
                    initialPad = new GamepadInputSnapshot(
                        pad.Connected,
                        (ushort)(initialPad.Buttons & pad.Buttons),
                        pad.LeftTrigger > 40 ? initialPad.LeftTrigger : (byte)0,
                        pad.RightTrigger > 40 ? initialPad.RightTrigger : (byte)0,
                        0, 0, 0, 0);

                    await Task.Delay(15, token).ConfigureAwait(false);
                }

                if (capturedActivation is not null && !token.IsCancellationRequested)
                {
                    string label = GyroSignalProcessor.FormatActivationLabel(capturedActivation);
                    BroadcastEvent("gyroTriggerRecorded", new
                    {
                        cancelled = false,
                        activation = capturedActivation,
                        label
                    });
                }
                else
                {
                    BroadcastEvent("gyroTriggerRecorded", new { cancelled = true });
                }
            }
            catch (OperationCanceledException)
            {
                // Cancelled explicitly or timed out
            }
            finally
            {
                _inputHub.IsRecordingGyroTrigger = false;
                lock (_gyroRecLock)
                {
                    if (ReferenceEquals(_gyroRecCts, cts))
                    {
                        _gyroRecCts = null;
                        cts.Dispose();
                    }
                }
            }
        }, token);

        return new { recording = true };
    }

    private object CancelRecordGyroTrigger()
    {
        lock (_gyroRecLock)
        {
            _gyroRecCts?.Cancel();
            _gyroRecCts?.Dispose();
            _gyroRecCts = null;
        }
        _inputHub.IsRecordingGyroTrigger = false;
        return new { recording = false };
    }

    private object BeginLearnQamKey()
    {
        CancellationTokenSource cts;
        lock (_qamLearnLock)
        {
            _qamLearnCts?.Cancel();
            _qamLearnCts?.Dispose();
            cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            _qamLearnCts = cts;
        }

        _inputHub.BeginLearnQamKey();
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(6), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            bool timedOut = false;
            lock (_qamLearnLock)
            {
                if (ReferenceEquals(_qamLearnCts, cts))
                {
                    _qamLearnCts = null;
                    cts.Dispose();
                    timedOut = true;
                }
            }

            if (timedOut)
            {
                _inputHub.CancelLearnQamKey();
                BroadcastEvent("qamKeyLearned", new { cancelled = true, timedOut = true });
            }
        });

        return new { learning = true, timeoutSeconds = 6 };
    }

    private object CancelLearnQamKey()
    {
        lock (_qamLearnLock)
        {
            _qamLearnCts?.Cancel();
            _qamLearnCts?.Dispose();
            _qamLearnCts = null;
        }
        _inputHub.CancelLearnQamKey();
        return new { learning = false };
    }

    private void OnQamKeyCaptured(uint modifiers, uint vk)
    {
        lock (_qamLearnLock)
        {
            if (_qamLearnCts is null)
            {
                return;
            }
        }

        uint cleanMods = modifiers & QamKeyLearnValidator.ValidModifierMask;
        if (vk == 0x1B && cleanMods == 0)
        {
            CancelLearnQamKey();
            BroadcastEvent("qamKeyLearned", new { cancelled = true, timedOut = false });
            return;
        }

        if (!QamKeyLearnValidator.TryValidateLearnedKey(cleanMods, vk, out string displayText, out string rejectReason))
        {
            BroadcastEvent("qamKeyLearned", new
            {
                cancelled = false,
                learned = false,
                rejected = true,
                reason = rejectReason
            });
            return;
        }

        CancelLearnQamKey();
        _settings.QamHotkey = new HotkeyBinding
        {
            Modifiers = cleanMods,
            VirtualKey = vk,
            DisplayText = displayText
        };
        _settingsStore.Save(_settings);
        _inputHub.UpdateSettings(_settings);
        BroadcastStateSnapshot();
        BroadcastEvent("qamKeyLearned", new
        {
            cancelled = false,
            learned = true,
            modifiers = cleanMods,
            virtualKey = vk,
            displayText
        });
    }

    private static string? FindNewlyPressedXInputTrigger(GamepadInputSnapshot prev, GamepadInputSnapshot cur)
    {
        if (!cur.Connected) return null;
        if (cur.LeftTrigger > 80 && prev.LeftTrigger <= 40) return "lt";
        if (cur.RightTrigger > 80 && prev.RightTrigger <= 40) return "rt";

        ushort newly = (ushort)(cur.Buttons & ~prev.Buttons);
        if (newly == 0) return null;

        return newly switch
        {
            _ when (newly & (ushort)XInputButtons.LeftShoulder) != 0 => "lb",
            _ when (newly & (ushort)XInputButtons.RightShoulder) != 0 => "rb",
            _ when (newly & (ushort)XInputButtons.LeftThumb) != 0 => "ls",
            _ when (newly & (ushort)XInputButtons.RightThumb) != 0 => "rs",
            _ when (newly & (ushort)XInputButtons.A) != 0 => "a",
            _ when (newly & (ushort)XInputButtons.B) != 0 => "b",
            _ when (newly & (ushort)XInputButtons.X) != 0 => "x",
            _ when (newly & (ushort)XInputButtons.Y) != 0 => "y",
            _ when (newly & (ushort)XInputButtons.Start) != 0 => "start",
            _ when (newly & (ushort)XInputButtons.Back) != 0 => "back",
            _ when (newly & (ushort)XInputButtons.DPadUp) != 0 => "dpad_up",
            _ when (newly & (ushort)XInputButtons.DPadDown) != 0 => "dpad_down",
            _ when (newly & (ushort)XInputButtons.DPadLeft) != 0 => "dpad_left",
            _ when (newly & (ushort)XInputButtons.DPadRight) != 0 => "dpad_right",
            _ => null
        };
    }

    private const string ElevatedStartupTaskName = "AllyDeck_AutoStart";

    private static void ApplyWindowsStartup(bool enabled, bool runAsAdmin = false)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            key?.DeleteValue("HandheldOpti", throwOnMissingValue: false);

            // 打包运行时用 appExecutionAlias（%LOCALAPPDATA%\Microsoft\WindowsApps\AllyDeck.exe）：
            // 路径不随包版本变化，且经别名启动的进程带包身份；便携版仍是 exe 实际路径。
            var exePath = PackageIdentity.ResolveSelfLaunchPath(Environment.ProcessPath);
            if (enabled && runAsAdmin && !string.IsNullOrWhiteSpace(exePath) && Win32Interop.IsCurrentProcessElevated())
            {
                // HKCU\Run cannot launch elevated apps without UAC prompts; register an ONLOGON HIGHEST task instead.
                if (TryRegisterElevatedStartupTask(exePath))
                {
                    key?.DeleteValue("AllyDeck", throwOnMissingValue: false);
                    return;
                }
            }

            if (Win32Interop.IsCurrentProcessElevated())
            {
                TryDeleteElevatedStartupTask();
            }

            if (key is null) return;
            if (enabled)
            {
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue("AllyDeck", $"\"{exePath}\" --minimized");
                }
            }
            else
            {
                key.DeleteValue("AllyDeck", throwOnMissingValue: false);
            }
        }
        catch
        {
            // Ignore restricted registry / task scheduler errors
        }
    }

    private static bool TryRegisterElevatedStartupTask(string exePath)
    {
        object? schedulerObj = null;
        try
        {
            // Use native in-process Task Scheduler 2.0 COM API instead of spawning schtasks.exe,
            // which triggers Windows Defender ML false positives (Trojan:Win32/Commando.C!ml).
            var schedulerType = Type.GetTypeFromProgID("Schedule.Service");
            if (schedulerType is null) return false;

            schedulerObj = Activator.CreateInstance(schedulerType);
            if (schedulerObj is null) return false;

            dynamic scheduler = schedulerObj;
            scheduler.Connect();
            dynamic rootFolder = scheduler.GetFolder("\\");

            // Skip redundant re-registration on every startup if the task already matches current exePath
            try
            {
                dynamic? existing = rootFolder.GetTask(ElevatedStartupTaskName);
                if (existing is not null && (bool)existing.Enabled && (int)existing.Definition.Principal.RunLevel == 1)
                {
                    dynamic actions = existing.Definition.Actions;
                    if ((int)actions.Count >= 1)
                    {
                        string? curPath = actions[1].Path as string;
                        string? curArgs = actions[1].Arguments as string;
                        if (string.Equals(curPath, exePath, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(curArgs, "--minimized", StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // Task does not exist yet; proceed to create
            }

            dynamic task = scheduler.NewTask(0);
            task.RegistrationInfo.Description = "HaloDeck Handheld Control Center";
            task.RegistrationInfo.Author = "AllyDeck";
            task.Principal.LogonType = 3; // TASK_LOGON_INTERACTIVE_TOKEN
            task.Principal.RunLevel = 1;  // TASK_RUNLEVEL_HIGHEST

            task.Settings.Enabled = true;
            task.Settings.DisallowStartIfOnBatteries = false;
            task.Settings.StopIfGoingOnBatteries = false;
            task.Settings.ExecutionTimeLimit = "PT0S";
            task.Settings.MultipleInstances = 2; // TASK_INSTANCES_IGNORE_NEW

            dynamic trigger = task.Triggers.Create(9); // TASK_TRIGGER_LOGON
            trigger.Enabled = true;

            dynamic action = task.Actions.Create(0); // TASK_ACTION_EXEC
            action.Path = exePath;
            action.Arguments = "--minimized";
            action.WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty;

            // TASK_CREATE_OR_UPDATE (6), TASK_LOGON_INTERACTIVE_TOKEN (3)
            rootFolder.RegisterTaskDefinition(ElevatedStartupTaskName, task, 6, null, null, 3, null);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (schedulerObj is not null && Marshal.IsComObject(schedulerObj))
            {
                Marshal.ReleaseComObject(schedulerObj);
            }
        }
    }

    private static void TryDeleteElevatedStartupTask()
    {
        object? schedulerObj = null;
        try
        {
            var schedulerType = Type.GetTypeFromProgID("Schedule.Service");
            if (schedulerType is null) return;

            schedulerObj = Activator.CreateInstance(schedulerType);
            if (schedulerObj is null) return;

            dynamic scheduler = schedulerObj;
            scheduler.Connect();
            dynamic rootFolder = scheduler.GetFolder("\\");
            rootFolder.DeleteTask(ElevatedStartupTaskName, 0);
        }
        catch
        {
            // Ignore when task does not exist
        }
        finally
        {
            if (schedulerObj is not null && Marshal.IsComObject(schedulerObj))
            {
                Marshal.ReleaseComObject(schedulerObj);
            }
        }
    }

    // ---------------- Decky-Style Community Plugin Host ----------------

    private List<InstalledPluginInfo> ListPluginsWithStatus()
    {
        var list = _pluginStore.ListPlugins();
        foreach (var p in list)
        {
            p.BackendRunning = p.HasBackend && _pluginHost.IsRunning(p.Id);
        }
        return list;
    }

    private async Task<object> InstallPluginZipAsync(JsonElement payload)
    {
        string? zipPath = payload.TryGetProperty("zipPath", out var zp) && zp.ValueKind == JsonValueKind.String
            ? zp.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(zipPath))
        {
            zipPath = await _dispatcher.InvokeAsync(() =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "选择 HaloDeck 社区插件包 (.zip)",
                    Filter = "HaloDeck 插件包 (*.zip)|*.zip|所有文件 (*.*)|*.*",
                    CheckFileExists = true,
                    Multiselect = false
                };
                ForegroundGuard.RequireAllowed("WebUiBridge.InstallPluginZipAsync.ShowDialog");
                return dlg.ShowDialog() == true ? dlg.FileName : null;
            });
        }

        if (string.IsNullOrWhiteSpace(zipPath))
        {
            return new { cancelled = true };
        }

        var installed = await Task.Run(() => _pluginStore.InstallFromZip(
            zipPath,
            enableAfterInstall: false,
            consentAccepted: false,
            beforeOverwrite: id => _pluginHost.StopPlugin(id)))
            .ConfigureAwait(false);
        _pluginHost.StopPlugin(installed.Id);
        BroadcastStateSnapshot();
        return new { ok = true, plugin = installed, message = $"已导入社区插件「{installed.Name}」v{installed.Version}，确认权限后即可启用" };
    }

    private async Task<object> InstallPluginFolderAsync(JsonElement payload)
    {
        string? folderPath = payload.TryGetProperty("folderPath", out var fp) && fp.ValueKind == JsonValueKind.String
            ? fp.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(folderPath))
        {
            folderPath = await _dispatcher.InvokeAsync(() =>
            {
                var dlg = new Microsoft.Win32.OpenFolderDialog
                {
                    Title = "选择未打包的 HaloDeck 插件目录（需包含 plugin.json）",
                    Multiselect = false
                };
                ForegroundGuard.RequireAllowed("WebUiBridge.InstallPluginFolderAsync.ShowDialog");
                return dlg.ShowDialog() == true ? dlg.FolderName : null;
            });
        }

        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return new { cancelled = true };
        }

        var installed = await Task.Run(() => _pluginStore.InstallFromDirectory(
            folderPath,
            enableAfterInstall: false,
            consentAccepted: false,
            beforeOverwrite: id => _pluginHost.StopPlugin(id)))
            .ConfigureAwait(false);
        _pluginHost.StopPlugin(installed.Id);
        BroadcastStateSnapshot();
        return new { ok = true, plugin = installed, message = $"已从本地目录同步插件「{installed.Name}」v{installed.Version}" };
    }

    private object OpenPluginDirectory(JsonElement payload)
    {
        string pluginId = payload.GetProperty("pluginId").GetString() ?? "";
        var plugin = _pluginStore.GetPlugin(pluginId)
                     ?? throw new InvalidOperationException($"未找到插件：{pluginId}");
        if (!Directory.Exists(plugin.RootDirectory))
        {
            throw new DirectoryNotFoundException($"插件目录不存在：{plugin.RootDirectory}");
        }
        ForegroundGuard.RequireAllowed("WebUiBridge.OpenPluginDirectory");
        Process.Start(new ProcessStartInfo
        {
            FileName = plugin.RootDirectory,
            UseShellExecute = true
        });
        return new { ok = true, path = plugin.RootDirectory };
    }

    private object RestartPluginBackend(JsonElement payload)
    {
        string pluginId = payload.GetProperty("pluginId").GetString() ?? "";
        var plugin = _pluginStore.GetPlugin(pluginId)
                     ?? throw new InvalidOperationException($"未找到插件：{pluginId}");
        _pluginHost.StopPlugin(plugin.Id);
        BroadcastStateSnapshot();
        return new { ok = true, message = $"已重启插件「{plugin.Name}」的独立后端进程（下次调用自动拉起）" };
    }

    // Game Bar 小组件首页的“开启 Armoury Crate SE”入口。
    // 用 Get-StartApps 按名称找开始菜单里的 Armoury Crate（拿到 AppUserModelID），再用 explorer.exe shell:AppsFolder\<AUMID> 启动；
    // 找不到时 available=false，前端隐藏这一行。探测结果缓存（装/卸 Armoury Crate 后重启 AllyDeck 生效）。
    private string? _armouryCrateAppId;
    private bool _armouryCrateProbed;

    private async Task<object> ArmouryCrateAsync(IUiChannel sender, JsonElement payload)
    {
        if (!_armouryCrateProbed)
        {
            _armouryCrateProbed = true;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -NonInteractive -Command \"(Get-StartApps | Where-Object { $_.Name -like '*Armoury Crate*' } | Select-Object -First 1).AppID\"",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    string output = await proc.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
                    await proc.WaitForExitAsync().ConfigureAwait(false);
                    string id = output.Trim();
                    if (id.Length > 0 && !id.Contains('\n')) _armouryCrateAppId = id;
                }
            }
            catch
            {
                // 探测失败视为未安装
            }
        }

        string action = (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("action", out var ap) ? ap.GetString() : null) ?? "probe";
        if (action == "launch" && _armouryCrateAppId != null)
        {
            if (!await CanRunForegroundActionAsync(sender, "WebUiBridge.ArmouryCrateAsync.Launch"))
                throw new InvalidOperationException("请先收起 Game Bar，再打开 Armoury Crate SE");
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "shell:AppsFolder\\" + _armouryCrateAppId,
                UseShellExecute = true
            });
        }
        return new { available = _armouryCrateAppId != null, launched = action == "launch" && _armouryCrateAppId != null };
    }

    private LosslessStatus LosslessSummarySafe(bool refresh = false)
    {
        try { return _lossless.GetStatus(refresh); }
        catch
        {
            BridgeLog.Write("lossless status: failed=true");
            return new(false, false, null, "", "", false, "DetectionFailed");
        }
    }

    private void PublishLosslessStatus() => BroadcastEvent("losslessStatusChanged", LosslessSummarySafe());

    private static async Task<bool> CanRunForegroundActionAsync(IUiChannel sender, string callSite)
    {
        if (sender is GameBarUiChannel widget && (!widget.IsOpen ||
            !await ForegroundGuard.WaitForGameBarDismissalAsync(widget.NavigationActive)))
            return false;
        return ForegroundGuard.TryAllow(callSite);
    }

    private async Task<LosslessToggleResult> LsToggleAsync(IUiChannel sender, JsonElement payload)
    {
        long? hwnd = null;
        if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("hwnd", out _))
            hwnd = MsReadHwnd(payload);
        if (!await CanRunForegroundActionAsync(sender, "WebUiBridge.LsToggleAsync"))
            return new(false, "none", "FocusFailed", "请先收起 Game Bar，再切换 Lossless 缩放", LosslessSummarySafe());

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(14));
        try
        {
            var result = await Task.Run(() => _lossless.ToggleAsync(hwnd, MsReadBool(payload, "ensureStart", false),
                _multiScreen, _dispatcher, timeout.Token));
            PublishLosslessStatus();
            return result;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            return new(false, "none", "ScalingTimeout", "等待 Lossless 缩放确认超时", LosslessSummarySafe());
        }
    }

    private sealed record ProbeStep(bool Attempted, bool Ok, string? ErrorCode = null);

    private async Task<object> RunLosslessProbeAsync(IUiChannel sender, JsonElement payload)
    {
        bool openIssue = MsReadBool(payload, "openIssue", true);
        string report = await Task.Run(() => LosslessProbe.Collect(_lossless));

        string? savedPath = null;
        ProbeStep file;
        try
        {
            savedPath = await Task.Run(() => LosslessProbe.Save(report));
            file = new(true, true);
        }
        catch { file = new(true, false, "ReportWriteFailed"); }

        ProbeStep clipboard;
        try
        {
            await _dispatcher.InvokeAsync(() => System.Windows.Clipboard.SetText(report));
            clipboard = new(true, true);
        }
        catch { clipboard = new(true, false, "ClipboardWriteFailed"); }

        ProbeStep browser = new(false, false);
        if (openIssue)
        {
            try
            {
                if (await CanRunForegroundActionAsync(sender, "WebUiBridge.RunLosslessProbeAsync.OpenBrowser"))
                {
                    using var process = Process.Start(new ProcessStartInfo(LosslessProbe.IssueUrl) { UseShellExecute = true });
                    browser = new(true, true);
                }
                else browser = new(true, false, "ForegroundBlocked");
            }
            catch { browser = new(true, false, "BrowserOpenFailed"); }
        }

        return new
        {
            ok = clipboard.Ok && file.Ok && (!browser.Attempted || browser.Ok),
            report = report.Length <= 3500 ? report : null,
            savedPath,
            clipboard,
            file,
            browser
        };
    }

    private object OpenExternalUrl(JsonElement payload)
    {
        string url = (payload.TryGetProperty("url", out var up) ? up.GetString() : null)?.Trim() ?? "";
        if (!PluginRegistryClient.IsAllowedHttpsUrl(url))
        {
            throw new ArgumentException("仅允许在默认浏览器中打开安全的 https:// 链接");
        }
        ForegroundGuard.RequireAllowed("WebUiBridge.OpenExternalUrl");
        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true
        });
        return new { ok = true, url };
    }

    private async Task<object> CheckAppUpdateAsync(JsonElement payload)
    {
        bool includePrerelease = payload.TryGetProperty("includePrerelease", out var pp) &&
                                 pp.ValueKind == JsonValueKind.True;
        var info = await _appUpdater.CheckForUpdateAsync(
            CurrentAppVersion,
            includePrerelease,
            mirrorPrefix: _settings.PluginDownloadMirrorPrefix).ConfigureAwait(false);
        _latestUpdateInfo = info;
        BroadcastStateSnapshot();
        return new
        {
            ok = true,
            update = info,
            message = info.HasUpdate
                ? $"发现新版本 v{info.LatestVersion}{(info.IsPrerelease ? "（测试版）" : "")}"
                : $"当前 v{info.CurrentVersion} 已是最新版本"
        };
    }

    private async Task<object> DownloadAndApplyAppUpdateAsync(JsonElement payload)
    {
        bool includePrerelease = payload.TryGetProperty("includePrerelease", out var pp) &&
                                 pp.ValueKind == JsonValueKind.True;
        string mirrorPrefix = _settings.PluginDownloadMirrorPrefix;

        if (!_appUpdater.SelfUpdateSupported)
        {
            // MSIX 打包运行：安装目录只读，不走原地替换 exe 的流程，只打开 Release 页面。
            string url = _latestUpdateInfo?.HtmlUrl is { Length: > 0 } html && PluginRegistryClient.IsAllowedHttpsUrl(html)
                ? html
                : AppUpdateService.ReleasesPageUrl;
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch
            {
                // Browser launch failure is surfaced through the message below
            }
            BroadcastEvent("appUpdateProgress", new { version = "", percent = 0.0, status = "idle" });
            return new
            {
                ok = false,
                packaged = true,
                url,
                message = "MSIX 安装版不支持一键原地更新：已打开 Release 页面，下载新的 .msix 双击覆盖安装即可（配置会保留）"
            };
        }

        return await Task.Run<object>(async () =>
        {
            await _appUpdateGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var info = _latestUpdateInfo;
                if (info is null || !info.HasUpdate || string.IsNullOrWhiteSpace(info.DownloadUrl))
                {
                    info = await _appUpdater.CheckForUpdateAsync(
                        CurrentAppVersion,
                        includePrerelease,
                        mirrorPrefix: mirrorPrefix).ConfigureAwait(false);
                    _latestUpdateInfo = info;
                }
                if (!info.HasUpdate || string.IsNullOrWhiteSpace(info.DownloadUrl))
                {
                    BroadcastEvent("appUpdateProgress", new { version = "", percent = 0.0, status = "idle" });
                    return new { ok = false, message = "当前已是最新版本或未找到便携包附件" };
                }

                string targetDir = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                // Verify target directory is writable before downloading ~70MB
                try
                {
                    string probe = Path.Combine(targetDir, $".update_probe_{Guid.NewGuid():N}");
                    File.WriteAllText(probe, "ok");
                    File.Delete(probe);
                }
                catch
                {
                    throw new InvalidOperationException("当前安装目录无写入权限，请点击「查看更新说明」前往 GitHub 手动下载覆盖");
                }

                BroadcastEvent("appUpdateProgress", new { version = info.LatestVersion, percent = 0.0, status = "downloading" });
                var progress = new ThrottledProgress(pct =>
                {
                    BroadcastEvent("appUpdateProgress", new { version = info.LatestVersion, percent = Math.Round(pct, 1), status = "downloading" });
                });

                var staged = await _appUpdater.DownloadAndStageUpdateAsync(
                    info,
                    mirrorPrefix: mirrorPrefix,
                    progress: progress).ConfigureAwait(false);

                BroadcastEvent("appUpdateProgress", new { version = info.LatestVersion, percent = 100.0, status = "applying" });

                string updaterScript = AppUpdateService.WritePortableUpdaterScript(staged, targetDir, Environment.ProcessId);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{updaterScript}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });

                SuppressHardwareCleanupOnDispose = true;
                _ = Task.Run(async () =>
                {
                    await Task.Delay(350).ConfigureAwait(false);
                    if (RequestExitForRelaunch is { } exitHandler)
                    {
                        exitHandler.Invoke();
                    }
                    else
                    {
                        await _dispatcher.InvokeAsync(() => System.Windows.Application.Current?.Shutdown());
                    }
                });

                return new
                {
                    ok = true,
                    version = info.LatestVersion,
                    verifiedSha256 = staged.VerifiedSha256,
                    message = $"v{info.LatestVersion} 校验通过，正在重启并原地更新..."
                };
            }
            catch
            {
                BroadcastEvent("appUpdateProgress", new { version = "", percent = 0.0, status = "idle" });
                throw;
            }
            finally
            {
                _appUpdateGate.Release();
            }
        }).ConfigureAwait(false);
    }

    private object UpdatePluginPreferences(JsonElement payload)
    {
        if (payload.TryGetProperty("pluginDownloadMirrorPrefix", out var mp) && mp.ValueKind == JsonValueKind.String)
        {
            _settings.PluginDownloadMirrorPrefix = PluginRegistryClient.NormalizeMirrorPrefix(mp.GetString());
        }
        if (payload.TryGetProperty("pluginDeveloperMode", out var dm) && (dm.ValueKind == JsonValueKind.True || dm.ValueKind == JsonValueKind.False))
        {
            _settings.PluginDeveloperMode = dm.GetBoolean();
        }
        _settingsStore.Save(_settings);
        BroadcastStateSnapshot();
        return new
        {
            ok = true,
            pluginDownloadMirrorPrefix = _settings.PluginDownloadMirrorPrefix,
            pluginDeveloperMode = _settings.PluginDeveloperMode
        };
    }

    private object SetDownloadMirror(JsonElement payload)
    {
        string raw = string.Empty;
        if (payload.ValueKind == JsonValueKind.Object)
        {
            if (payload.TryGetProperty("prefix", out var p) && p.ValueKind == JsonValueKind.String)
            {
                raw = p.GetString() ?? string.Empty;
            }
            else if (payload.TryGetProperty("preset", out var pr) && pr.ValueKind == JsonValueKind.String)
            {
                raw = pr.GetString() ?? string.Empty;
            }
            else if (payload.TryGetProperty("pluginDownloadMirrorPrefix", out var mp) && mp.ValueKind == JsonValueKind.String)
            {
                raw = mp.GetString() ?? string.Empty;
            }
        }

        string normalized = PluginRegistryClient.NormalizeMirrorPrefix(raw);
        _settings.PluginDownloadMirrorPrefix = normalized;
        _settingsStore.Save(_settings);
        BroadcastStateSnapshot();
        return new
        {
            ok = true,
            pluginDownloadMirrorPrefix = normalized
        };
    }

    private object BuildDiagnosticReport()
    {
        var sys = _latestSystemState ?? _systemControl.GetState(targetPid: ResolveTargetRenderPid());
        var hw = sys.HardwareService;
        var gpd = _gpdController.CachedConfig;
        var profile = DetectCurrentDeviceProfile(sys);
        int dedicatedVramMb = DxgiVramDetector.TryDetectDedicatedVramMb();
        if (dedicatedVramMb <= 0)
        {
            dedicatedVramMb = sys.VramTotalMb;
        }

        string userDataDir = HaloDeckPaths.ResolveAppDataRoot();
        string logsDir = HaloDeckPaths.ResolveLogsDirectory();

        var input = new DiagnosticReportInput
        {
            AppVersion = CurrentAppVersion,
            IsElevated = Win32Interop.IsCurrentProcessElevated(),
            OsVersion = Environment.OSVersion.VersionString,
            DisplayModel = profile.DisplayModel,
            DmiBoard = profile.DmiBoard,
            GpuName = profile.FullGpuName,
            CompatModeLabel = profile.CompatModeLabel,
            CpuName = sys.CpuName ?? string.Empty,
            DedicatedVramMb = dedicatedVramMb,
            TotalRamGb = sys.TotalRamGb,
            ScreenWidth = sys.ScreenWidth,
            ScreenHeight = sys.ScreenHeight,
            RefreshRateHz = sys.RefreshRateHz,
            IsDynamicRefreshRate = sys.IsDynamicRefreshRate,
            HardwareServiceRunning = hw.ServiceRunning,
            HardwareDaemonVersion = hw.DaemonVersion,
            SmuReady = hw.SmuReady,
            EcReady = hw.EcReady,
            CurrentTdpWatts = _settings.CurrentTdpWatts,
            HwStapmLimitWatts = hw.HwStapmLimitWatts,
            FanMode = _settings.FanMode,
            FanRpm = hw.FanRpm,
            GpdConnected = gpd?.Connected ?? false,
            GpdFirmwareX = gpd?.FirmwareX ?? string.Empty,
            GpdFirmwareK = gpd?.FirmwareK ?? string.Empty,
            InterceptPhysicalMenuButton = _settings.InterceptPhysicalMenuButton,
            InterceptGuideMenuButton = _settings.InterceptGuideMenuButton,
            ActiveOptiScalerSlot = _settings.ActiveOptiScalerSlot,
            DownloadMirrorPrefix = _settings.PluginDownloadMirrorPrefix,
            UserDataDirectory = userDataDir,
            LogsDirectory = logsDir,
            Components = _componentManager.GetComponents()
                .Select(c => new DiagnosticComponentEntry
                {
                    Name = c.DisplayName,
                    Installed = c.IsInstalled,
                    Version = c.InstalledVersion ?? string.Empty
                })
                .ToList(),
            Plugins = ListPluginsWithStatus()
                .Select(p => new DiagnosticPluginEntry
                {
                    Id = p.Id,
                    Name = p.Name,
                    Version = p.Version,
                    Enabled = p.Enabled,
                    IsValid = p.IsValid
                })
                .ToList(),
            HardwareProbeSummary = GpdBoardHardwareCatalog.FormatProbeReport(CollectHardwareCompatProbe(sys)),
            UpdateLogTail = DiagnosticReportBuilder.ReadUpdateLogTail()
        };

        string report = DiagnosticReportBuilder.Build(input);
        return new
        {
            ok = true,
            report,
            dedicatedVramMb,
            logsDirectory = logsDir,
            userDataDirectory = userDataDir
        };
    }

    private Task<object> RunHardwareCompatProbeAsync()
    {
        return Task.Run<object>(() =>
        {
            var sys = _latestSystemState ?? _systemControl.GetState(targetPid: ResolveTargetRenderPid());
            var probe = CollectHardwareCompatProbe(sys);
            string report = GpdBoardHardwareCatalog.FormatProbeReport(probe);
            return new
            {
                ok = true,
                probe,
                report
            };
        });
    }

    private HardwareCompatProbeResult CollectHardwareCompatProbe(SystemControlState sys)
    {
        string dmiMfg = _systemControl.DmiManufacturer;
        string dmiProd = _systemControl.DmiProductName;
        string dmiBoard = _systemControl.DmiBaseboardProduct;
        string dmiBoardVer = string.Empty;
        string dmiBiosVer = string.Empty;
        try
        {
            using var biosKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (biosKey is not null)
            {
                if (string.IsNullOrWhiteSpace(dmiMfg)) dmiMfg = (biosKey.GetValue("SystemManufacturer") as string ?? "").Trim();
                if (string.IsNullOrWhiteSpace(dmiProd)) dmiProd = (biosKey.GetValue("SystemProductName") as string ?? "").Trim();
                if (string.IsNullOrWhiteSpace(dmiBoard)) dmiBoard = (biosKey.GetValue("BaseBoardProduct") as string ?? "").Trim();
                dmiBoardVer = (biosKey.GetValue("BaseBoardVersion") as string ?? "").Trim();
                dmiBiosVer = (biosKey.GetValue("BIOSVersion") as string ?? "").Trim();
            }
        }
        catch { }

        var expectedSpec = GpdBoardHardwareCatalog.Match(dmiMfg, dmiProd, dmiBoard, dmiBoardVer);
        var ecProbe = _systemControl.HardwareClient.ProbeReadOnlyEc(expectedSpec);
        var hidList = _gpdController.ProbeAllGpdHidInterfaces();
        var gpd = _gpdController.CachedConfig;
        var hw = sys.HardwareService;
        var gyroStatus = _gyroService.GetStatus();

        return new HardwareCompatProbeResult
        {
            AppVersion = CurrentAppVersion,
            OsVersion = Environment.OSVersion.VersionString,
            DmiManufacturer = dmiMfg,
            DmiProductName = dmiProd,
            DmiBaseBoardProduct = dmiBoard,
            DmiBaseBoardVersion = dmiBoardVer,
            DmiBiosVersion = dmiBiosVer,
            CpuName = sys.CpuName ?? string.Empty,
            GpuName = _systemControl.GpuAdapterName ?? string.Empty,
            PawnIoInstalled = hw.PawnIoInstalled || File.Exists(@"C:\Program Files\PawnIO\PawnIOLib.dll"),
            HardwareServiceRunning = hw.ServiceRunning,
            HardwareDaemonVersion = hw.DaemonVersion,
            SmuReady = hw.SmuReady,
            HwStapmLimitWatts = hw.HwStapmLimitWatts,
            GyroSensorAvailable = gyroStatus.SensorAvailable,
            GyroSensorDetail = string.IsNullOrWhiteSpace(gyroStatus.SensorName)
                ? string.Empty
                : (gyroStatus.SampleRateHz > 0 ? $"{gyroStatus.SensorName} @ {gyroStatus.SampleRateHz}Hz" : gyroStatus.SensorName),
            GpdFirmwareX = gpd?.FirmwareX ?? string.Empty,
            GpdFirmwareK = gpd?.FirmwareK ?? string.Empty,
            EcProbe = ecProbe,
            HidDevices = hidList
        };
    }

    private static object OpenDirectorySafe(string directoryPath)
    {
        Directory.CreateDirectory(directoryPath);
        ForegroundGuard.RequireAllowed("WebUiBridge.OpenDirectorySafe");
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{directoryPath}\"",
            UseShellExecute = true
        });
        return new { ok = true, opened = true, path = directoryPath };
    }

    private object OpenLogsDirectory() => OpenDirectorySafe(HaloDeckPaths.ResolveLogsDirectory());

    private object OpenUserDataDirectory() => OpenDirectorySafe(HaloDeckPaths.ResolveAppDataRoot());

    private object OpenComponentsDirectory() => OpenDirectorySafe(_componentManager.ComponentsRoot);

    private object SetPluginEnabled(JsonElement payload)
    {
        string pluginId = payload.GetProperty("pluginId").GetString() ?? "";
        bool enabled = payload.GetProperty("enabled").GetBoolean();
        bool consent = payload.TryGetProperty("consentAccepted", out var cp) && cp.GetBoolean();

        Guid? revision = null;
        if (enabled && consent)
        {
            if (!payload.TryGetProperty("installRevision", out var rp) || !rp.TryGetGuid(out Guid parsed))
                throw new ArgumentException("请重新打开插件权限确认");
            revision = parsed;
        }
        var updated = _pluginStore.SetEnabled(pluginId, enabled, consent, revision);
        if (!enabled)
        {
            _pluginHost.StopPlugin(updated.Id);
        }

        updated.BackendRunning = updated.HasBackend && _pluginHost.IsRunning(updated.Id);
        NotifyWindowBackdropChanged();
        BroadcastStateSnapshot();
        return new { ok = true, plugin = updated };
    }

    private object UninstallPlugin(JsonElement payload)
    {
        string pluginId = payload.GetProperty("pluginId").GetString() ?? "";
        bool deleteData = payload.TryGetProperty("deleteData", out var dp) && dp.GetBoolean();
        _pluginHost.StopPlugin(pluginId);
        _pluginStore.Uninstall(pluginId, deleteData);
        NotifyWindowBackdropChanged();
        BroadcastStateSnapshot();
        return new { ok = true };
    }

    private object OpenPluginsFolder()
    {
        Directory.CreateDirectory(_pluginStore.PluginsRoot);
        ForegroundGuard.RequireAllowed("WebUiBridge.OpenPluginsFolder");
        Process.Start(new ProcessStartInfo
        {
            FileName = _pluginStore.PluginsRoot,
            UseShellExecute = true
        });
        return new { ok = true, path = _pluginStore.PluginsRoot };
    }

    private object GetPluginLogs(JsonElement payload)
    {
        string pluginId = payload.GetProperty("pluginId").GetString() ?? "";
        return new
        {
            pluginId,
            running = _pluginHost.IsRunning(pluginId),
            logs = _pluginHost.GetRecentLogs(pluginId)
        };
    }

    private async Task<object> FetchPluginStoreAsync()
    {
        bool communityIndexEnabled = _settings.EnableCommunityPluginIndex;
        var catalogs = await _pluginRegistry.FetchAllCatalogsAsync(_settings.PluginStoreUrls, communityIndexEnabled).ConfigureAwait(false);

        // Apply official store kill-switch revocations (if any) immediately to local installed plugins
        var officialRevokedIds = catalogs
            .Where(c => c.IsOfficial && c.RevokedIds is { Count: > 0 })
            .SelectMany(c => c.RevokedIds)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var revokedSet = new HashSet<string>(officialRevokedIds, StringComparer.OrdinalIgnoreCase);
        var newlyRevoked = _pluginStore.ApplyStoreRevocations(officialRevokedIds);
        if (newlyRevoked.Count > 0)
        {
            foreach (string id in newlyRevoked)
            {
                _pluginHost.StopPlugin(id);
            }
            BroadcastStateSnapshot();
        }

        var installedMap = _pluginStore.ListPlugins()
            .Where(p => p.IsValid)
            .ToDictionary(p => p.Id, p => p, StringComparer.OrdinalIgnoreCase);

        var items = new List<object>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var cat in catalogs)
        {
            foreach (var p in cat.Plugins)
            {
                if (!seenIds.Add(p.Id)) continue;
                installedMap.TryGetValue(p.Id, out var inst);
                bool hasUpdate = inst is not null && PluginRegistryClient.IsNewerVersion(p.Version, inst.Version);
                bool isRevoked = revokedSet.Contains(p.Id);
                items.Add(new
                {
                    id = p.Id,
                    name = p.Name,
                    version = p.Version,
                    author = p.Author,
                    description = p.Description,
                    homepage = p.Homepage,
                    category = p.Category,
                    mount = p.Mount,
                    permissions = p.Permissions,
                    zipUrl = p.ZipUrl,
                    sha256 = p.Sha256,
                    sourceRepo = p.SourceRepo,
                    sourceCommit = p.SourceCommit,
                    sourceName = p.SourceName,
                    isOfficialSource = p.IsOfficialSource,
                    isCommunityIndex = p.IsCommunityIndex,
                    communityWarning = p.CommunityWarning,
                    isInstalled = inst is not null,
                    installedVersion = inst?.Version,
                    hasUpdate,
                    isRevoked
                });
            }
        }

        return new
        {
            communityIndexEnabled,
            revokedIds = officialRevokedIds,
            sources = catalogs.Select(c => new
            {
                storeName = c.StoreName,
                description = c.Description,
                sourceUrl = c.SourceUrl,
                isOfficial = c.IsOfficial,
                isCommunityIndex = c.IsCommunityIndex,
                communityWarning = c.CommunityWarning,
                count = c.Plugins.Count,
                error = c.Error
            }).ToList(),
            items
        };
    }

    private async Task<object> InstallPluginFromUrlAsync(JsonElement payload)
    {
        string url = payload.TryGetProperty("url", out var up) ? (up.GetString() ?? "") : "";
        string? sha256 = payload.TryGetProperty("sha256", out var sp) && sp.ValueKind == JsonValueKind.String
            ? sp.GetString()
            : null;
        string label = payload.TryGetProperty("name", out var np) && np.ValueKind == JsonValueKind.String
            ? (np.GetString() ?? url)
            : url;
        string mirrorPrefix = _settings.PluginDownloadMirrorPrefix;

        return await Task.Run<object>(async () =>
        {
            await _pluginInstallGate.WaitAsync().ConfigureAwait(false);
            try
            {
                BroadcastEvent("pluginDownloadProgress", new { label, percent = 0.0, status = "downloading" });
                var progress = new ThrottledProgress(pct =>
                {
                    BroadcastEvent("pluginDownloadProgress", new { label, percent = Math.Round(pct, 1), status = "downloading" });
                });

                var installed = await _pluginRegistry.DownloadAndInstallAsync(
                    _pluginStore,
                    url,
                    sha256,
                    progress,
                    mirrorPrefix: mirrorPrefix,
                    beforeOverwrite: id => _pluginHost.StopPlugin(id)).ConfigureAwait(false);

                _pluginHost.StopPlugin(installed.Id);
                BroadcastEvent("pluginDownloadProgress", new { label, percent = 100.0, status = "done" });
                BroadcastStateSnapshot();
                return new
                {
                    ok = true,
                    plugin = installed,
                    message = installed.Enabled
                        ? $"已更新插件「{installed.Name}」至 v{installed.Version}"
                        : $"已安装插件「{installed.Name}」v{installed.Version}，请在「已安装」页确认权限后启用"
                };
            }
            catch
            {
                BroadcastEvent("pluginDownloadProgress", new { label, percent = 0.0, status = "done" });
                throw;
            }
            finally
            {
                _pluginInstallGate.Release();
            }
        }).ConfigureAwait(false);
    }

    private async Task<object> UpdateAllPluginsAsync()
    {
        var storeUrls = _settings.PluginStoreUrls.ToList();
        bool includeCommunityIndex = _settings.EnableCommunityPluginIndex;
        string mirrorPrefix = _settings.PluginDownloadMirrorPrefix;

        return await Task.Run<object>(async () =>
        {
            var catalogs = await _pluginRegistry.FetchAllCatalogsAsync(storeUrls, includeCommunityIndex).ConfigureAwait(false);
            var officialRevoked = new HashSet<string>(
                catalogs.Where(c => c.IsOfficial && c.RevokedIds is { Count: > 0 }).SelectMany(c => c.RevokedIds),
                StringComparer.OrdinalIgnoreCase);

            var installedMap = _pluginStore.ListPlugins()
                .Where(p => p.IsValid)
                .ToDictionary(p => p.Id, p => p, StringComparer.OrdinalIgnoreCase);

            var targets = new List<PluginStoreCatalogItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cat in catalogs)
            {
                foreach (var p in cat.Plugins)
                {
                    if (!seen.Add(p.Id)) continue;
                    if (officialRevoked.Contains(p.Id)) continue;
                    if (installedMap.TryGetValue(p.Id, out var inst) &&
                        PluginRegistryClient.IsNewerVersion(p.Version, inst.Version))
                    {
                        targets.Add(p);
                    }
                }
            }

            if (targets.Count == 0)
            {
                return new { ok = true, updatedCount = 0, failedCount = 0, escalatedIds = Array.Empty<string>(), message = "所有已安装插件均已是最新版本" };
            }

            int updatedCount = 0;
            int failedCount = 0;
            var escalatedIds = new List<string>();
            var errors = new List<string>();

            await _pluginInstallGate.WaitAsync().ConfigureAwait(false);
            try
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    var item = targets[i];
                    string label = $"({i + 1}/{targets.Count}) {item.Name}";
                    BroadcastEvent("pluginDownloadProgress", new { label, percent = 0.0, status = "downloading" });
                    try
                    {
                        var progress = new ThrottledProgress(pct =>
                        {
                            BroadcastEvent("pluginDownloadProgress", new { label, percent = Math.Round(pct, 1), status = "downloading" });
                        });
                        var installed = await _pluginRegistry.DownloadAndInstallAsync(
                            _pluginStore,
                            item.ZipUrl,
                            item.Sha256,
                            progress,
                            mirrorPrefix: mirrorPrefix,
                            beforeOverwrite: id => _pluginHost.StopPlugin(id)).ConfigureAwait(false);
                        _pluginHost.StopPlugin(installed.Id);
                        updatedCount++;
                        if (!installed.ConsentAccepted || (installed.HasBackend && !installed.BackendConsentAccepted))
                        {
                            escalatedIds.Add(installed.Id);
                        }
                    }
                    catch (Exception ex)
                    {
                        failedCount++;
                        errors.Add($"{item.Name}: {ex.Message}");
                    }
                }
                BroadcastEvent("pluginDownloadProgress", new { label = "更新完成", percent = 100.0, status = "done" });
                BroadcastStateSnapshot();
            }
            finally
            {
                _pluginInstallGate.Release();
            }

            string msg = failedCount == 0
                ? (escalatedIds.Count > 0
                    ? $"已更新 {updatedCount} 个插件（其中 {escalatedIds.Count} 个因新增权限已自动暂停，请在「已安装」页重新确认）"
                    : $"已全部更新完成（共 {updatedCount} 个插件）")
                : $"更新完成：成功 {updatedCount} 个，失败 {failedCount} 个（{string.Join("；", errors.Take(2))}）";

            return new { ok = failedCount == 0, updatedCount, failedCount, escalatedIds, errors, message = msg };
        }).ConfigureAwait(false);
    }

    private object AddPluginStoreUrl(JsonElement payload)
    {
        string url = (payload.TryGetProperty("url", out var up) ? up.GetString() : null)?.Trim() ?? "";
        if (!PluginRegistryClient.IsAllowedHttpsUrl(url))
        {
            throw new ArgumentException("商店源地址必须为合法的 https:// JSON 链接");
        }

        _settings.PluginStoreUrls ??= new List<string>();
        if (!_settings.PluginStoreUrls.Any(u => string.Equals(u, url, StringComparison.OrdinalIgnoreCase)))
        {
            _settings.PluginStoreUrls.Add(url);
            _settingsStore.Save(_settings);
            BroadcastStateSnapshot();
        }
        return new { ok = true, urls = _settings.PluginStoreUrls };
    }

    private object RemovePluginStoreUrl(JsonElement payload)
    {
        string url = (payload.TryGetProperty("url", out var up) ? up.GetString() : null)?.Trim() ?? "";
        _settings.PluginStoreUrls?.RemoveAll(u => string.Equals(u, url, StringComparison.OrdinalIgnoreCase));
        _settingsStore.Save(_settings);
        BroadcastStateSnapshot();
        return new { ok = true, urls = _settings.PluginStoreUrls ?? new List<string>() };
    }

    private object SetCommunityPluginIndex(JsonElement payload)
    {
        bool enabled = payload.TryGetProperty("enabled", out var ep) && ep.ValueKind == JsonValueKind.True;
        _settings.EnableCommunityPluginIndex = enabled;
        _settingsStore.Save(_settings);
        BroadcastStateSnapshot();
        return new { ok = true, enabled = _settings.EnableCommunityPluginIndex };
    }

    private async Task<object?> DispatchPluginHostApiAsync(JsonElement payload)
    {
        string pluginId = payload.GetProperty("pluginId").GetString() ?? "";
        string action = payload.GetProperty("action").GetString() ?? "";
        JsonElement args = payload.TryGetProperty("args", out var ap) ? ap : default;

        var plugin = _pluginStore.GetPlugin(pluginId)
                     ?? throw new InvalidOperationException($"未知插件：{pluginId}");
        if (!plugin.Enabled || !plugin.IsValid)
        {
            throw new InvalidOperationException($"插件 {plugin.Name} 当前未启用或未通过校验");
        }

        static void RequirePerm(InstalledPluginInfo p, string perm)
        {
            if (!p.Manifest.HasPermission(perm))
            {
                throw new UnauthorizedAccessException($"插件 {p.Id} 未声明必需权限 \"{perm}\"");
            }
        }

        switch (action)
        {
            case "getContext":
                return new
                {
                    pluginId = plugin.Id,
                    pluginName = plugin.Name,
                    pluginVersion = plugin.Version,
                    permissions = plugin.Permissions,
                    theme = _settings.UiTheme,
                    layout = _settings.UiLayout,
                    language = EffectiveLanguage,
                    haloDeckVersion = typeof(WebUiBridge).Assembly.GetName().Version?.ToString(3) ?? "0.6.2",
                    isElevated = Win32Interop.IsCurrentProcessElevated()
                };

            case "getGames":
                RequirePerm(plugin, "games:read");
                return _cachedGames.Select(ProjectPluginGameSummary).ToList();

            case "getRunningGame":
                RequirePerm(plugin, "games:read");
                return _runningGame is { IsCurrentlyRunning: true } rg ? ProjectPluginGameSummary(rg) : null;

            case "getTelemetry":
                RequirePerm(plugin, "telemetry:read");
                var sys = LatestSystemState;
                return new
                {
                    currentFps = sys.CurrentFps,
                    frameTimeMs = sys.FrameTimeMs,
                    apuPowerWatts = sys.ApuPowerWatts,
                    targetTdpWatts = _settings.CurrentTdpWatts,
                    gpuUsagePercent = sys.GpuUsagePercent,
                    gfxClockMhz = sys.GfxClockMhz,
                    gpuTempC = sys.GpuTempC,
                    cpuUsagePercent = sys.CpuUsagePercent,
                    cpuClockMhz = sys.CpuClockMhz,
                    cpuTempC = sys.CpuTempC,
                    vramUsedMb = sys.VramUsedMb,
                    vramTotalMb = sys.VramTotalMb,
                    usedRamGb = sys.UsedRamGb,
                    fanRpm = sys.HardwareService.EcReady ? sys.HardwareService.FanRpm : 0,
                    batteryPercent = sys.BatteryPercent,
                    isAcOnline = sys.IsAcOnline,
                    refreshRateHz = sys.RefreshRateHz,
                    screenWidth = sys.ScreenWidth,
                    screenHeight = sys.ScreenHeight
                };

            case "storageGet":
                RequirePerm(plugin, "storage");
                string getKey = args.GetProperty("key").GetString() ?? "";
                return new { value = _pluginStore.StorageGet(plugin.Id, getKey) };

            case "storageSet":
                RequirePerm(plugin, "storage");
                string setKey = args.GetProperty("key").GetString() ?? "";
                JsonElement setVal = args.TryGetProperty("value", out var vp) ? vp : default;
                _pluginStore.StorageSet(plugin.Id, setKey, setVal);
                return new { ok = true };

            case "storageRemove":
                RequirePerm(plugin, "storage");
                string delKey = args.GetProperty("key").GetString() ?? "";
                _pluginStore.StorageRemove(plugin.Id, delKey);
                return new { ok = true };

            case "openDataFolder":
                RequirePerm(plugin, "shell:openFolder");
                string dataDir = _pluginStore.EnsurePluginDataDirectory(plugin.Id);
                ForegroundGuard.RequireAllowed("WebUiBridge.PluginHostApi.OpenDataFolder");
                Process.Start(new ProcessStartInfo { FileName = dataDir, UseShellExecute = true });
                return new { ok = true };

            case "openUrl":
            {
                RequirePerm(plugin, "shell:openUrl");
                string targetUrl = args.TryGetProperty("url", out var urlProp) ? (urlProp.GetString() ?? "").Trim() : "";
                if (!PluginRegistryClient.IsAllowedHttpsUrl(targetUrl))
                {
                    throw new ArgumentException("仅允许打开安全的 https:// 外部链接");
                }
                ForegroundGuard.RequireAllowed("WebUiBridge.PluginHostApi.OpenUrl");
                Process.Start(new ProcessStartInfo { FileName = targetUrl, UseShellExecute = true });
                return new { ok = true, url = targetUrl };
            }

            case "themeApply":
            {
                RequirePerm(plugin, "ui:theme");
                var vars = new Dictionary<string, string>(StringComparer.Ordinal);
                if (args.TryGetProperty("variables", out var vpObj) && vpObj.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in vpObj.EnumerateObject())
                    {
                        if (prop.Value.ValueKind == JsonValueKind.String)
                        {
                            vars[prop.Name] = prop.Value.GetString() ?? "";
                        }
                    }
                }
                var applied = _pluginStore.SetThemeOverride(plugin.Id, vars);
                NotifyWindowBackdropChanged();
                BroadcastEvent("pluginThemeUpdated", applied);
                return new { ok = true, activePluginTheme = applied, windowBackdrop = CurrentWindowBackdrop.ToString() };
            }

            case "themeReset":
                RequirePerm(plugin, "ui:theme");
                _pluginStore.ClearThemeOverride(plugin.Id);
                NotifyWindowBackdropChanged();
                BroadcastEvent("pluginThemeUpdated", new { pluginId = "", variables = new Dictionary<string, string>() });
                return new { ok = true, windowBackdrop = CurrentWindowBackdrop.ToString() };

            case "sendKey":
                RequirePerm(plugin, "input:sendKey");
                ushort vk = args.TryGetProperty("vk", out var vkp) ? (ushort)vkp.GetInt32() : (ushort)0x2D;
                // Strict allowlist: menu/function keys only (Insert, Home, End, F1..F12)
                if (vk is not (0x2D or 0x24 or 0x23 or (>= 0x70 and <= 0x7B)))
                {
                    throw new UnauthorizedAccessException($"不允许插件发送该虚拟键码 (0x{vk:X2})");
                }
                await Win32Interop.SendKeyHoldAsync(vk, _settings.InsertHoldDurationMs).ConfigureAwait(false);
                return new { ok = true, vk };

            case "backendCall":
                RequirePerm(plugin, "backend");
                string method = args.GetProperty("method").GetString() ?? "";
                if (string.IsNullOrWhiteSpace(method))
                {
                    throw new ArgumentException("缺少后端调用方法名 method");
                }
                JsonElement? callParams = args.TryGetProperty("params", out var pp) ? pp : null;
                int timeoutMs = args.TryGetProperty("timeoutMs", out var tp) && tp.ValueKind == JsonValueKind.Number
                    ? tp.GetInt32()
                    : 30000;
                var ctx = BuildPluginBackendContext(plugin);
                return await _pluginHost.CallAsync(plugin, method, callParams, ctx, timeoutMs).ConfigureAwait(false);

            default:
                throw new InvalidOperationException($"未知插件宿主 API：{action}");
        }
    }

    private object BuildPluginBackendContext(InstalledPluginInfo plugin)
    {
        return new
        {
            pluginId = plugin.Id,
            pluginDataDir = _pluginStore.EnsurePluginDataDirectory(plugin.Id),
            runningGame = plugin.Manifest.HasPermission("games:read") && _runningGame is { IsCurrentlyRunning: true } rg
                ? ProjectPluginGameSummary(rg)
                : null
        };
    }

    private static object ProjectPluginGameSummary(GameEntry g) => new
    {
        id = g.Id,
        title = g.Title,
        platform = g.Platform.ToString(),
        engine = g.Engine.ToString(),
        installDirectory = g.InstallDirectory,
        targetRenderDirectory = g.TargetRenderDirectory,
        mainExecutablePath = g.MainExecutablePath,
        isCurrentlyRunning = g.IsCurrentlyRunning,
        runningPid = g.RunningPid,
        antiCheat = new
        {
            hasAntiCheat = g.AntiCheat.HasAntiCheat,
            riskLevel = g.AntiCheat.RiskLevel.ToString(),
            detectedSystems = g.AntiCheat.DetectedSystems
        }
    };

    private void DispatchPluginGameLifecycleTransitions(GameEntry? currentRunning)
    {
        string? curId = currentRunning is { IsCurrentlyRunning: true } ? currentRunning.Id : null;
        if (string.Equals(curId, _lastPluginRunningGameId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var prevGame = _lastPluginRunningGame;
        _lastPluginRunningGameId = curId;
        _lastPluginRunningGame = curId is not null ? currentRunning : null;

        List<InstalledPluginInfo> plugins;
        try
        {
            plugins = _pluginStore.ListPlugins()
                .Where(p => p.Enabled && p.IsValid && p.Manifest.HasPermission("events:game"))
                .ToList();
        }
        catch
        {
            return;
        }

        if (plugins.Count == 0) return;

        if (prevGame is not null)
        {
            object stoppedPayload = ProjectPluginGameSummary(prevGame);
            foreach (var p in plugins)
            {
                BroadcastEvent("pluginEvent", new { pluginId = p.Id, eventName = "gameStopped", data = stoppedPayload });
                if (p.HasBackend && p.Manifest.HasPermission("backend"))
                {
                    _ = _pluginHost.NotifyAsync(p, "gameStopped", stoppedPayload, BuildPluginBackendContext(p), startIfNotRunning: false);
                }
            }
        }

        if (currentRunning is { IsCurrentlyRunning: true })
        {
            object startedPayload = ProjectPluginGameSummary(currentRunning);
            foreach (var p in plugins)
            {
                BroadcastEvent("pluginEvent", new { pluginId = p.Id, eventName = "gameStarted", data = startedPayload });
                if (p.HasBackend && p.Manifest.HasPermission("backend"))
                {
                    bool wakeOnLaunch = p.Manifest.SupportsActivation("onGameLaunch");
                    _ = _pluginHost.NotifyAsync(p, "gameStarted", startedPayload, BuildPluginBackendContext(p), startIfNotRunning: wakeOnLaunch);
                }
            }
        }
    }

    private void BroadcastStateSnapshot()
    {
        BroadcastEvent("stateChanged", BuildSnapshot());
    }

    private async Task<object> SetPowerAndFanControlAsync(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("enabled", out var ep) ||
            ep.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new ArgumentException("缺少有效的电源归属设置");
        bool enabled = ep.GetBoolean();

        return await _powerControlQueue.RunAsync<object>(async () =>
        {
            var sync = await SyncPowerControlAsync(enabled);
            if (!sync)
                return new { ok = false, enabled = AllyDeckFeatureScope.PowerAndFanControlEnabled,
                    message = "硬件服务未确认切换功耗与风扇归属" };

            bool previous = _settings.EnablePowerAndFanControl;
            _settings.EnablePowerAndFanControl = enabled;
            try { _settingsStore.Save(_settings); }
            catch
            {
                _settings.EnablePowerAndFanControl = previous;
                await SyncPowerControlAsync(previous);
                throw;
            }
            ApplyPowerAndFanControlSwitch(enabled);
            BroadcastStateSnapshot();
            return new { ok = true, enabled, message = enabled
                ? "已由 AllyDeck 管理功耗与风扇"
                : "功耗与风扇已交还 Armoury Crate" };
        });
    }

    private async Task<bool> SyncPowerControlAsync(bool enabled)
    {
        if (IsVerifyOrCaptureCliRun) return true;
        return await Task.Run(() =>
        {
            var (ok, _, _) = _systemControl.HardwareClient.SetPowerControl(enabled);
            if (ok) return true;
            // 未运行硬件服务时，仍可管理客户端的 Windows 电源设置。
            var (_, running) = PawnIoHardwareDaemon.ProbeWindowsServiceState(PawnIoHardwareDaemon.WindowsServiceName);
            return !running;
        });
    }

    internal void SetPowerControlForGuiVerification(bool enabled)
    {
        if (!IsVerifyOrCaptureCliRun) throw new InvalidOperationException("仅可用于 GUI 自检");
        _settings.EnablePowerAndFanControl = enabled;
        ApplyPowerAndFanControlSwitch(enabled);
        BroadcastStateSnapshot();
    }

    /// <summary>
    /// 运行时切换“由 AllyDeck 管理功耗与风扇”，无需重启。
    /// 开→关：客户端与硬件服务的所有自动套用立即停止（TDP 锁回、插拔电联动、单游戏瓦数、风扇心跳、稳帧省电、CPU 限频），
    /// 不回滚已经写入的数值，交还给 Armoury Crate。
    /// 关→开：清掉初始同步与插拔电状态，下一轮轮询按 HaloDeck 原逻辑重新套用设置里的 TDP / 风扇。
    /// </summary>
    private void ApplyPowerAndFanControlSwitch(bool enabled)
    {
        bool changed = AllyDeckFeatureScope.SetPowerAndFanControl(enabled);
        if (changed && enabled)
        {
            _wasHardwareServiceReady = false;
            _lastObservedAcOnline = null;
            _pendingAcOnline = null;
            _pendingAcConfirmCount = 0;
            _lastFanCurvePushUtc = DateTime.MinValue;
        }
    }

    /// <summary>开关关闭时 TDP / 风扇 / 稳帧省电 / CPU 限频相关 RPC 的统一回复：不写任何设置，也不报错。</summary>
    private static object PowerManagedExternallyResult() => new
    {
        ok = false,
        managedExternally = true,
        message = AllyDeckFeatureScope.PowerManagedExternallyMessage
    };

    private void ReplyToSender(IUiChannel sender, string id, bool ok, object? result, string? error)
    {
        _channels.Reply(sender, SerializeResponse(id, ok, result, error));
    }

    private static string SerializeResponse(string? id, bool ok, object? result, string? error)
        => JsonSerializer.Serialize(new { type = "response", id, ok, result, error }, JsonOptions);

    // ───────────── 多屏（契约：docs/plans/multiscreen-rpc.md） ─────────────

    private object MsSummarySafe()
    {
        try
        {
            var s = _multiScreen.Summary;
            return new { displayCount = s.DisplayCount, mirrored = s.Mirrored };
        }
        catch
        {
            return new { displayCount = 0, mirrored = false };
        }
    }

    private static string? MsReadString(JsonElement payload, string name)
    {
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty(name, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => throw new ArgumentException($"{name} 必须是字符串")
        };
    }

    private static bool MsReadBool(JsonElement payload, string name, bool fallback)
    {
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty(name, out var v)) return fallback;
        return v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null or JsonValueKind.Undefined => fallback,
            _ => throw new ArgumentException($"{name} 必须是布尔值")
        };
    }

    private static long MsReadHwnd(JsonElement payload)
    {
        string? text = MsReadString(payload, "hwnd");
        if (!HwndText.TryParse(text, out long hwnd)) throw new ArgumentException($"hwnd 无效: {text}");
        return hwnd;
    }

    private static PlacementMode MsReadMode(JsonElement payload, string name)
    {
        string? text = MsReadString(payload, name);
        if (!PlacementModes.TryParse(text, out var mode)) throw new ArgumentException($"未知的放置方式: {text}");
        return mode;
    }

    private sealed record WindowListSnapshot(string Id, long CreatedAt, MsWindowsResult Result);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IUiChannel, WindowListSnapshot> _windowLists = new();
    private readonly object _windowListsGate = new();

    private MsWindowsResult MsGetWindows(IUiChannel sender, string? requestId, JsonElement payload)
    {
        bool includeIcons = MsReadBool(payload, "includeIcons", true);
        if (sender is not GameBarUiChannel) return _multiScreen.GetWindows(includeIcons);

        string? snapshotId = MsReadString(payload, "snapshotId");
        int offset = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("offset", out var op) &&
            op.ValueKind == JsonValueKind.Number && op.TryGetInt32(out int parsed) ? parsed : 0;
        WindowListSnapshot snapshot;
        if (snapshotId is null)
        {
            snapshot = new(Guid.NewGuid().ToString("N"), Environment.TickCount64, _multiScreen.GetWindows(false));
            lock (_windowListsGate)
            {
                _windowLists.Remove(sender);
                _windowLists.Add(sender, snapshot);
            }
        }
        else
        {
            if (!_windowLists.TryGetValue(sender, out var previous) || previous.Id != snapshotId ||
                Environment.TickCount64 - previous.CreatedAt > 60_000 || offset <= 0 || offset >= previous.Result.Windows.Count)
                return new() { Ok = false, ErrorCode = "WindowListExpired", Message = "窗口列表分页已失效，请刷新" };
            snapshot = previous;
        }

        // NextOffset 用最长可能的整数预留，按实际 JSON 字符数计算整条 RPC 回复。
        var header = new MsWindowsResult
        {
            SelfElevated = snapshot.Result.SelfElevated,
            SnapshotId = snapshot.Id,
            NextOffset = int.MaxValue
        };
        int envelopeLength = SerializeResponse(requestId, true, header, null).Length;
        return GameBarWindowPage.Build(snapshot.Result.Windows, offset, header, envelopeLength,
            window => JsonSerializer.Serialize(window, JsonOptions).Length,
            includeIcons ? _multiScreen.AddWindowIcon : null);
    }

    private async Task<object> MsMoveWindowAsync(IUiChannel sender, JsonElement payload)
    {
        long hwnd = MsReadHwnd(payload);
        string displayId = MsReadString(payload, "displayId") ?? throw new ArgumentException("缺少 displayId");
        var mode = MsReadMode(payload, "mode");
        bool remember = MsReadBool(payload, "remember", false);
        string? titleContains = MsReadString(payload, "titleContains");
        bool scale = MsReadBool(payload, "scaleAfterMove", false);
        var identity = LosslessScalingService.WindowIdentity.Capture((nint)hwnd);
        MsMoveResult MoveError(string code, string message) => new()
        {
            ErrorCode = code, Message = message, Hwnd = HwndText.Format(hwnd), DisplayId = displayId
        };

        uint? expectedPid = null;
        if (payload.TryGetProperty("processId", out var pp))
        {
            if (pp.ValueKind != JsonValueKind.Number || !pp.TryGetUInt32(out uint pid))
                return MoveError(MsErrorCodes.WindowGone, "目标窗口已关闭或已被替换");
            expectedPid = pid;
        }
        if (identity is null)
            return MoveError(MsErrorCodes.WindowGone, "目标窗口已关闭或已被替换");
        if ((scale || _multiScreen.PlacementNeedsActivation(hwnd, mode)) &&
            !await CanRunForegroundActionAsync(sender, "WebUiBridge.MsMoveWindowAsync"))
            return MoveError("ForegroundBlocked", "请先收起 Game Bar，再执行需要激活窗口的移屏操作");

        using var moveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        MsMoveResult move;
        try
        {
            move = await Task.Run(() => _multiScreen.MoveWindow(hwnd, displayId, mode, remember, titleContains,
                () => !moveTimeout.IsCancellationRequested && LosslessScalingService.WindowIdentity.Capture((nint)hwnd) == identity,
                expectedPid),
                moveTimeout.Token).WaitAsync(moveTimeout.Token);
        }
        catch (OperationCanceledException) when (moveTimeout.IsCancellationRequested)
        {
            return MoveError(MsErrorCodes.MoveTimeout, "等待移屏结果超时，请刷新窗口列表确认当前位置");
        }

        if (!move.Ok) return move;
        if (LosslessScalingService.WindowIdentity.Capture((nint)hwnd) != identity)
            return MoveError(MsErrorCodes.WindowGone, "移屏后目标窗口已关闭或已被替换");
        if (!await Task.Run(() => _multiScreen.IsWindowOnDisplay(hwnd, move.DisplayId ?? displayId)))
            return MoveError("TargetDisplayChanged", "无法确认窗口仍在所选屏幕");

        LosslessToggleResult? lossless = null;
        if (scale)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(14));
            try
            {
                lossless = await Task.Run(() => _lossless.ToggleAsync(hwnd, true, _multiScreen, _dispatcher,
                    timeout.Token, identity, move.DisplayId ?? displayId));
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                lossless = new(false, "none", "ScalingTimeout", "等待 Lossless 缩放确认超时", LosslessSummarySafe());
            }
            PublishLosslessStatus();
        }

        return new { move.Ok, move.Hwnd, move.DisplayId, move.Mode, move.Bounds, move.Rule, lossless };
    }

    private async Task<object> MsFlashWindowAsync(JsonElement payload)
    {
        long hwnd = MsReadHwnd(payload);
        return await Task.Run(() => _multiScreen.FlashWindow(hwnd));
    }

    private async Task<object> MsDeleteRuleAsync(JsonElement payload)
    {
        string id = MsReadString(payload, "id") ?? throw new ArgumentException("缺少 id");
        return await Task.Run(() => _multiScreen.DeleteRule(id));
    }

    private async Task<object> MsSaveRuleAsync(JsonElement payload)
    {
        var rule = MsParseRule(payload);
        return await Task.Run(() => _multiScreen.SaveRule(rule));
    }

    internal static MultiScreenRule MsParseRule(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("rule", out var r) || r.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("缺少 rule");
        return new MultiScreenRule
        {
            Id = MsReadString(r, "id") ?? "",
            ProcessName = MsReadString(r, "processName") ?? throw new ArgumentException("缺少 processName 字符串"),
            TitleContains = MsReadString(r, "titleContains"),
            DisplayId = MsReadString(r, "displayId") ?? throw new ArgumentException("缺少 displayId 字符串"),
            DisplayName = MsReadString(r, "displayName") ?? "",
            DisplayEdidKey = MsReadString(r, "displayEdidKey"),
            Mode = MsReadString(r, "mode") ?? "keep",
            Enabled = MsReadBool(r, "enabled", true)
        };
    }

    private void BroadcastEvent(string eventName, object data)
    {
        var payload = JsonSerializer.Serialize(new { type = "event", eventName, data }, JsonOptions);
        _channels.Broadcast(payload);
    }

    private async Task<object> RunMenuKeyDiagnosticAsync(JsonElement payload)
    {
        int durationMs = payload.ValueKind == JsonValueKind.Object &&
                         payload.TryGetProperty("durationMs", out var dp) &&
                         dp.ValueKind == JsonValueKind.Number
            ? dp.GetInt32()
            : 5000;

        var report = await _inputHub.RunMenuKeyDiagnosticAsync(durationMs, _gpdController.CachedConfig).ConfigureAwait(false);
        return report;
    }
}
