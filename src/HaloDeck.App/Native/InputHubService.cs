using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using HaloDeck.Core.Models;
using HaloDeck.Core.Services;
using Microsoft.Win32;

namespace HaloDeck.App.Native;

public sealed record GamepadInputSnapshot(
    bool Connected,
    ushort Buttons,
    byte LeftTrigger,
    byte RightTrigger,
    short ThumbLX,
    short ThumbLY,
    short ThumbRX,
    short ThumbRY)
{
    public static readonly GamepadInputSnapshot Empty = new(false, 0, 0, 0, 0, 0, 0, 0);
}

public sealed class InputHubService : IDisposable
{
    public const int HotkeyQamId = 0x5101;
    public const int HotkeyInsertId = 0x5102;
    public const int HotkeyConsoleId = 0x5103;
    public const int HotkeyOsdId = 0x5104;
    public const int HotkeyPaddleQamF13Id = 0x5111;
    public const int HotkeyPaddleOsdF14Id = 0x5112;
    public const int HotkeyPaddleInsF15Id = 0x5113;
    public const int HotkeyPaddleConsoleF16Id = 0x5114;

    private const short StickThreshold = 18000;
    private const short MouseStickDeadzone = 7849;
    private const int InitialRepeatMs = 260;
    private const int RepeatIntervalMs = 95;

    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<string, DateTime> _directionRepeatAt = new();

    private AppSettings _settings;
    private HashSet<ushort>? _assignedBackButtonFnHidCodes;
    private nint _hotkeyWindowHwnd;
    private HwndSource? _hwndSource;
    private XInputButtons _prevButtons;
    private readonly GamepadChordArbiter _chords = new();
    private volatile GamepadChordArbiter.Binding[] _gamepadBindings = [];
    private volatile bool _suppressNavigationUntilRelease;
    private sealed record GameBarRoute(bool OverlayOpen, long RouteId);
    private volatile GameBarRoute _gameBarRoute = new(false, 0);
    private int _resetGamepadNavigation;
    private readonly GamepadComboRecorder _comboRecorder = new();
    private volatile bool _recordingBackButtonGamepad;
    private volatile bool _recordBackWaitRelease;
    private readonly HashSet<ushort> _recordedBackButtonCodes = new();
    private readonly object _recordBackKbLock = new();
    private readonly HashSet<ushort> _recordedBackKbHeld = new();
    private readonly List<ushort> _recordedBackKbBurst = new();
    private long _recordedBackKbLastDownMs;
    private volatile bool _recordingGyroTrigger;
    private volatile bool _learningQamKey;
    private long _lastLearnCaptureTickMs;
    private sealed record UiRoute(string Target, nint ForegroundHwnd);
    private volatile UiRoute? _activeUiRoute;
    private volatile bool _gamepadMouseModeEnabled;
    private volatile GamepadInputSnapshot _latestGamepadSnapshot = GamepadInputSnapshot.Empty;
    private bool _mouseLeftHeld;
    private bool _mouseRightHeld;
    private double _mouseCarryX;
    private double _mouseCarryY;
    private double _wheelCarry;
    private Dispatcher? _uiDispatcher;
    private readonly object _keyboardHookLifecycleLock = new();
    private Thread? _keyboardHookThread;
    private uint _keyboardHookNativeThreadId;
    private volatile bool _keyboardHookStopRequested;
    private bool _powerEventsSubscribed;
    private nint _keyboardHook;
    private Win32Interop.LowLevelKeyboardProc? _keyboardHookProc;
    private readonly PhysicalOskChordTracker _oskChordTracker = new();
    private readonly OskRawFallbackGuard _oskRawFallbackGuard = new();
    private long _lastKeyboardHookHitTickMs;
    private long _keyboardHookHitCount;
    private int _lastKeyboardHookError;
    private int _hookWatchdogPending;
    private int _rawOskWatchPending;
    private long _lastOskTriggerTickMs = -1000;
    private int _oskReleaseDispatchPending;
    private readonly GuideMenuTriggerGuard _guideMenuGuard = new();
    private readonly GpdVendorHidMenuListener _vendorHidListener = new();
    private readonly GpdVendorHidMenuParser _rawHidParser = new();
    private bool _rawInputRegistered;
    private volatile bool _prevAsyncF13Down;
    private volatile KeyCaptureDiagnosticSession? _activeDiagSession;

    public bool LastRegisterF13Success { get; private set; }
    public int LastRegisterF13Error { get; private set; }

    public event Action? ToggleQamRequested;
    public event Action? ToggleConsoleRequested;
    public event Action? SendInsertToGameRequested;
    public event Action? CycleOsdRequested;
    public event Action? ToggleMouseModeRequested;
    public event Action<bool>? ToggleOnScreenKeyboardRequested;
    public event Action<string, string, long>? UiGamepadAction;
    public event Action<int>? GamepadCountChanged;
    public event Action<List<ushort>>? BackButtonGamepadRecorded;
    public event Action<uint, uint>? QamKeyCaptured;

    public bool IsLearningQamKey => _learningQamKey;

    public int ConnectedControllerCount { get; private set; }
    public bool GamepadMouseModeEnabled
    {
        get => _gamepadMouseModeEnabled;
        set
        {
            if (_gamepadMouseModeEnabled == value) return;
            _gamepadMouseModeEnabled = value;
            if (!value) ReleaseHeldMouseButtons();
        }
    }
    public string? ActiveUiTarget => _activeUiRoute?.Target;
    public bool IsUiActive => _activeUiRoute is not null;
    public bool IsGameBarNavigationActive => _gameBarRoute.RouteId != 0;
    public bool IsGameBarOverlayOpen => _gameBarRoute.OverlayOpen;
    public bool IsGamepadComboRecordingActive => _comboRecorder.IsActive;
    internal bool IsBackButtonGamepadRecordingActive => _recordingBackButtonGamepad;
    internal bool IsNavigationWaitingForRelease => _suppressNavigationUntilRelease || Volatile.Read(ref _resetGamepadNavigation) != 0;
    public string? ActiveGamepadTarget => GetGamepadTarget(out _);

    internal string? GetGamepadTarget(out long gameBarRouteId)
    {
        var widget = _gameBarRoute;
        gameBarRouteId = widget.RouteId;
        var route = _activeUiRoute;
        // Game Bar can take foreground before WPF handles the WinEvent.
        if (!widget.OverlayOpen && route is not null && route.ForegroundHwnd != Win32Interop.GetForegroundWindow())
            route = null;
        return FrontendFocusArbitrator.ResolveActiveGamepadTarget(route?.Target, widget.OverlayOpen, gameBarRouteId != 0);
    }

    internal void SetActiveUiTarget(string? target, nint foregroundHwnd)
    {
        var previous = _activeUiRoute;
        if (previous?.Target == target && (target is null || previous?.ForegroundHwnd == foregroundHwnd)) return;
        if (previous?.Target != target) SuppressUntilGamepadRelease();
        _activeUiRoute = target is null ? null : new UiRoute(target, foregroundHwnd);
    }

    internal void SetGameBarNavigationState(bool overlayOpen, long routeId)
    {
        var current = _gameBarRoute;
        if (current.OverlayOpen == overlayOpen && current.RouteId == routeId) return;
        SuppressUntilGamepadRelease();
        _gameBarRoute = new GameBarRoute(overlayOpen, routeId);
    }
    public GamepadInputSnapshot LatestGamepadSnapshot => _latestGamepadSnapshot;

    public bool IsRecordingGyroTrigger
    {
        get => _recordingGyroTrigger;
        set
        {
            if (_recordingGyroTrigger == value) return;
            _recordingGyroTrigger = value;
            if (!value)
            {
                SuppressUntilGamepadRelease();
            }
        }
    }

    public void SuppressUntilGamepadRelease() => Interlocked.Exchange(ref _resetGamepadNavigation, 1);

    public InputHubService(AppSettings settings)
    {
        _settings = settings;
        _gamepadBindings = GamepadChordArbiter.ReadBindings(settings);
        _gamepadMouseModeEnabled = settings.GamepadMouseModeEnabled;
        _vendorHidListener.RawReportReceived += OnVendorHidRawReport;
        _vendorHidListener.MenuButtonPressed += OnVendorHidMenuButtonPressed;
    }

