using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using HaloDeck.App.Bridge;
using HaloDeck.App.Native;
using HaloDeck.Core.Models;
using HaloDeck.Core.Services;

namespace HaloDeck.App;

public partial class QamWindow : Window
{
    private readonly WebUiBridge _bridge;
    private Task? _webViewInitTask;
    private nint _previousForegroundHwnd;
    private DateTime _shownAtUtc = DateTime.MinValue;
    private bool _isClosingShieldActive;
    private int _transitionVersion;
    private WindowBackdropMode _backdropMode = WindowBackdropMode.None;
    private bool _solidLightTone;

    public bool WebViewInitialized { get; private set; }
    public nint PreviousForegroundHwnd => _previousForegroundHwnd;
    public DateTime ShownAtUtc => _shownAtUtc;
    public bool IsClosingShieldActive => _isClosingShieldActive;
    public bool IsInteractiveVisible => IsVisible && !_isClosingShieldActive;
    public event Action? ClosingShieldChanged;

    public QamWindow(WebUiBridge bridge)
    {
        _bridge = bridge;
        InitializeComponent();
        _backdropMode = _bridge.CurrentWindowBackdrop;
        _solidLightTone = UiThemeCatalog.IsLight(_bridge.Settings.UiTheme);
        PositionOnRightEdge();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(PositionOnRightEdge);
    }

