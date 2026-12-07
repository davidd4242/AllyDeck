using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Gaming.XboxGameBar;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel;
using Windows.ApplicationModel.AppService;
using Windows.Data.Json;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace AllyDeck.GameBarWidget
{
    /// <summary>
    /// 小组件页面：WebView2 加载包内 HaloDeck\WebUI（与 HaloDeck.exe 用的是同一份文件，打包时随 HaloDeck 发布输出一起进包），
    /// 以 ?mode=qam&amp;host=gamebar 进入 app.js 现有的 QAM 布局。页面的 chrome.webview.postMessage 原样转发给 HaloDeck.exe，
    /// HaloDeck 的回复和推送原样 PostWebMessageAsJson 回页面。
    /// </summary>
    public sealed partial class WidgetPage : Page
    {
        // 与 HaloDeck.exe 的 WPF WebView2 使用同一个虚拟主机名，页面里的绝对地址保持一致
        private const string VirtualHost = "app.halodeck.local";
        private const string StartUrl = "https://" + VirtualHost + "/index.html?mode=qam&host=gamebar";

        private XboxGameBarWidget _widget;
        private string _webFolder;
        private bool _initialized;
        private GamepadNavigator _gamepad;
        private readonly Stopwatch _navigationClock = Stopwatch.StartNew();
        private readonly GameBarNavigationInput _navigation;
        private static long _visibilitySequence;
        private long _navigationSequence;
        private AppServiceConnection _navigationConnection;
        private bool _widgetVisible;
        private bool _widgetActive;
        private bool _navigationDeclined;
        private bool _handshakeReceived;
        private string _displayMode;
        private string _activationMode;
        private string _recordingId;
        private string _recordingRequestId;
        private long _recordingDeadline;

        private enum NavigationReason { Loaded, WidgetStateChanged, Connected, Disconnected, HostGranted, HostRevoked, HostTimeout }

        public WidgetPage()
        {
            // 让 WebView2 的默认背景透明（ARGB=00FFFFFF），页面 body 为 transparent 时 Game Bar 自己的半透明面板会透出来。
            // 必须在创建 WebView2 控件（InitializeComponent）之前设置。
            Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "00FFFFFF");
            InitializeComponent();
            _navigation = new GameBarNavigationInput(PostGamepadAction, OnHostNavigationTimeout);
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _widget = e.Parameter as XboxGameBarWidget;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_gamepad != null) return;

            HostBridge.HostMessage += OnHostMessage;
            HostBridge.ConnectionChanged += OnConnectionChanged;
            if (_widget != null)
            {
                _widget.VisibleChanged += OnWidgetVisibleChanged;
                _widget.GameBarDisplayModeChanged += OnWidgetDisplayModeChanged;
            }
            UpdateBanner(HostBridge.IsConnected);

            _gamepad = new GamepadNavigator(Window.Current.CoreWindow, _widget);
            _gamepad.NavigationAction += OnGamepadNavigation;
            _gamepad.Tick += OnGamepadTick;
            _gamepad.Attach();
            Window.Current.CoreWindow.Activated += OnWindowActivated;
            WidgetLog.Write("gamepad: source=Local reason=" + NavigationReason.Loaded);
            SendWidgetState();

            // 先在后台拉起 / 通知 HaloDeck，WebView2 初始化和后台启动并行进行
            HostBridge.EnsureConnectedInBackground("widget opened");

            if (_initialized) return;
            _initialized = true;
            try
            {
                StatusText.Text = "正在初始化 WebView2…";
                await Web.EnsureCoreWebView2Async();
                CoreWebView2 core = Web.CoreWebView2;
                core.WebMessageReceived += OnWebMessageReceived;
                core.NavigationCompleted += OnNavigationCompleted;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsStatusBarEnabled = false;

                _webFolder = ResolveWebFolder();
                core.SetVirtualHostNameToFolderMapping(VirtualHost, _webFolder, CoreWebView2HostResourceAccessKind.Allow);
                core.Navigate(StartUrl);
            }
            catch (Exception ex)
            {
                WidgetLog.Write("WebView2 init failed: " + ex.GetType().Name);
                StatusText.Text = "WebView2 初始化失败：\n" + ex.Message + "\n\n日志：" + WidgetLog.LogPath;
                StatusPanel.Visibility = Visibility.Visible;
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            SendVisibility(false, false, _displayMode, _activationMode);
            Window.Current.CoreWindow.Activated -= OnWindowActivated;
            if (_gamepad != null)
            {
                _gamepad.NavigationAction -= OnGamepadNavigation;
                _gamepad.Tick -= OnGamepadTick;
                _gamepad.Detach();
                _gamepad = null;
            }
            HostBridge.HostMessage -= OnHostMessage;
            HostBridge.ConnectionChanged -= OnConnectionChanged;
            if (_widget != null)
            {
                _widget.VisibleChanged -= OnWidgetVisibleChanged;
                _widget.GameBarDisplayModeChanged -= OnWidgetDisplayModeChanged;
            }
        }

        private static string ResolveWebFolder()
        {
            // 打包后 HaloDeck 的发布输出在包内 HaloDeck\ 子目录，WebUI 就在它下面
            string root = Package.Current.InstalledLocation.Path;
            string[] candidates =
            {
                Path.Combine(root, "HaloDeck", "WebUI"),
                Path.Combine(root, "WebUI"),
            };
            foreach (string candidate in candidates)
            {
                if (File.Exists(Path.Combine(candidate, "index.html"))) return candidate;
            }
            throw new FileNotFoundException("包内找不到 HaloDeck\\WebUI\\index.html，已尝试：" + string.Join(" ; ", candidates));
        }

        private void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            WidgetLog.Write("navigation completed: success=" + args.IsSuccess + " status=" + args.WebErrorStatus);
            if (args.IsSuccess)
            {
                StatusPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                StatusText.Text = "页面加载失败：" + args.WebErrorStatus + "\n目录：" + _webFolder;
                StatusPanel.Visibility = Visibility.Visible;
            }
        }

        private async void OnWebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            string raw = args.WebMessageAsJson;
            try
            {
                TrackRecordingRequest(raw);
                await HostBridge.SendAsync(raw);
            }
            catch (Exception ex)
            {
                string id = TryGetRequestId(raw);
                if (id == _recordingRequestId) StopRecording();
                WidgetLog.Write("forward failed: " + ex.Message);
                if (!string.IsNullOrEmpty(id))
                {
                    PostError(sender, id, ex.Message);
                }
            }
        }

        // The host consumes controller input while recording a shortcut. Keep the
        // same behavior when Game Bar keys or WGI are supplying local navigation.
        private void TrackRecordingRequest(string raw)
        {
            if (!raw.Contains("RecordGamepadCombo")) return;
            JsonObject request;
            if (!JsonObject.TryParse(raw, out request)) return;
            string method = request.GetNamedString("method", "");
            string recordingId = request.GetNamedObject("payload", null)?.GetNamedString("recordingId", "");
            if (method == "beginRecordGamepadCombo" && Guid.TryParse(recordingId, out _))
            {
                _navigation.DiscardPending();
                _recordingId = recordingId;
                _recordingRequestId = request.GetNamedString("id", "");
                // The host recorder times out after 12 seconds. Bound suppression
                // even if the completion push is lost.
                _recordingDeadline = _navigationClock.ElapsedMilliseconds + 13000;
            }
            else if (method == "cancelRecordGamepadCombo" && recordingId == _recordingId)
            {
                StopRecording();
            }
        }

        private void StopRecording()
        {
            if (_recordingId == null) return;
            _navigation.DiscardPending();
            _recordingId = null;
            _recordingRequestId = null;
        }

        private void ObserveRecordingMessage(string json)
        {
            if (_recordingId == null || (!json.Contains(_recordingId) &&
                (string.IsNullOrEmpty(_recordingRequestId) || !json.Contains(_recordingRequestId)))) return;
            JsonObject message;
            if (!JsonObject.TryParse(json, out message)) return;
            if ((message.GetNamedString("eventName", "") == "gamepadComboRecorded" &&
                message.GetNamedObject("data", null)?.GetNamedString("recordingId", "") == _recordingId) ||
                (message.GetNamedString("type", "") == "response" &&
                message.GetNamedString("id", "") == _recordingRequestId && !message.GetNamedBoolean("ok", false)))
                StopRecording();
        }

        private static string TryGetRequestId(string raw)
        {
            try
            {
                JsonObject request = JsonObject.Parse(raw);
                return request.GetNamedString("id", string.Empty);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void PostError(CoreWebView2 target, string id, string error)
        {
            var msg = new JsonObject();
            msg["type"] = JsonValue.CreateStringValue("response");
            msg["id"] = JsonValue.CreateStringValue(id);
            msg["ok"] = JsonValue.CreateBooleanValue(false);
            msg["error"] = JsonValue.CreateStringValue(error ?? "AllyDeck 后台未连接");
            try { target.PostWebMessageAsJson(msg.Stringify()); } catch { }
        }

        private void OnHostMessage(object sender, string json)
        {
            RunOnUi(() =>
            {
                if (_gamepad == null || !ReferenceEquals(sender, HostBridge.CurrentConnection)) return;
                if (json.Contains("\"__allydeck\"") || json.Contains("\"gamepadAction\""))
                {
                    JsonObject message;
                    if (JsonObject.TryParse(json, out message))
                    {
                        string kind = message.GetNamedString("__allydeck", "");
                        if (kind == "navigationReady")
                        {
                            if (!_handshakeReceived) SendWidgetState(force: true);
                            return;
                        }
                        if (kind == "navigationState" || kind == "gamepadAction")
                        {
                            HandleNavigationMessage(sender, message, kind);
                            return;
                        }

                        // Ignore unscoped actions from older hosts.
                        if (message.GetNamedString("eventName", "") == "gamepadAction") return;
                    }
                }
                ObserveRecordingMessage(json);
                if (Web.CoreWebView2 != null) Web.CoreWebView2.PostWebMessageAsJson(json);
            });
        }

        private void OnGamepadNavigation(string action)
        {
            OnGamepadTick();
            if (_recordingId == null) _navigation.ObserveLocal(action, _navigationClock.ElapsedMilliseconds);
        }

        private void OnGamepadTick()
        {
            if (!ReferenceEquals(_navigationConnection, HostBridge.CurrentConnection)) SendWidgetState();
            long now = _navigationClock.ElapsedMilliseconds;
            if (_recordingId != null && now >= _recordingDeadline) StopRecording();
            _navigation.Advance(now);
        }

        private void HandleNavigationMessage(object sender, JsonObject message, string kind)
        {
            if (!ReferenceEquals(sender, _navigationConnection) ||
                message.GetNamedNumber("sequence", 0) != _navigationSequence ||
                (_widget != null && !_widget.Visible)) return;

            if (kind == "gamepadAction")
            {
                if (_recordingId == null)
                    _navigation.ObserveHost(message.GetNamedString("action", ""),
                        (long)message.GetNamedNumber("actionSequence", 0), _navigationClock.ElapsedMilliseconds);
                return;
            }

            _handshakeReceived = true;
            bool granted = message.GetNamedBoolean("granted", false);
            WidgetLog.Write("gamepad: handshakeGranted=" + granted + " declinedLocally=" + _navigationDeclined);
            if (!granted)
            {
                UseLocalNavigation(NavigationReason.HostRevoked, replayPending: _widgetVisible);
            }
            else if (_widgetActive && !_navigationDeclined && !_navigation.IsCentral)
            {
                _navigation.StartCentral();
                WidgetLog.Write("gamepad: source=Central reason=" + NavigationReason.HostGranted);
            }
        }

        private void UseLocalNavigation(NavigationReason reason, bool replayPending)
        {
            if (_navigation.IsCentral) WidgetLog.Write("gamepad: source=Local reason=" + reason);
            _navigation.UseLocal(replayPending);
        }

        private void OnHostNavigationTimeout()
        {
            _navigationDeclined = true;
            WidgetLog.Write("gamepad: source=Local reason=" + NavigationReason.HostTimeout);
            var msg = new JsonObject();
            msg["__allydeck"] = JsonValue.CreateStringValue("navigationFallback");
            msg["sequence"] = JsonValue.CreateNumberValue(_navigationSequence);
            HostBridge.SendControlIfConnected(_navigationConnection, msg.Stringify());
        }

        private void PostGamepadAction(string action)
        {
            if (Web.CoreWebView2 == null) return;
            var data = new JsonObject();
            data["action"] = JsonValue.CreateStringValue(action);
            data["target"] = JsonValue.CreateStringValue("gamebar");
            var msg = new JsonObject();
            msg["type"] = JsonValue.CreateStringValue("event");
            msg["eventName"] = JsonValue.CreateStringValue("gamepadAction");
            msg["data"] = data;
            try { Web.CoreWebView2.PostWebMessageAsJson(msg.Stringify()); }
            catch { WidgetLog.Write("gamepad: postFailed=True"); }
        }

        private void OnConnectionChanged(object sender, bool connected)
        {
            RunOnUi(() =>
            {
                if (_gamepad == null) return;
                UpdateBanner(HostBridge.IsConnected);
                SendWidgetState();
            });
        }

        private void OnWidgetVisibleChanged(XboxGameBarWidget sender, object args)
        {
            RunOnUi(() =>
            {
                SendWidgetState();
                if (sender.Visible) HostBridge.EnsureConnectedInBackground("widget visible");
            });
        }

        private void OnWidgetDisplayModeChanged(XboxGameBarWidget sender, object args)
            => RunOnUi(() => SendWidgetState());

        private void OnWindowActivated(CoreWindow sender, WindowActivatedEventArgs args)
            => SendWidgetState();

        private void SendWidgetState(bool force = false)
        {
            if (_gamepad == null) return;
            bool visible = _widget == null || _widget.Visible;
            XboxGameBarDisplayMode? display = _widget == null ? (XboxGameBarDisplayMode?)null : _widget.GameBarDisplayMode;
            CoreWindowActivationMode activation = Window.Current.CoreWindow.ActivationMode;
            bool active = visible && (display == null || display == XboxGameBarDisplayMode.Foreground) &&
                          activation == CoreWindowActivationMode.ActivatedInForeground;
            SendVisibility(visible, active, display?.ToString() ?? "Unknown", activation.ToString(), force);
        }

        private void SendVisibility(bool visible, bool active, string displayMode, string activationMode, bool force = false)
        {
            AppServiceConnection connection = HostBridge.CurrentConnection;
            bool connectionChanged = !ReferenceEquals(_navigationConnection, connection);
            if (!force && !connectionChanged && visible == _widgetVisible && active == _widgetActive &&
                displayMode == _displayMode && activationMode == _activationMode) return;

            NavigationReason reason = !connectionChanged ? NavigationReason.WidgetStateChanged :
                connection == null ? NavigationReason.Disconnected : NavigationReason.Connected;
            if (connectionChanged || !active) StopRecording();
            UseLocalNavigation(reason, replayPending: visible && active);
            _navigationConnection = connection;
            _navigationSequence = Interlocked.Increment(ref _visibilitySequence);
            _navigationDeclined = false;
            _handshakeReceived = false;
            _widgetVisible = visible;
            _widgetActive = active;
            _displayMode = displayMode;
            _activationMode = activationMode;

            bool requestNavigation = active && connection != null;
            WidgetLog.Write("gamepad: widgetVisibility visible=" + visible + " active=" + active +
                " displayMode=" + displayMode + " activationMode=" + activationMode + " handshakeRequested=" + requestNavigation);
            if (connection == null) return;
            var msg = new JsonObject();
            msg["__allydeck"] = JsonValue.CreateStringValue("widgetVisibility");
            msg["visible"] = JsonValue.CreateBooleanValue(visible);
            msg["active"] = JsonValue.CreateBooleanValue(active);
            msg["displayMode"] = JsonValue.CreateStringValue(displayMode);
            msg["activationMode"] = JsonValue.CreateStringValue(activationMode);
            msg["sequence"] = JsonValue.CreateNumberValue(_navigationSequence);
            msg["requestNavigation"] = JsonValue.CreateBooleanValue(requestNavigation);
            HostBridge.SendControlIfConnected(connection, msg.Stringify());
        }

        private void UpdateBanner(bool connected)
        {
            EngineBanner.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;
            EngineBannerText.Text = "正在启动 AllyDeck 引擎…（首次启动或提权确认可能需要几秒）";
        }

        private async void RunOnUi(Action action)
        {
            try
            {
                if (Dispatcher.HasThreadAccess) action();
                else await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => action());
            }
            catch (Exception ex)
            {
                WidgetLog.Write("ui dispatch failed: " + ex.GetType().Name);
            }
        }
    }
}