    private void OnVendorHidRawReport(byte[] packet)
    {
        if (_activeDiagSession is { } diag)
        {
            int len = Math.Min(16, packet.Length);
            string hex = BitConverter.ToString(packet, 0, len);
            byte magic = packet.Length > 1 ? packet[1] : (byte)0;
            byte keyByte = packet.Length >= 9 ? packet[8] : (byte)0;
            diag.Record(
                Environment.TickCount64,
                "GpdVendorHid",
                $"len={packet.Length} magic=0x{magic:X2} key[8]=0x{keyByte:X2}",
                hex,
                wouldTriggerQam: false);
        }
    }

    private void OnVendorHidMenuButtonPressed()
    {
        if (!_settings.InterceptPhysicalMenuButton || _learningQamKey)
        {
            return;
        }

        long now = Environment.TickCount64;
        if (_activeDiagSession is { } diag)
        {
            diag.Record(
                now,
                "GpdVendorHid",
                "GPD 0xFF00 物理菜单键上升沿 (01 A5/B4 ... [8]=0x68)",
                "01-A5/B4-...-68",
                wouldTriggerQam: true);
            return;
        }

        if (_guideMenuGuard.TryClaimQamMenuToggle(now))
        {
            _ = Task.Run(() => ToggleQamRequested?.Invoke());
        }
    }

    public void UpdateSettings(AppSettings settings)
    {
        _settings = settings;
        _gamepadBindings = GamepadChordArbiter.ReadBindings(settings);
        GamepadMouseModeEnabled = settings.GamepadMouseModeEnabled;
        if (_uiDispatcher is not null && !_uiDispatcher.CheckAccess())
        {
            _uiDispatcher.BeginInvoke(RegisterGlobalHotkeys);
        }
        else
        {
            RegisterGlobalHotkeys();
        }
    }

    private volatile bool _suppressFirmwareGhostF14;
    private volatile bool _suppressFirmwareGhostF15;

    public void UpdateAssignedBackButtonFnCodes(IEnumerable<ushort>? hidCodes)
    {
        _assignedBackButtonFnHidCodes = hidCodes is null ? null : new HashSet<ushort>(hidCodes);
        if (_uiDispatcher is not null && !_uiDispatcher.CheckAccess())
        {
            _uiDispatcher.BeginInvoke(RegisterGlobalHotkeys);
        }
        else
        {
            RegisterGlobalHotkeys();
        }
    }

    public void UpdateFirmwareGhostKeySuppression(bool suppressF14, bool suppressF15)
    {
        _suppressFirmwareGhostF14 = suppressF14;
        _suppressFirmwareGhostF15 = suppressF15;
    }