    protected override void OnClosed(EventArgs e)
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        base.OnClosed(e);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.ApplyFocusableTopmostOverlayStyle(hwnd);
        Win32Interop.EnableRoundedCorners(hwnd);
        ApplyBackdrop(_bridge.CurrentWindowBackdrop, UiThemeCatalog.IsLight(_bridge.Settings.UiTheme));
    }

    public void ApplyBackdrop(WindowBackdropMode mode, bool solidLightTone = false)
    {
        _backdropMode = mode;
        _solidLightTone = solidLightTone;
        bool isGlass = mode != WindowBackdropMode.None && Win32Interop.IsWin11BackdropSupported();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0)
        {
            Win32Interop.HideNativeCaptionButtons(hwnd);
            Win32Interop.EnableRoundedCorners(hwnd);
            isGlass = Win32Interop.ApplyWindowBackdrop(hwnd, mode);
            if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is HwndTarget target)
            {
                target.BackgroundColor = isGlass
                    ? Colors.Transparent
                    : (solidLightTone ? System.Windows.Media.Color.FromRgb(0xEB, 0xF1, 0xF9) : System.Windows.Media.Color.FromRgb(0x0E, 0x10, 0x14));
            }
        }

        if (isGlass)
        {
            bool lightGlass = mode is WindowBackdropMode.AcrylicLight or WindowBackdropMode.MicaLight;
            Background = System.Windows.Media.Brushes.Transparent;
            RootBorder.Background = System.Windows.Media.Brushes.Transparent;
            RootBorder.BorderBrush = new SolidColorBrush(lightGlass
                ? System.Windows.Media.Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)
                : System.Windows.Media.Color.FromArgb(0x45, 0xFF, 0xFF, 0xFF));
            QamWebView.DefaultBackgroundColor = System.Drawing.Color.Transparent;
        }
        else
        {
            var bgBrush = solidLightTone
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xEB, 0xF1, 0xF9))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0E, 0x10, 0x14));
            Background = bgBrush;
            RootBorder.Background = bgBrush;
            RootBorder.BorderBrush = new SolidColorBrush(solidLightTone
                ? System.Windows.Media.Color.FromRgb(0xCB, 0xD5, 0xE1)
                : System.Windows.Media.Color.FromRgb(0x23, 0x27, 0x30));
            QamWebView.DefaultBackgroundColor = solidLightTone
                ? System.Drawing.Color.FromArgb(0xFF, 0xEB, 0xF1, 0xF9)
                : System.Drawing.Color.FromArgb(0xFF, 0x0E, 0x10, 0x14);
        }
    }

    public void EnsureTopmostAboveGame(nint hudHwnd, bool forceReband = false)
    {
        if (!IsInteractiveVisible) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;

        Win32Interop.ApplyFocusableTopmostOverlayStyle(hwnd);
        if (forceReband || Win32Interop.HasVisibleWindowAbove(hwnd, allowedAboveHwnd: hudHwnd))
        {
            Win32Interop.RaiseTopmostNoActivate(hwnd, "QamWindow.EnsureTopmostAboveGame.ZOrder", forceReband);
        }

        nint foreground = Win32Interop.GetForegroundWindow();
        if (FrontendFocusArbitrator.ShouldReassertQamForeground(
                IsInteractiveVisible,
                (DateTime.UtcNow - _shownAtUtc).TotalMilliseconds,
                foreground,
                Win32Interop.IsWindowOrChildForeground(hwnd),
                gameBarOpen: ForegroundGuard.IsGameBarOpen(foreground)))
        {
            if (Win32Interop.ForceForegroundOverlay(hwnd, "QamWindow.EnsureTopmostAboveGame.Reassert") &&
                ForegroundGuard.TryAllow("QamWindow.EnsureTopmostAboveGame.Focus")) QamWebView.Focus();
        }
    }

    public async Task ToggleOverlayAsync()
    {
        if (IsInteractiveVisible)
        {
            await HideAndRestoreGameFocusAsync();
            return;
        }

        await ShowOverlayAsync();
    }

    public async Task ShowOverlayAsync()
    {
        if (!ForegroundGuard.TryAllow("QamWindow.ShowOverlayAsync.Show")) return;
        int ver = ++_transitionVersion;
        _isClosingShieldActive = false;
        Opacity = 1.0;
        IsHitTestVisible = true;

        var fg = Win32Interop.GetForegroundWindow();
        var selfMain = System.Windows.Application.Current.MainWindow is Window mw
            ? new WindowInteropHelper(mw).Handle
            : 0;
        var selfQam = new WindowInteropHelper(this).Handle;

        if (fg != 0 && fg != selfMain && fg != selfQam && ForegroundGuard.Classify(fg) != ForegroundOwner.GameBar)
        {
            Win32Interop.GetWindowThreadProcessId(fg, out uint fgPid);
            if (fgPid != (uint)Environment.ProcessId)
            {
                _previousForegroundHwnd = fg;
            }
        }

        _shownAtUtc = DateTime.UtcNow;
        _bridge.RefreshActiveGameForOverlay();
        _bridge.MuteActiveGameControllerInput(_previousForegroundHwnd);

        PositionOnRightEdge();
        if (!ForegroundGuard.TryAllow("QamWindow.ShowOverlayAsync.TopmostAndShow"))
        {
            _bridge.RestoreMutedGameControllerInput();
            return;
        }
        Topmost = true;
        Show();
        if (ForegroundGuard.TryAllow("QamWindow.ShowOverlayAsync.Activate")) Activate();

        var qamHwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.ApplyFocusableTopmostOverlayStyle(qamHwnd);
        Win32Interop.ForceForegroundOverlay(qamHwnd, "QamWindow.ShowOverlayAsync.ForceForeground");

        await (_webViewInitTask ??= InitializeWebViewCoreAsync());
        if (!IsVisible || ver != _transitionVersion) return;

        nint foreground = Win32Interop.GetForegroundWindow();
        bool qamIsForeground = Win32Interop.IsWindowOrChildForeground(qamHwnd);
        bool gameBarOpen = ForegroundGuard.IsGameBarOpen(foreground);
        if ((qamIsForeground && !gameBarOpen) ||
            FrontendFocusArbitrator.ShouldReassertQamForeground(IsInteractiveVisible,
                (DateTime.UtcNow - _shownAtUtc).TotalMilliseconds, foreground, qamIsForeground, gameBarOpen))
        {
            if (ForegroundGuard.TryAllow("QamWindow.ShowOverlayAsync.WebViewReady.Activate")) Activate();
            Win32Interop.ForceForegroundOverlay(qamHwnd, "QamWindow.ShowOverlayAsync.WebViewReady.ForceForeground");
            if (Win32Interop.IsWindowOrChildForeground(qamHwnd) &&
                ForegroundGuard.TryAllow("QamWindow.ShowOverlayAsync.WebViewReady.Focus")) QamWebView.Focus();
        }
        ClosingShieldChanged?.Invoke();
    }

    private async Task InitializeWebViewCoreAsync()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.EnableRoundedCorners(hwnd);
        await _bridge.AttachWebViewAsync(QamWebView, "qam");
        WebViewInitialized = true;
        ApplyBackdrop(_backdropMode, _solidLightTone);
    }

    public void HideWithoutRestoringGame(bool restoreController = true)
    {
        ++_transitionVersion;
        _isClosingShieldActive = false;
        Opacity = 1.0;
        IsHitTestVisible = true;
        if (IsVisible)
        {
            Hide();
        }
        PositionOnRightEdge();
        if (restoreController)
        {
            _bridge.RestoreMutedGameControllerInput();
        }
        ClosingShieldChanged?.Invoke();
    }

    public void HideAndRestoreGameFocus()
    {
        _ = HideAndRestoreGameFocusAsync();
    }

    public async Task HideAndRestoreGameFocusAsync(
        Func<bool>? isButtonHeldOverride = null,
        bool forceShield = false)
    {
        if (!IsVisible || _isClosingShieldActive) return;

        int ver = ++_transitionVersion;
        var holdCheck = isButtonHeldOverride ?? (() =>
            XInputInterop.HasAnyActiveButtonOrTrigger() ||
            (Win32Interop.GetAsyncKeyState(0x1B /* VK_ESCAPE */) & 0x8000) != 0);

        bool shouldShield = forceShield || FrontendFocusArbitrator.ShouldEngageCloseFocusShield(
            holdCheck(),
            XInputInterop.MillisecondsSinceLastButtonOrTrigger(),
            (Win32Interop.GetAsyncKeyState(0x1B) & 0x8000) != 0);

        if (shouldShield)
        {
            _isClosingShieldActive = true;
            IsHitTestVisible = false;

            // Instantly park native HWND + WebView2 child HWND offscreen in 0ms while keeping WS_VISIBLE
            // and retaining Win32 foreground focus on QamWindow so the game sees neither press nor release.
            var qamHwnd = new WindowInteropHelper(this).Handle;
            Left = -32000;
            Top = -32000;
            Win32Interop.ParkWindowOffscreenNoActivate(qamHwnd);
            ClosingShieldChanged?.Invoke();

            var maxDeadline = DateTime.UtcNow.AddMilliseconds(FrontendFocusArbitrator.MaxCloseReleaseWaitMs);
            int cleanMs = 0;
            while (DateTime.UtcNow < maxDeadline && ver == _transitionVersion)
            {
                if (holdCheck())
                {
                    cleanMs = 0;
                }
                else
                {
                    cleanMs += 10;
                    if (cleanMs >= FrontendFocusArbitrator.PostReleaseDrainMs)
                    {
                        break;
                    }
                }
                await Task.Delay(10);
            }

            if (ver != _transitionVersion) return;
        }

        _isClosingShieldActive = false;
        Opacity = 1.0;
        IsHitTestVisible = true;
        Hide();
        PositionOnRightEdge();
        _bridge.RestoreMutedGameControllerInput();

        if (_previousForegroundHwnd != 0 && Win32Interop.IsWindow(_previousForegroundHwnd))
        {
            Win32Interop.RestoreWindowFocusIfValid(_previousForegroundHwnd, "QamWindow.HideAndRestoreGameFocusAsync");
        }
        ClosingShieldChanged?.Invoke();
    }

    public void RepositionOnRightEdge() => PositionOnRightEdge();

    private void PositionOnRightEdge()
    {
        const double panelWidth = 440;
        var screenWidth = SystemParameters.PrimaryScreenWidth;
        var screenHeight = SystemParameters.PrimaryScreenHeight;
        double targetLeft = Math.Max(0, screenWidth - panelWidth);

        Width = panelWidth;
        Height = screenHeight;
        Left = targetLeft;
        Top = 0;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0 && PresentationSource.FromVisual(this)?.CompositionTarget is { } ct)
        {
            int pxX = (int)Math.Round(targetLeft * ct.TransformToDevice.M11);
            int pxW = (int)Math.Round(panelWidth * ct.TransformToDevice.M11);
            int pxH = (int)Math.Round(screenHeight * ct.TransformToDevice.M22);
            Win32Interop.SetWindowPos(
                hwnd,
                0,
                pxX,
                0,
                pxW,
                pxH,
                Win32Interop.SWP_NOZORDER | Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_NOOWNERZORDER);
        }
    }
}
