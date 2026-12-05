using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using HaloDeck.App.Bridge;
using HaloDeck.App.Native;
using HaloDeck.Core.Models;

namespace HaloDeck.App;

public partial class MainWindow : Window
{
    private readonly WebUiBridge _bridge;
    private Task? _webViewInitTask;
    private bool _allowClose;
    private bool _isFullscreen;
    private WindowStyle _savedStyle = WindowStyle.SingleBorderWindow;
    private WindowState _savedState = WindowState.Normal;
    private ResizeMode _savedResize = ResizeMode.CanResize;
    private WindowBackdropMode _backdropMode = WindowBackdropMode.None;
    private bool _solidLightTone;

    public bool WebViewInitialized { get; private set; }
    public event Action? CloseToTrayRequested;

    public MainWindow(WebUiBridge bridge)
    {
        _bridge = bridge;
        InitializeComponent();
        _backdropMode = _bridge.CurrentWindowBackdrop;
        _solidLightTone = UiThemeCatalog.IsLight(_bridge.Settings.UiTheme);
        StateChanged += (_, _) => UpdateRootPaddingForWindowState();

        var workArea = SystemParameters.WorkArea;
        if (Width > workArea.Width - 24)
        {
            Width = Math.Max(MinWidth, workArea.Width - 24);
        }
        if (Height > workArea.Height - 20)
        {
            Height = Math.Max(MinHeight, workArea.Height - 20);
        }

        Loaded += async (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Win32Interop.EnableRoundedCorners(hwnd);
            ApplyBackdrop(_bridge.CurrentWindowBackdrop, UiThemeCatalog.IsLight(_bridge.Settings.UiTheme));
            await EnsureInitializedOffscreenForVerifyAsync();
            if (IsVisible && Win32Interop.IsWindowOrChildForeground(hwnd) &&
                ForegroundGuard.TryAllow("MainWindow.Loaded.WebViewFocus")) ConsoleWebView.Focus();
        };
    }

    private void UpdateRootPaddingForWindowState()
    {
        // Compensate for WindowChrome 7px resize overhang when maximized (unless true borderless fullscreen)
        RootGrid.Margin = (WindowState == WindowState.Maximized && !_isFullscreen)
            ? new Thickness(7)
            : new Thickness(0);
    }

    public void BeginDragMove()
    {
        if (_isFullscreen || !ForegroundGuard.TryAllow("MainWindow.BeginDragMove")) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.BeginWindowDrag(hwnd);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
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
                    : (solidLightTone ? System.Windows.Media.Color.FromRgb(0xEB, 0xF1, 0xF9) : System.Windows.Media.Color.FromRgb(0x09, 0x0D, 0x16));
            }
        }

        if (isGlass)
        {
            Background = System.Windows.Media.Brushes.Transparent;
            RootGrid.Background = System.Windows.Media.Brushes.Transparent;
            ConsoleWebView.DefaultBackgroundColor = System.Drawing.Color.Transparent;
        }
        else
        {
            var wpfBrush = solidLightTone
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xEB, 0xF1, 0xF9))
                : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x09, 0x0D, 0x16));
            Background = wpfBrush;
            RootGrid.Background = wpfBrush;
            ConsoleWebView.DefaultBackgroundColor = solidLightTone
                ? System.Drawing.Color.FromArgb(0xFF, 0xEB, 0xF1, 0xF9)
                : System.Drawing.Color.FromArgb(0xFF, 0x09, 0x0D, 0x16);
        }
    }

    public Task EnsureInitializedOffscreenForVerifyAsync()
    {
        return _webViewInitTask ??= InitializeWebViewCoreAsync();
    }

    private async Task InitializeWebViewCoreAsync()
    {
        await _bridge.AttachWebViewAsync(ConsoleWebView, "console");
        WebViewInitialized = true;
        ApplyBackdrop(_backdropMode, _solidLightTone);
    }

    public void SetFullscreenMode(bool fullscreen)
    {
        if (_isFullscreen == fullscreen) return;
        if (IsVisible && !ForegroundGuard.TryAllow("MainWindow.SetFullscreenMode")) return;
        _isFullscreen = fullscreen;

        if (fullscreen)
        {
            _savedStyle = WindowStyle;
            _savedState = WindowState;
            _savedResize = ResizeMode;

            if (WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Normal;
            }
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = _savedStyle;
            ResizeMode = _savedResize;
            WindowState = _savedState;
            var hwnd = new WindowInteropHelper(this).Handle;
            Win32Interop.HideNativeCaptionButtons(hwnd);
        }
        UpdateRootPaddingForWindowState();
    }

    public void ToggleFullscreen() => SetFullscreenMode(!_isFullscreen);

    public void AllowRealClose() => _allowClose = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            if (CloseToTrayRequested is not null)
            {
                CloseToTrayRequested.Invoke();
            }
            else
            {
                Hide();
            }
            return;
        }
        base.OnClosing(e);
    }
}