    public void AttachHotkeyWindow(nint hwnd)
    {
        _uiDispatcher = Dispatcher.CurrentDispatcher;
        _hotkeyWindowHwnd = hwnd;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);
        EnsureKeyboardHookInstalled();
        RegisterGlobalHotkeys();
        RegisterRawInputChannels(hwnd);
    }

    private void RegisterRawInputChannels(nint hwnd)
    {
        if (hwnd == 0 || _rawInputRegistered)
        {
            return;
        }

        var devices = new Win32Interop.RAWINPUTDEVICE[]
        {
            new() { usUsagePage = 0x0001, usUsage = 0x0006, dwFlags = Win32Interop.RIDEV_INPUTSINK, hwndTarget = hwnd },
            new() { usUsagePage = 0x000C, usUsage = 0x0001, dwFlags = Win32Interop.RIDEV_INPUTSINK, hwndTarget = hwnd },
            new() { usUsagePage = 0xFF00, usUsage = 0x0001, dwFlags = Win32Interop.RIDEV_INPUTSINK, hwndTarget = hwnd }
        };

        try
        {
            _rawInputRegistered = Win32Interop.RegisterRawInputDevices(
                devices,
                (uint)devices.Length,
                (uint)Marshal.SizeOf<Win32Interop.RAWINPUTDEVICE>());
        }
        catch
        {
            _rawInputRegistered = false;
        }
    }

    public void StartPolling()
    {
        _vendorHidListener.Start();
        _ = Task.Run(() => PollLoopAsync(_cts.Token), _cts.Token);
    }

    public bool BeginRecordGamepadCombo(object owner, string id, Action<List<string>?> complete)
        => _comboRecorder.Begin(owner, id, Environment.TickCount64, complete);

    public void CancelRecordGamepadCombo(object owner, string? id = null, bool notify = false)
    {
        if (_comboRecorder.Cancel(owner, id, notify)) SuppressUntilGamepadRelease();
    }

    internal void CancelActiveGamepadComboRecording() => _comboRecorder.CancelActive();

    private bool ObserveComboRecording(XInputButtons buttons, bool connected)
    {
        var update = _comboRecorder.Observe(buttons, connected, Environment.TickCount64);
        if (update.Ended) SuppressUntilGamepadRelease();
        return update.WasRecording;
    }

    public void BeginRecordBackButtonGamepad()
    {
        _recordedBackButtonCodes.Clear();
        lock (_recordBackKbLock)
        {
            _recordedBackKbHeld.Clear();
            _recordedBackKbBurst.Clear();
            _recordedBackKbLastDownMs = 0;
        }
        _recordBackWaitRelease = true;
        _recordingBackButtonGamepad = true;
    }

    public void CancelRecordBackButtonGamepad()
    {
        _recordingBackButtonGamepad = false;
        _recordBackWaitRelease = false;
        _recordedBackButtonCodes.Clear();
        lock (_recordBackKbLock)
        {
            _recordedBackKbHeld.Clear();
            _recordedBackKbBurst.Clear();
            _recordedBackKbLastDownMs = 0;
        }
    }

    private bool TryHandleBackButtonKeyboardRecord(uint vkCode, uint scanCode, uint flags, bool isDown, bool isUp, long nowMs)
    {
        if (GpdV2PacketCodec.IsAltGrSyntheticLeftCtrl(vkCode, scanCode, flags))
        {
            return true;
        }

        ushort hid = GpdV2PacketCodec.MapWindowsVkToHidUsage(vkCode, scanCode, flags);
        if (hid == 0)
        {
            return false;
        }

        List<ushort>? completed = null;
        lock (_recordBackKbLock)
        {
            if (!_recordingBackButtonGamepad)
            {
                return false;
            }

            if (isDown)
            {
                // Some keyboard/IME drivers emit a plain LCtrl (0x00E0) right before RAlt (0x00E6) for AltGr;
                // strip that synthetic LCtrl so Right Alt + F4 never degrades into Ctrl + F4.
                if (hid == 0x00E6 && _recordedBackKbBurst.Contains((ushort)0x00E0) && nowMs - _recordedBackKbLastDownMs <= 35)
                {
                    _recordedBackKbBurst.Remove((ushort)0x00E0);
                    _recordedBackKbHeld.Remove((ushort)0x00E0);
                }

                _recordedBackKbHeld.Add(hid);
                if (!_recordedBackKbBurst.Contains(hid) && _recordedBackKbBurst.Count < 4)
                {
                    _recordedBackKbBurst.Add(hid);
                }
                _recordedBackKbLastDownMs = nowMs;
            }
            else if (isUp)
            {
                _recordedBackKbHeld.Remove(hid);
                if (_recordedBackKbHeld.Count == 0 && _recordedBackKbBurst.Count > 0)
                {
                    completed = _recordedBackKbBurst.ToList();
                    _recordingBackButtonGamepad = false;
                    _recordedBackKbBurst.Clear();
                    _recordedBackKbHeld.Clear();
                }
            }
        }

        if (completed is { Count: > 0 })
        {
            ThreadPool.UnsafeQueueUserWorkItem(_ => BackButtonGamepadRecorded?.Invoke(completed), null);
        }

        return true;
    }

    public void BeginLearnQamKey()
    {
        Interlocked.Exchange(ref _lastLearnCaptureTickMs, 0);
        _learningQamKey = true;
    }

    public void CancelLearnQamKey()
    {
        _learningQamKey = false;
        _guideMenuGuard.Reset();
    }

    private static uint ReadCurrentAsyncModifiers()
    {
        uint mods = 0;
        if ((Win32Interop.GetAsyncKeyState(Win32Interop.VK_CONTROL) & 0x8000) != 0 ||
            (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LCONTROL) & 0x8000) != 0 ||
            (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RCONTROL) & 0x8000) != 0)
        {
            mods |= Win32Interop.MOD_CONTROL;
        }
        if ((Win32Interop.GetAsyncKeyState(0x12) & 0x8000) != 0 ||
            (Win32Interop.GetAsyncKeyState(0xA4) & 0x8000) != 0 ||
            (Win32Interop.GetAsyncKeyState(0xA5) & 0x8000) != 0)
        {
            mods |= Win32Interop.MOD_ALT;
        }
        if ((Win32Interop.GetAsyncKeyState(0x10) & 0x8000) != 0 ||
            (Win32Interop.GetAsyncKeyState(0xA0) & 0x8000) != 0 ||
            (Win32Interop.GetAsyncKeyState(0xA1) & 0x8000) != 0)
        {
            mods |= Win32Interop.MOD_SHIFT;
        }
        if ((Win32Interop.GetAsyncKeyState(Win32Interop.VK_LWIN) & 0x8000) != 0 ||
            (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RWIN) & 0x8000) != 0)
        {
            mods |= Win32Interop.MOD_WIN;
        }
        return mods;
    }

    private bool MatchesCustomQamHotkey(uint vk, uint mods)
    {
        var hk = _settings.QamHotkey;
        if (hk is null || hk.VirtualKey == 0)
        {
            return false;
        }
        return vk == hk.VirtualKey &&
               (mods & QamKeyLearnValidator.ValidModifierMask) == (hk.Modifiers & QamKeyLearnValidator.ValidModifierMask);
    }

    private bool TryEmitLearnedQamKey(uint vk, long nowMs)
    {
        if (!_learningQamKey || QamKeyLearnValidator.IsModifierVirtualKey(vk))
        {
            return false;
        }

        long prev = Interlocked.Read(ref _lastLearnCaptureTickMs);
        if (prev > 0 && nowMs - prev < 120)
        {
            return true;
        }

        Interlocked.Exchange(ref _lastLearnCaptureTickMs, nowMs);
        uint mods = ReadCurrentAsyncModifiers();
        _ = Task.Run(() => QamKeyCaptured?.Invoke(mods, vk));
        return true;
    }

    public void RegisterGlobalHotkeys()
    {
        if (_hotkeyWindowHwnd == 0) return;

        UnregisterGlobalHotkeys();

        TryRegisterHotkey(HotkeyQamId, _settings.QamHotkey);
        TryRegisterHotkey(HotkeyInsertId, _settings.InsertHotkey);
        TryRegisterHotkey(HotkeyConsoleId, _settings.ConsoleHotkey);
        TryRegisterHotkey(HotkeyOsdId, _settings.OsdHotkey);

        // GPD Win 5 physical front quick-menu key (short press of GPD Tool / gamepad-mouse toggle key) emits VK_F13 (0x7C).
        // Decoupled from L4/R4 back buttons so users can summon QAM with the dedicated physical key while keeping L4/R4 untouched.
        bool filterByHw = _assignedBackButtonFnHidCodes is not null;
        bool backF13 = _settings.EnableBackButtonHotkeys && (!filterByHw || _assignedBackButtonFnHidCodes!.Contains(0x0068));
        if (_settings.InterceptPhysicalMenuButton || backF13)
        {
            LastRegisterF13Success = Win32Interop.RegisterHotKey(_hotkeyWindowHwnd, HotkeyPaddleQamF13Id, Win32Interop.MOD_NOREPEAT, 0x7C);
            LastRegisterF13Error = LastRegisterF13Success ? 0 : Marshal.GetLastWin32Error();
        }
        else
        {
            LastRegisterF13Success = false;
            LastRegisterF13Error = 0;
        }

        // Bare paddle bindings for GPD Win 5 L4/R4 (HID 0x69..0x6B -> VK_F14..VK_F16).
        // Off by default so GPD Win 5 firmware's native F14/F15 virtual keyboard output is never hijacked.
        // When enabled AND the GPD controller mapping is known, only register the specific F14..F16 keys
        // actually assigned to L4/R4 so an unmapped/game-bound paddle never misfires firmware F14/F15.
        if (_settings.EnableBackButtonHotkeys)
        {
            bool allowF14 = !filterByHw || _assignedBackButtonFnHidCodes!.Contains(0x0069);
            bool allowF15 = !filterByHw || _assignedBackButtonFnHidCodes!.Contains(0x006A);
            bool allowF16 = !filterByHw || _assignedBackButtonFnHidCodes!.Contains(0x006B);

            if (allowF14) Win32Interop.RegisterHotKey(_hotkeyWindowHwnd, HotkeyPaddleOsdF14Id, Win32Interop.MOD_NOREPEAT, 0x7D);
            if (allowF15) Win32Interop.RegisterHotKey(_hotkeyWindowHwnd, HotkeyPaddleInsF15Id, Win32Interop.MOD_NOREPEAT, 0x7E);
            if (allowF16) Win32Interop.RegisterHotKey(_hotkeyWindowHwnd, HotkeyPaddleConsoleF16Id, Win32Interop.MOD_NOREPEAT, 0x7F);
        }
    }

    private void EnsureKeyboardHookInstalled()
    {
        lock (_keyboardHookLifecycleLock)
        {
            if (!_powerEventsSubscribed)
            {
                try
                {
                    SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;
                    _powerEventsSubscribed = true;
                }
                catch
                {
                    // Ignore in non-interactive test environments
                }
            }

            if (!_keyboardHookStopRequested &&
                _keyboardHookThread is { IsAlive: true } &&
                _keyboardHookNativeThreadId != 0)
            {
                return;
            }

            if (_keyboardHookThread is { IsAlive: true })
            {
                uint prevTid = _keyboardHookNativeThreadId;
                if (prevTid != 0)
                {
                    Win32Interop.PostThreadMessageW(prevTid, Win32Interop.WM_QUIT, 0, 0);
                }
                try { _keyboardHookThread.Join(300); } catch { }
            }

            _keyboardHookStopRequested = false;
            _keyboardHookProc ??= KeyboardHookCallback;

            using var ready = new ManualResetEventSlim(false);
            var thread = new Thread(() => KeyboardHookThreadMain(ready))
            {
                Name = "HaloDeck.KeyboardHookLL",
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal
            };
            _keyboardHookThread = thread;
            thread.Start();
            ready.Wait(1000);
        }
    }

    public void ReinstallKeyboardHook()
    {
        lock (_keyboardHookLifecycleLock)
        {
            if (_keyboardHookStopRequested)
            {
                return;
            }

            uint tid = _keyboardHookNativeThreadId;
            if (_keyboardHookThread is { IsAlive: true } && tid != 0)
            {
                Win32Interop.PostThreadMessageW(tid, Win32Interop.WM_APP_REINSTALL_KBD_HOOK, 0, 0);
                return;
            }
        }

        EnsureKeyboardHookInstalled();
    }

    private void OnSystemPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _prevAsyncF13Down = false;
            ReinstallKeyboardHook();
            if (_uiDispatcher is not null && !_uiDispatcher.CheckAccess())
            {
                _uiDispatcher.BeginInvoke(RegisterGlobalHotkeys);
            }
            else
            {
                RegisterGlobalHotkeys();
            }
        }
    }

    private void KeyboardHookThreadMain(ManualResetEventSlim ready)
    {
        _keyboardHookNativeThreadId = Win32Interop.GetCurrentThreadId();
        // Force Win32 message queue creation before signaling ready so PostThreadMessageW never races.
        _ = Win32Interop.PeekMessageW(out _, 0, 0, 0, 0);
        InstallKeyboardHookOnCurrentThread();
        try { ready.Set(); } catch { }

        try
        {
            while (!_keyboardHookStopRequested)
            {
                int gm = Win32Interop.GetMessageW(out var msg, 0, 0, 0);
                if (gm <= 0)
                {
                    break;
                }

                if (msg.hwnd == 0 && msg.message == Win32Interop.WM_APP_REINSTALL_KBD_HOOK)
                {
                    ReinstallKeyboardHookOnCurrentThread();
                    continue;
                }

                Win32Interop.TranslateMessage(ref msg);
                Win32Interop.DispatchMessageW(ref msg);
            }
        }
        finally
        {
            UnhookKeyboardHookOnCurrentThread();
            _keyboardHookNativeThreadId = 0;
        }
    }

    private void InstallKeyboardHookOnCurrentThread()
    {
        _oskChordTracker.Reset();
        _keyboardHookProc ??= KeyboardHookCallback;
        nint mod = Win32Interop.GetModuleHandleW(null);
        nint hook = Win32Interop.SetWindowsHookExW(Win32Interop.WH_KEYBOARD_LL, _keyboardHookProc, mod, 0);
        int err = hook != 0 ? 0 : Marshal.GetLastWin32Error();
        Volatile.Write(ref _lastKeyboardHookError, err);
        Volatile.Write(ref _keyboardHook, hook);
    }

    private void UnhookKeyboardHookOnCurrentThread()
    {
        nint hook = Interlocked.Exchange(ref _keyboardHook, 0);
        if (hook != 0)
        {
            Win32Interop.UnhookWindowsHookEx(hook);
        }
        _oskChordTracker.Reset();
    }

    private void ReinstallKeyboardHookOnCurrentThread()
    {
        UnhookKeyboardHookOnCurrentThread();
        InstallKeyboardHookOnCurrentThread();
    }

    private void RemoveKeyboardHook()
    {
        Thread? thread;
        uint tid;
        lock (_keyboardHookLifecycleLock)
        {
            if (_powerEventsSubscribed)
            {
                try
                {
                    SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
                }
                catch
                {
                    // Ignore
                }
                _powerEventsSubscribed = false;
            }

            _keyboardHookStopRequested = true;
            tid = _keyboardHookNativeThreadId;
            thread = _keyboardHookThread;
        }

        if (tid != 0)
        {
            Win32Interop.PostThreadMessageW(tid, Win32Interop.WM_QUIT, 0, 0);
        }

        if (thread is { IsAlive: true } && Thread.CurrentThread != thread)
        {
            try { thread.Join(500); } catch { }
        }

        lock (_keyboardHookLifecycleLock)
        {
            if (_keyboardHookThread == thread)
            {
                _keyboardHookThread = null;
            }
            if (_keyboardHookThread is null)
            {
                _keyboardHookProc = null;
            }
        }
    }

    private nint KeyboardHookCallback(int nCode, nint wParam, nint lParam)
    {
        nint hookHandle = Volatile.Read(ref _keyboardHook);
        if (nCode >= 0 && lParam != 0)
        {
            var kb = Marshal.PtrToStructure<Win32Interop.KBDLLHOOKSTRUCT>(lParam);
            if (kb.dwExtraInfo == Win32Interop.SyntheticChordBreakExtraInfo)
            {
                return Win32Interop.CallNextHookEx(hookHandle, nCode, wParam, lParam);
            }

            long nowMs = Environment.TickCount64;
            Volatile.Write(ref _lastKeyboardHookHitTickMs, nowMs);
            Interlocked.Increment(ref _keyboardHookHitCount);

            bool isInjected = (kb.flags & Win32Interop.LLKHF_INJECTED) != 0;
            if (isInjected && kb.dwExtraInfo == Win32Interop.GameBarDismissalExtraInfo)
                return Win32Interop.CallNextHookEx(hookHandle, nCode, wParam, lParam);

            int msgHook = wParam.ToInt32();
            bool isKeyDownHook = msgHook is Win32Interop.WM_KEYDOWN or Win32Interop.WM_SYSKEYDOWN;
            bool isKeyUpHook = msgHook is Win32Interop.WM_KEYUP or Win32Interop.WM_SYSKEYUP;

            if (_learningQamKey)
            {
                if (isKeyDownHook && TryEmitLearnedQamKey(kb.vkCode, nowMs))
                {
                    return 1;
                }
                return Win32Interop.CallNextHookEx(hookHandle, nCode, wParam, lParam);
            }

            // Capture and swallow keyboard chords (e.g. Alt+F4, Alt+Tab, Win+D, Ctrl+Shift+Esc) at the
            // low-level hook while recording GPD back buttons so Windows never closes HaloDeck or drops Alt.
            if (_recordingBackButtonGamepad && (isKeyDownHook || isKeyUpHook))
            {
                if (TryHandleBackButtonKeyboardRecord(kb.vkCode, kb.scanCode, kb.flags, isKeyDownHook, isKeyUpHook, nowMs))
                {
                    return 1;
                }
                return Win32Interop.CallNextHookEx(hookHandle, nCode, wParam, lParam);
            }

            if (isKeyDownHook && _activeDiagSession is { } diag)
            {
                bool isF13Diag = kb.vkCode == 0x7C && _settings.InterceptPhysicalMenuButton;
                diag.Record(
                    nowMs,
                    "KeyboardHookLL",
                    $"vk=0x{kb.vkCode:X2} scan=0x{kb.scanCode:X2} flags=0x{kb.flags:X2} injected={isInjected}",
                    $"{kb.vkCode:X2}-{kb.scanCode:X2}-{kb.flags:X2}",
                    wouldTriggerQam: isF13Diag);
            }

            // Capture user-learned custom QAM hotkey (supports bare function/vendor keys & combos even if RegisterHotKey is contended)
            if (isKeyDownHook && _activeDiagSession is null && MatchesCustomQamHotkey(kb.vkCode, ReadCurrentAsyncModifiers()))
            {
                if (_guideMenuGuard.TryClaimQamMenuToggle(nowMs))
                {
                    _ = Task.Run(() => ToggleQamRequested?.Invoke());
                }
                return Win32Interop.CallNextHookEx(hookHandle, nCode, wParam, lParam);
            }

            // Capture GPD Win 5 physical menu key VK_F13 (0x7C) BEFORE LLKHF_INJECTED skip
            // so driver/helper-injected F13 or non-RegisterHotKey firmware both reliably summon QAM.
            if (kb.vkCode == 0x7C && _settings.InterceptPhysicalMenuButton)
            {
                if (isKeyDownHook && _activeDiagSession is null && _guideMenuGuard.TryClaimQamMenuToggle(nowMs))
                {
                    _ = Task.Run(() => ToggleQamRequested?.Invoke());
                }
                return Win32Interop.CallNextHookEx(hookHandle, nCode, wParam, lParam);
            }

            // Track Ctrl/Win modifiers and intercept physical OSK key (Ctrl+Win+O) BEFORE LLKHF_INJECTED skip.
            // Pure lock-free execution on the dedicated hook thread prevents 300ms LowLevelHooksTimeout eviction
            // and catches single-packet HID [LCtrl, LWin, O] bursts where GetAsyncKeyState lags behind the hook.
            bool asyncCtrl = false;
            bool asyncWin = false;
            if (kb.vkCode == Win32Interop.VK_O && isKeyDownHook && _settings.InterceptPhysicalOskButton)
            {
                asyncCtrl = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_CONTROL) & 0x8000) != 0 ||
                            (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LCONTROL) & 0x8000) != 0 ||
                            (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RCONTROL) & 0x8000) != 0;
                asyncWin = (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LWIN) & 0x8000) != 0 ||
                           (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RWIN) & 0x8000) != 0;
            }

            var oskAction = _oskChordTracker.ProcessKeyEvent(
                kb.vkCode,
                isKeyDownHook,
                isKeyUpHook,
                kb.dwExtraInfo,
                isInjected,
                _settings.InterceptPhysicalOskButton,
                asyncCtrl,
                asyncWin,
                nowMs);

            if (oskAction == PhysicalOskChordAction.SwallowKeyDownAndTrigger)
            {
                // Lock-free snapshot read BEFORE Ctrl/Win or synthetic chord break auto-dismisses Gamepad TabTip.
                bool shouldClose = HandheldToolboxService.ShouldCloseFromHookSnapshotFast();
                // Queue chord-break asynchronously so WH_KEYBOARD_LL never blocks or re-enters SendInput (< 0.05ms return).
                ThreadPool.UnsafeQueueUserWorkItem(_ => Win32Interop.SendSyntheticChordBreak(), null);

                long lastTriggerMs = Interlocked.Read(ref _lastOskTriggerTickMs);
                if (nowMs - lastTriggerMs >= 420 &&
                    Interlocked.CompareExchange(ref _oskReleaseDispatchPending, 1, 0) == 0)
                {
                    Interlocked.Exchange(ref _lastOskTriggerTickMs, nowMs);
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            // Match GPD Tool 1.66: wait for physical Ctrl+Win+O keys to release + 50ms settle
                            for (int elapsed = 0; elapsed < 600; elapsed += 15)
                            {
                                bool anyHeld =
                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_O) & 0x8000) != 0 ||
                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_CONTROL) & 0x8000) != 0 ||
                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LCONTROL) & 0x8000) != 0 ||
                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RCONTROL) & 0x8000) != 0 ||
                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LWIN) & 0x8000) != 0 ||
                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RWIN) & 0x8000) != 0;
                                if (!anyHeld) break;
                                await Task.Delay(15).ConfigureAwait(false);
                            }
                            await Task.Delay(50).ConfigureAwait(false);
                            ToggleOnScreenKeyboardRequested?.Invoke(shouldClose);
                        }
                        finally
                        {
                            Interlocked.Exchange(ref _oskReleaseDispatchPending, 0);
                        }
                    });
                }
                return 1;
            }

            if (oskAction is PhysicalOskChordAction.SwallowKeyDownRepeat or PhysicalOskChordAction.SwallowKeyUp)
            {
                return 1;
            }

            if (isInjected)
            {
                return Win32Interop.CallNextHookEx(hookHandle, nCode, wParam, lParam);
            }

            // Suppress GPD Win 5 firmware's unconditional raw F14 (0x7D) / F15 (0x7E) duplicate keystrokes
            // when L4/R4 are mapped to other keys (or disabled) so games/apps only receive the programmed key.
            if (kb.vkCode == 0x7D && _suppressFirmwareGhostF14)
            {
                return 1;
            }
            if (kb.vkCode == 0x7E && _suppressFirmwareGhostF15)
            {
                return 1;
            }
        }
        return Win32Interop.CallNextHookEx(hookHandle, nCode, wParam, lParam);
    }

    private void TryRegisterHotkey(int id, HotkeyBinding binding)
    {
        if (binding is null || binding.VirtualKey == 0) return;
        Win32Interop.RegisterHotKey(_hotkeyWindowHwnd, id, binding.Modifiers | Win32Interop.MOD_NOREPEAT, binding.VirtualKey);
    }

    private void UnregisterGlobalHotkeys()
    {
        if (_hotkeyWindowHwnd == 0) return;
        Win32Interop.UnregisterHotKey(_hotkeyWindowHwnd, HotkeyQamId);
        Win32Interop.UnregisterHotKey(_hotkeyWindowHwnd, HotkeyInsertId);
        Win32Interop.UnregisterHotKey(_hotkeyWindowHwnd, HotkeyConsoleId);
        Win32Interop.UnregisterHotKey(_hotkeyWindowHwnd, HotkeyOsdId);
        Win32Interop.UnregisterHotKey(_hotkeyWindowHwnd, HotkeyPaddleQamF13Id);
        Win32Interop.UnregisterHotKey(_hotkeyWindowHwnd, HotkeyPaddleOsdF14Id);
        Win32Interop.UnregisterHotKey(_hotkeyWindowHwnd, HotkeyPaddleInsF15Id);
        Win32Interop.UnregisterHotKey(_hotkeyWindowHwnd, HotkeyPaddleConsoleF16Id);
    }

    private readonly Dictionary<int, long> _lastHotkeyTickMs = new();

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_INPUT)
        {
            HandleRawInput(lParam);
            return 0;
        }

        if (msg == Win32Interop.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            long now = Environment.TickCount64;
            if (_activeDiagSession is { } diagHot)
            {
                bool isMenuHk = id is HotkeyQamId or HotkeyPaddleQamF13Id;
                diagHot.Record(now, "RegisterHotKey", $"WM_HOTKEY id=0x{id:X}", $"{id:X4}", wouldTriggerQam: isMenuHk);
                if (isMenuHk)
                {
                    handled = true;
                    return 0;
                }
            }

            if (_lastHotkeyTickMs.TryGetValue(id, out long prev) && now - prev < 280)
            {
                handled = true;
                return 0;
            }
            _lastHotkeyTickMs[id] = now;

            if (id is HotkeyQamId or HotkeyPaddleQamF13Id)
            {
                if (!_learningQamKey && _guideMenuGuard.TryClaimQamMenuToggle(now))
                {
                    ToggleQamRequested?.Invoke();
                }
                handled = true;
            }
            else if (id is HotkeyInsertId or HotkeyPaddleInsF15Id)
            {
                SendInsertToGameRequested?.Invoke();
                handled = true;
            }
            else if (id is HotkeyConsoleId or HotkeyPaddleConsoleF16Id)
            {
                ToggleConsoleRequested?.Invoke();
                handled = true;
            }
            else if (id is HotkeyOsdId or HotkeyPaddleOsdF14Id)
            {
                CycleOsdRequested?.Invoke();
                handled = true;
            }
        }
        return 0;
    }

    private void HandleRawInput(nint hRawInput)
    {
        if (hRawInput == 0)
        {
            return;
        }

        uint headerSize = (uint)Marshal.SizeOf<Win32Interop.RAWINPUTHEADER>();
        uint dwSize = 0;
        if (Win32Interop.GetRawInputData(hRawInput, Win32Interop.RID_INPUT, 0, ref dwSize, headerSize) != 0 ||
            dwSize < headerSize ||
            dwSize > 4096)
        {
            return;
        }

        nint buf = Marshal.AllocHGlobal((int)dwSize);
        try
        {
            uint read = Win32Interop.GetRawInputData(hRawInput, Win32Interop.RID_INPUT, buf, ref dwSize, headerSize);
            if (read == uint.MaxValue || read < headerSize)
            {
                return;
            }

            var header = Marshal.PtrToStructure<Win32Interop.RAWINPUTHEADER>(buf);
            if (header.dwType == Win32Interop.RIM_TYPEKEYBOARD)
            {
                if (read < headerSize + (uint)Marshal.SizeOf<Win32Interop.RAWKEYBOARD>())
                {
                    return;
                }

                var rk = Marshal.PtrToStructure<Win32Interop.RAWKEYBOARD>(buf + (int)headerSize);
                if ((rk.Flags & Win32Interop.RI_KEY_BREAK) != 0)
                {
                    return;
                }

                bool matches = RawKeyboardMenuMatcher.IsF13KeyDown(rk.VKey, rk.MakeCode, rk.Flags);
                long now = Environment.TickCount64;
                if (_learningQamKey)
                {
                    TryEmitLearnedQamKey(rk.VKey, now);
                    return;
                }
                if (_activeDiagSession is { } diag)
                {
                    diag.Record(
                        now,
                        "RawInputKbd",
                        $"vk=0x{rk.VKey:X2} make=0x{rk.MakeCode:X2} flags=0x{rk.Flags:X2}",
                        $"{rk.VKey:X2}-{rk.MakeCode:X2}-{rk.Flags:X2}",
                        wouldTriggerQam: matches && _settings.InterceptPhysicalMenuButton);
                    return;
                }

                if (MatchesCustomQamHotkey(rk.VKey, ReadCurrentAsyncModifiers()) && _guideMenuGuard.TryClaimQamMenuToggle(now))
                {
                    _ = Task.Run(() => ToggleQamRequested?.Invoke());
                }
                else if (_settings.InterceptPhysicalMenuButton && matches && _guideMenuGuard.TryClaimQamMenuToggle(now))
                {
                    _ = Task.Run(() => ToggleQamRequested?.Invoke());
                }

                // Self-healing WH_KEYBOARD_LL dropout watchdog: if hardware RawInput sees keystrokes
                // while WH_KEYBOARD_LL has been silent for >400ms, recheck after 80ms and reinstall if needed.
                if (_oskRawFallbackGuard.ShouldScheduleWatchdogCheck(now, Volatile.Read(ref _lastKeyboardHookHitTickMs)) &&
                    Interlocked.CompareExchange(ref _hookWatchdogPending, 1, 0) == 0)
                {
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(80).ConfigureAwait(false);
                            long recheckNow = Environment.TickCount64;
                            string fgClass = Win32Interop.GetForegroundWindowClassName();
                            bool isUiAccessKbd =
                                string.Equals(fgClass, "OSKMainClass", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(fgClass, "IPTip_Main_Window", StringComparison.OrdinalIgnoreCase);

                            if (_oskRawFallbackGuard.TryClaimWatchdogReinstall(
                                    recheckNow,
                                    Volatile.Read(ref _lastKeyboardHookHitTickMs),
                                    isUiAccessKbd))
                            {
                                ReinstallKeyboardHook();
                            }
                        }
                        catch
                        {
                            // Ignore transient watchdog errors
                        }
                        finally
                        {
                            Interlocked.Exchange(ref _hookWatchdogPending, 0);
                        }
                    });
                }

                // RawInput Ctrl+Win fallback guard: catches physical OSK chord bursts (e.g. 0x11 -> 0x5B within 150ms)
                // so any leaked legacy osk.exe is terminated immediately and TabTip is toggled seamlessly without double-firing.
                bool wantModernOsk = _settings.InterceptPhysicalOskButton &&
                                     !string.Equals((_settings.PreferredOskMode ?? "tabtip").Trim(), "osk", StringComparison.OrdinalIgnoreCase);
                if (wantModernOsk && _oskRawFallbackGuard.ProcessRawKeyDown(rk.VKey, now))
                {
                    bool shouldCloseSnapshot = HandheldToolboxService.ShouldCloseFromHookSnapshotFast();
                    if (Interlocked.CompareExchange(ref _rawOskWatchPending, 1, 0) == 0)
                    {
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                bool hadOskBefore = HandheldToolboxService.IsLegacyOskProcessRunning();
                                for (int elapsed = 0; elapsed <= 500; elapsed += 35)
                                {
                                    if (HandheldToolboxService.IsLegacyOskProcessRunning())
                                    {
                                        HandheldToolboxService.TryDismissLegacyOsk();
                                        long detectNow = Environment.TickCount64;
                                        var resolution = _oskRawFallbackGuard.EvaluateLeakedOskAction(
                                            detectNow,
                                            Interlocked.Read(ref _lastOskTriggerTickMs));

                                        if (resolution == LeakedOskResolution.DismissLegacyOskAndTriggerTabTip)
                                        {
                                            ReinstallKeyboardHook();
                                            Interlocked.Exchange(ref _lastOskTriggerTickMs, detectNow);
                                            for (int relElapsed = 0; relElapsed < 600; relElapsed += 15)
                                            {
                                                bool anyHeld =
                                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_O) & 0x8000) != 0 ||
                                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_CONTROL) & 0x8000) != 0 ||
                                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LCONTROL) & 0x8000) != 0 ||
                                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RCONTROL) & 0x8000) != 0 ||
                                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_LWIN) & 0x8000) != 0 ||
                                                    (Win32Interop.GetAsyncKeyState(Win32Interop.VK_RWIN) & 0x8000) != 0;
                                                if (!anyHeld) break;
                                                await Task.Delay(15).ConfigureAwait(false);
                                            }
                                            await Task.Delay(50).ConfigureAwait(false);
                                            ToggleOnScreenKeyboardRequested?.Invoke(shouldCloseSnapshot);
                                        }
                                        else
                                        {
                                            _ = hadOskBefore;
                                        }
                                        break;
                                    }
                                    await Task.Delay(35).ConfigureAwait(false);
                                }
                            }
                            catch
                            {
                                // Ignore transient RawInput OSK fallback errors
                            }
                            finally
                            {
                                Interlocked.Exchange(ref _rawOskWatchPending, 0);
                            }
                        });
                    }
                }
            }
            else if (header.dwType == Win32Interop.RIM_TYPEHID)
            {
                uint rawHidSize = (uint)Marshal.SizeOf<Win32Interop.RAWHID>();
                if (read < headerSize + rawHidSize)
                {
                    return;
                }

                var rawHid = Marshal.PtrToStructure<Win32Interop.RAWHID>(buf + (int)headerSize);
                int dataOffset = (int)(headerSize + rawHidSize);
                int avail = (int)read - dataOffset;
                long totalRaw = (long)rawHid.dwSizeHid * rawHid.dwCount;
                if (avail <= 0 || totalRaw <= 0)
                {
                    return;
                }

                int copyLen = (int)Math.Min(avail, Math.Min(totalRaw, 256));
                var rawBytes = new byte[copyLen];
                Marshal.Copy(buf + dataOffset, rawBytes, 0, copyLen);

                uint vid = 0, pid = 0;
                ushort up = 0, u = 0;
                if (header.hDevice != 0)
                {
                    uint devInfoSize = (uint)Marshal.SizeOf<Win32Interop.RID_DEVICE_INFO>();
                    nint devInfoBuf = Marshal.AllocHGlobal((int)devInfoSize);
                    try
                    {
                        Marshal.WriteInt32(devInfoBuf, (int)devInfoSize);
                        if (Win32Interop.GetRawInputDeviceInfoW(header.hDevice, Win32Interop.RIDI_DEVICEINFO, devInfoBuf, ref devInfoSize) != uint.MaxValue)
                        {
                            var info = Marshal.PtrToStructure<Win32Interop.RID_DEVICE_INFO>(devInfoBuf);
                            if (info.dwType == Win32Interop.RIM_TYPEHID)
                            {
                                vid = info.hid.dwVendorId;
                                pid = info.hid.dwProductId;
                                up = info.hid.usUsagePage;
                                u = info.hid.usUsage;
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(devInfoBuf);
                    }
                }

                bool isGpdVendorMenu = up == 0xFF00 &&
                                       vid == 0x2F24 &&
                                       !GpdControllerService.IsConfigTransferActive &&
                                       _rawHidParser.ProcessReport(rawBytes);

                long now = Environment.TickCount64;
                if (_activeDiagSession is { } diag)
                {
                    string hex = BitConverter.ToString(rawBytes, 0, Math.Min(16, rawBytes.Length));
                    diag.Record(
                        now,
                        "RawInputHid",
                        $"VID={vid:X4} PID={pid:X4} UP=0x{up:X4} U=0x{u:X4} len={rawBytes.Length}",
                        hex,
                        wouldTriggerQam: isGpdVendorMenu && _settings.InterceptPhysicalMenuButton);
                    return;
                }

                if (_settings.InterceptPhysicalMenuButton && isGpdVendorMenu && !_learningQamKey && _guideMenuGuard.TryClaimQamMenuToggle(now))
                {
                    _ = Task.Run(() => ToggleQamRequested?.Invoke());
                }
            }
        }
        catch
        {
            // Ignore malformed or transient raw input packets
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                bool f13AsyncDown = (Win32Interop.GetAsyncKeyState(0x7C) & 0x8000) != 0;
                if (f13AsyncDown && !_prevAsyncF13Down && _settings.InterceptPhysicalMenuButton && !_learningQamKey)
                {
                    long nowTick = Environment.TickCount64;
                    if (_activeDiagSession is { } diagAsync)
                    {
                        diagAsync.Record(nowTick, "AsyncKeyState", "GetAsyncKeyState(VK_F13 0x7C) 上升沿", "7C", wouldTriggerQam: true);
                    }
                    else if (_guideMenuGuard.TryClaimQamMenuToggle(nowTick))
                    {
                        ToggleQamRequested?.Invoke();
                    }
                }
                _prevAsyncF13Down = f13AsyncDown;

                if (XInputInterop.TryGetCombinedGamepadState(out var gamepad, out int count))
                {
                    _latestGamepadSnapshot = new GamepadInputSnapshot(
                        true,
                        gamepad.wButtons,
                        gamepad.bLeftTrigger,
                        gamepad.bRightTrigger,
                        gamepad.sThumbLX,
                        gamepad.sThumbLY,
                        gamepad.sThumbRX,
                        gamepad.sThumbRY);

                    if (count != ConnectedControllerCount)
                    {
                        ConnectedControllerCount = count;
                        GamepadCountChanged?.Invoke(count);
                    }

                    var buttons = (XInputButtons)gamepad.wButtons & XInputInterop.KnownButtonsMask;

                    if (ObserveComboRecording(buttons, connected: true))
                    {
                        _prevButtons = buttons;
                        await Task.Delay(12, ct).ConfigureAwait(false);
                        continue;
                    }

                    if (_recordingBackButtonGamepad)
                    {
                        var curCodes = ExtractV2GamepadCodes(gamepad, buttons);
                        if (_recordBackWaitRelease)
                        {
                            if (curCodes.Count == 0)
                            {
                                _recordBackWaitRelease = false;
                            }
                            _prevButtons = buttons;
                            await Task.Delay(12, ct).ConfigureAwait(false);
                            continue;
                        }
                        if (curCodes.Count > 0)
                        {
                            foreach (ushort code in curCodes)
                            {
                                if (_recordedBackButtonCodes.Count < 4)
                                {
                                    _recordedBackButtonCodes.Add(code);
                                }
                            }
                        }
                        else if (_recordedBackButtonCodes.Count > 0)
                        {
                            var captured = _recordedBackButtonCodes.ToList();
                            _recordingBackButtonGamepad = false;
                            _recordedBackButtonCodes.Clear();
                            _suppressNavigationUntilRelease = true;
                            _directionRepeatAt.Clear();
                            BackButtonGamepadRecorded?.Invoke(captured);
                        }

                        _prevButtons = buttons;
                        await Task.Delay(12, ct).ConfigureAwait(false);
                        continue;
                    }

                    if (Interlocked.Exchange(ref _resetGamepadNavigation, 0) != 0)
                    {
                        _suppressNavigationUntilRelease = true;
                        _chords.ClearPendingNavigation();
                        _directionRepeatAt.Clear();
                        ReleaseHeldMouseButtons();
                    }

                    if (_activeDiagSession is { } diagX && buttons != _prevButtons)
                    {
                        diagX.Record(
                            Environment.TickCount64,
                            "XInputEx",
                            $"wButtons=0x{gamepad.wButtons:X4} Guide={(buttons.HasFlag(XInputButtons.Guide) ? 1 : 0)} LT={gamepad.bLeftTrigger} RT={gamepad.bRightTrigger}",
                            $"{gamepad.wButtons:X4}",
                            wouldTriggerQam: buttons.HasFlag(XInputButtons.Guide) && _settings.InterceptGuideMenuButton);
                    }

                    // 0. Check solo short-press of XInput hidden Guide/Menu button (0x0400 via XInputGetStateEx #100)
                    // Matches GPDTool's dual-channel 0x0400007C (Guide + F13) while preserving Steam Guide+Button chords.
                    if (_settings.InterceptGuideMenuButton && _activeDiagSession is null)
                    {
                        bool guideDown = buttons.HasFlag(XInputButtons.Guide);
                        bool otherActive = (buttons & XInputInterop.KnownNonGuideButtonsMask) != XInputButtons.None ||
                                           gamepad.bLeftTrigger > 30 || gamepad.bRightTrigger > 30;
                        if (_guideMenuGuard.UpdateGuideState(guideDown, otherActive, Environment.TickCount64))
                        {
                            _suppressNavigationUntilRelease = true;
                            _directionRepeatAt.Clear();
                            ToggleQamRequested?.Invoke();
                        }
                    }
                    else if (!_settings.InterceptGuideMenuButton)
                    {
                        _guideMenuGuard.Reset();
                    }

                    string? target = GetGamepadTarget(out long gameBarRouteId);
                    var chord = _chords.Update(buttons, _prevButtons, _gamepadBindings, target is not null);
                    if (chord.Command is not null || (buttons & XInputButtons.Guide) != 0)
                    {
                        _suppressNavigationUntilRelease = true;
                        _directionRepeatAt.Clear();
                        switch (chord.Command)
                        {
                            case GamepadCommand.Console: ToggleConsoleRequested?.Invoke(); break;
                            case GamepadCommand.Qam: ToggleQamRequested?.Invoke(); break;
                            case GamepadCommand.Insert: SendInsertToGameRequested?.Invoke(); break;
                            case GamepadCommand.Osd: CycleOsdRequested?.Invoke(); break;
                            case GamepadCommand.Mouse: ToggleMouseModeRequested?.Invoke(); break;
                        }
                    }

                    if (buttons == XInputButtons.None &&
                        gamepad.bLeftTrigger <= 30 &&
                        gamepad.bRightTrigger <= 30 &&
                        Math.Abs((int)gamepad.sThumbLX) <= StickThreshold &&
                        Math.Abs((int)gamepad.sThumbLY) <= StickThreshold)
                    {
                        _suppressNavigationUntilRelease = false;
                    }

                    // 3. When HaloDeck UI is active, translate buttons + sticks to UI navigation;
                    //    otherwise if Desktop Mouse Mode is enabled, drive pointer/wheel/clicks.
                    bool navigationReady = !IsNavigationWaitingForRelease && !_recordingGyroTrigger;
                    if (target is not null && navigationReady)
                    {
                        var pressed = (buttons & ~_prevButtons & ~chord.Deferred) | chord.Released;
                        DispatchButtonAction(pressed, XInputButtons.A, "A", target, gameBarRouteId);
                        DispatchButtonAction(pressed, XInputButtons.B, "B", target, gameBarRouteId);
                        DispatchButtonAction(pressed, XInputButtons.X, "X", target, gameBarRouteId);
                        DispatchButtonAction(pressed, XInputButtons.Y, "Y", target, gameBarRouteId);
                        DispatchButtonAction(pressed, XInputButtons.LeftShoulder, "LB", target, gameBarRouteId);
                        DispatchButtonAction(pressed, XInputButtons.RightShoulder, "RB", target, gameBarRouteId);
                        DispatchButtonAction(pressed, XInputButtons.Start, "START", target, gameBarRouteId);

                        var now = DateTime.UtcNow;
                        DispatchButtonAction(chord.Released, XInputButtons.DPadUp, "UP", target, gameBarRouteId);
                        HandleDirectionalRepeat("UP",
                            (buttons & ~chord.Deferred).HasFlag(XInputButtons.DPadUp) || gamepad.sThumbLY > StickThreshold,
                            _prevButtons.HasFlag(XInputButtons.DPadUp),
                            now, target, gameBarRouteId);
                        DispatchButtonAction(chord.Released, XInputButtons.DPadDown, "DOWN", target, gameBarRouteId);
                        HandleDirectionalRepeat("DOWN",
                            (buttons & ~chord.Deferred).HasFlag(XInputButtons.DPadDown) || gamepad.sThumbLY < -StickThreshold,
                            _prevButtons.HasFlag(XInputButtons.DPadDown),
                            now, target, gameBarRouteId);
                        DispatchButtonAction(chord.Released, XInputButtons.DPadLeft, "LEFT", target, gameBarRouteId);
                        HandleDirectionalRepeat("LEFT",
                            (buttons & ~chord.Deferred).HasFlag(XInputButtons.DPadLeft) || gamepad.sThumbLX < -StickThreshold,
                            _prevButtons.HasFlag(XInputButtons.DPadLeft),
                            now, target, gameBarRouteId);
                        DispatchButtonAction(chord.Released, XInputButtons.DPadRight, "RIGHT", target, gameBarRouteId);
                        HandleDirectionalRepeat("RIGHT",
                            (buttons & ~chord.Deferred).HasFlag(XInputButtons.DPadRight) || gamepad.sThumbLX > StickThreshold,
                            _prevButtons.HasFlag(XInputButtons.DPadRight),
                            now, target, gameBarRouteId);
                    }
                    else if (target is null && !IsGameBarOverlayOpen && _gamepadMouseModeEnabled && navigationReady)
                    {
                        ProcessDesktopMouseTick(gamepad, buttons);
                    }

                    _prevButtons = buttons;
                }
                else
                {
                    ObserveComboRecording(XInputButtons.None, connected: false);
                    _chords.Reset();
                    if (ConnectedControllerCount == 0)
                    {
                        await Task.Delay(12, ct).ConfigureAwait(false);
                        continue;
                    }
                    _latestGamepadSnapshot = GamepadInputSnapshot.Empty;
                    ConnectedControllerCount = 0;
                    _prevButtons = XInputButtons.None;
                    _suppressNavigationUntilRelease = false;
                    _directionRepeatAt.Clear();
                    ReleaseHeldMouseButtons();
                    GamepadCountChanged?.Invoke(0);
                }

                await Task.Delay(10, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                await Task.Delay(50, ct).ConfigureAwait(false);
            }
        }
    }

    private static List<ushort> ExtractV2GamepadCodes(XInputGamepad gp, XInputButtons buttons)
    {
        var codes = new List<ushort>();
        if (buttons.HasFlag(XInputButtons.DPadUp)) codes.Add(0x8000);
        if (buttons.HasFlag(XInputButtons.DPadDown)) codes.Add(0x8001);
        if (buttons.HasFlag(XInputButtons.DPadLeft)) codes.Add(0x8002);
        if (buttons.HasFlag(XInputButtons.DPadRight)) codes.Add(0x8003);
        if (buttons.HasFlag(XInputButtons.Start)) codes.Add(0x8004);
        if (buttons.HasFlag(XInputButtons.Back)) codes.Add(0x8005);
        if (buttons.HasFlag(XInputButtons.A)) codes.Add(0x8007);
        if (buttons.HasFlag(XInputButtons.B)) codes.Add(0x8008);
        if (buttons.HasFlag(XInputButtons.X)) codes.Add(0x8009);
        if (buttons.HasFlag(XInputButtons.Y)) codes.Add(0x800A);
        if (buttons.HasFlag(XInputButtons.LeftShoulder)) codes.Add(0x800B);
        if (buttons.HasFlag(XInputButtons.RightShoulder)) codes.Add(0x800C);
        if (gp.bLeftTrigger > 65) codes.Add(0x800D);
        if (gp.bRightTrigger > 65) codes.Add(0x800E);
        if (buttons.HasFlag(XInputButtons.LeftThumb)) codes.Add(0x800F);
        if (buttons.HasFlag(XInputButtons.RightThumb)) codes.Add(0x8010);
        return codes;
    }

    private void DispatchButtonAction(XInputButtons newlyPressed, XInputButtons flag, string actionName, string target, long gameBarRouteId)
    {
        if (newlyPressed.HasFlag(flag))
        {
            UiGamepadAction?.Invoke(actionName, target, gameBarRouteId);
        }
    }

    private void HandleDirectionalRepeat(string direction, bool isHeld, bool wasDpadHeld, DateTime now, string target, long gameBarRouteId)
    {
        if (!isHeld)
        {
            _directionRepeatAt.Remove(direction);
            return;
        }

        if (!_directionRepeatAt.TryGetValue(direction, out var nextAt))
        {
            _directionRepeatAt[direction] = now.AddMilliseconds(InitialRepeatMs);
            UiGamepadAction?.Invoke(direction, target, gameBarRouteId);
        }
        else if (now >= nextAt || (!wasDpadHeld && nextAt > now.AddMilliseconds(InitialRepeatMs)))
        {
            _directionRepeatAt[direction] = now.AddMilliseconds(RepeatIntervalMs);
            UiGamepadAction?.Invoke(direction, target, gameBarRouteId);
        }
    }

    private void ProcessDesktopMouseTick(XInputGamepad gp, XInputButtons buttons)
    {
        double speedScale = gp.bLeftTrigger > 120 ? 0.35 : 1.0;

        static double NormalizeAxis(short raw)
        {
            int abs = Math.Abs((int)raw);
            if (abs <= MouseStickDeadzone) return 0;
            double norm = (abs - MouseStickDeadzone) / (32767.0 - MouseStickDeadzone);
            return Math.Sign(raw) * Math.Pow(Math.Clamp(norm, 0, 1), 1.65);
        }

        double nx = NormalizeAxis(gp.sThumbLX);
        double ny = NormalizeAxis(gp.sThumbLY);
        if (nx != 0 || ny != 0)
        {
            const double maxPxPerTick = 16.0;
            _mouseCarryX += nx * maxPxPerTick * speedScale;
            _mouseCarryY += -ny * maxPxPerTick * speedScale;

            int dx = (int)Math.Truncate(_mouseCarryX);
            int dy = (int)Math.Truncate(_mouseCarryY);
            _mouseCarryX -= dx;
            _mouseCarryY -= dy;
            if (dx != 0 || dy != 0)
            {
                Win32Interop.SendMouseMove(dx, dy);
            }
        }
        else
        {
            _mouseCarryX = 0;
            _mouseCarryY = 0;
        }

        double ry = NormalizeAxis(gp.sThumbRY);
        if (ry != 0)
        {
            _wheelCarry += ry * 32.0;
            int wDelta = (int)Math.Truncate(_wheelCarry);
            if (Math.Abs(wDelta) >= 15)
            {
                _wheelCarry -= wDelta;
                Win32Interop.SendMouseWheel(wDelta);
            }
        }
        else
        {
            _wheelCarry = 0;
        }

        bool wantLeft = buttons.HasFlag(XInputButtons.A);
        bool wantRight = buttons.HasFlag(XInputButtons.B);
        if (((wantLeft && !_mouseLeftHeld) || (wantRight && !_mouseRightHeld)) &&
            !ForegroundGuard.TryAllow("InputHubService.ProcessDesktopMouseTick.Click"))
        {
            ReleaseHeldMouseButtons();
            SuppressUntilGamepadRelease();
            return;
        }
        if (wantLeft != _mouseLeftHeld)
        {
            _mouseLeftHeld = wantLeft;
            Win32Interop.SendMouseButton(isLeft: true, isDown: wantLeft);
        }

        if (wantRight != _mouseRightHeld)
        {
            _mouseRightHeld = wantRight;
            Win32Interop.SendMouseButton(isLeft: false, isDown: wantRight);
        }
    }

    private void ReleaseHeldMouseButtons()
    {
        if (_mouseLeftHeld)
        {
            _mouseLeftHeld = false;
            Win32Interop.SendMouseButton(isLeft: true, isDown: false);
        }
        if (_mouseRightHeld)
        {
            _mouseRightHeld = false;
            Win32Interop.SendMouseButton(isLeft: false, isDown: false);
        }
        _mouseCarryX = 0;
        _mouseCarryY = 0;
        _wheelCarry = 0;
    }

    public async Task<KeyCaptureSessionReport> RunMenuKeyDiagnosticAsync(
        int durationMs = 5000,
        GpdControllerConfig? gpdConfig = null,
        CancellationToken ct = default)
    {
        int clampedMs = Math.Clamp(durationMs, 2000, 10000);
        var session = new KeyCaptureDiagnosticSession(Environment.TickCount64);
        _activeDiagSession = session;
        try
        {
            await Task.Delay(clampedMs, ct).ConfigureAwait(false);
        }
        finally
        {
            _activeDiagSession = null;
            _guideMenuGuard.Reset();
        }

        bool gpdToolRunning = false;
        bool gpdToolElevated = false;
        try
        {
            var procs = Process.GetProcessesByName("GPDTool");
            foreach (var proc in procs)
            {
                using (proc)
                {
                    gpdToolRunning = true;
                    try
                    {
                        if (Win32Interop.IsProcessElevated((uint)proc.Id))
                        {
                            gpdToolElevated = true;
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }

        var (_, gpdSvcRunning) = PawnIoHardwareDaemon.ProbeWindowsServiceState("GPDToolService");

        nint activeHook = Volatile.Read(ref _keyboardHook);
        var env = new KeyCaptureEnvironmentInfo(
            SelfElevated: Win32Interop.IsCurrentProcessElevated(),
            RegisterHotKeyF13Ok: LastRegisterF13Success,
            RegisterHotKeyF13Error: LastRegisterF13Error,
            GpdVendorHidConnected: _vendorHidListener.IsConnected,
            GpdVendorHidDevice: _vendorHidListener.ConnectedDeviceLabel,
            GpdVendorHidError: _vendorHidListener.LastOpenError,
            XInputBackend: XInputInterop.ActiveBackendName,
            ConnectedXInputCount: ConnectedControllerCount,
            GpdToolRunning: gpdToolRunning,
            GpdToolElevated: gpdToolElevated,
            GpdToolServiceRunning: gpdSvcRunning,
            FirmwareX: gpdConfig?.FirmwareX ?? string.Empty,
            FirmwareK: gpdConfig?.FirmwareK ?? string.Empty,
            InterceptPhysicalMenuButton: _settings.InterceptPhysicalMenuButton,
            InterceptGuideMenuButton: _settings.InterceptGuideMenuButton,
            KeyboardHookInstalled: activeHook != 0,
            KeyboardHookHandle: activeHook.ToInt64(),
            KeyboardHookHitCount: Interlocked.Read(ref _keyboardHookHitCount),
            KeyboardHookLastError: Volatile.Read(ref _lastKeyboardHookError));

        return session.BuildReport(env, clampedMs);
    }

    public void Dispose()
    {
        _activeDiagSession = null;
        ReleaseHeldMouseButtons();
        _cts.Cancel();
        _vendorHidListener.RawReportReceived -= OnVendorHidRawReport;
        _vendorHidListener.MenuButtonPressed -= OnVendorHidMenuButtonPressed;
        _vendorHidListener.Dispose();
        RemoveKeyboardHook();
        UnregisterGlobalHotkeys();
        _hwndSource?.RemoveHook(WndProc);
        _cts.Dispose();
    }
}
