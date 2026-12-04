using System;
using System.IO;
using Microsoft.Gaming.XboxGameBar;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel;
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

        public WidgetPage()
        {
            // 让 WebView2 的默认背景透明（ARGB=00FFFFFF），页面 body 为 transparent 时 Game Bar 自己的半透明面板会透出来。
            // 必须在创建 WebView2 控件（InitializeComponent）之前设置。
            Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "00FFFFFF");
            InitializeComponent();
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
            if (_initialized) return;
            _initialized = true;

            HostBridge.HostMessage += OnHostMessage;
            HostBridge.ConnectionChanged += OnConnectionChanged;
            if (_widget != null)
            {
                _widget.VisibleChanged += OnWidgetVisibleChanged;
            }
            UpdateBanner(HostBridge.IsConnected);

            // 小组件获得焦点时 HaloDeck.exe 不会推手柄导航（它只服务自己的 QAM/主控台窗口），由小组件自己把手柄转成导航动作
            _gamepad = new GamepadNavigator(Window.Current.CoreWindow, _widget);
            _gamepad.NavigationAction += OnGamepadNavigation;
            _gamepad.Attach();

            // 先在后台拉起 / 通知 HaloDeck，WebView2 初始化和后台启动并行进行
            HostBridge.EnsureConnectedInBackground("widget opened");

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
                WidgetLog.Write("web folder: " + _webFolder);
                core.SetVirtualHostNameToFolderMapping(VirtualHost, _webFolder, CoreWebView2HostResourceAccessKind.Allow);
                core.Navigate(StartUrl);
            }
            catch (Exception ex)
            {
                WidgetLog.Write("WebView2 init failed: " + ex);
                StatusText.Text = "WebView2 初始化失败：\n" + ex.Message + "\n\n日志：" + WidgetLog.LogPath;
                StatusPanel.Visibility = Visibility.Visible;
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (_gamepad != null)
            {
                _gamepad.NavigationAction -= OnGamepadNavigation;
                _gamepad.Detach();
                _gamepad = null;
            }
            HostBridge.HostMessage -= OnHostMessage;
            HostBridge.ConnectionChanged -= OnConnectionChanged;
            if (_widget != null)
            {
                _widget.VisibleChanged -= OnWidgetVisibleChanged;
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
                await HostBridge.SendAsync(raw);
            }
            catch (Exception ex)
            {
                string id = TryGetRequestId(raw);
                WidgetLog.Write("forward failed: " + ex.Message);
                if (!string.IsNullOrEmpty(id))
                {
                    PostError(sender, id, ex.Message);
                }
            }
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
                if (Web.CoreWebView2 != null) Web.CoreWebView2.PostWebMessageAsJson(json);
            });
        }

        /// <summary>
        /// 把手柄导航动作按 HaloDeck 推送的同一格式交给页面：
        /// {"type":"event","eventName":"gamepadAction","data":{"action":"DOWN","target":"gamebar"}}。
        /// app.js 在 host=gamebar 时只接受 target 为 "gamebar" 的动作，HaloDeck 发给 QAM 窗口的 "qam" 动作不会在小组件里再走一遍。
        /// </summary>
        private void OnGamepadNavigation(string action)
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
            catch (Exception ex) { WidgetLog.Write("gamepad post failed: " + ex.Message); }
        }

        private void OnConnectionChanged(object sender, bool connected)
        {
            RunOnUi(() => UpdateBanner(connected));
            if (connected && _widget != null)
            {
                SendVisibility(_widget.Visible);
            }
        }

        private void OnWidgetVisibleChanged(XboxGameBarWidget sender, object args)
        {
            bool visible = sender.Visible;
            WidgetLog.Write("widget visible=" + visible);
            SendVisibility(visible);
            if (visible)
            {
                HostBridge.EnsureConnectedInBackground("widget visible");
            }
        }

        private static void SendVisibility(bool visible)
        {
            var msg = new JsonObject();
            msg["__allydeck"] = JsonValue.CreateStringValue("widgetVisibility");
            msg["visible"] = JsonValue.CreateBooleanValue(visible);
            HostBridge.SendControlIfConnected(msg.Stringify());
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
                WidgetLog.Write("ui dispatch failed: " + ex.Message);
            }
        }
    }
}
