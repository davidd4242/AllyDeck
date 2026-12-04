using System;
using System.IO;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel;
using Windows.Data.Json;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace AllyDeck.Spike.Widget
{
    public sealed partial class WidgetPage : Page
    {
        private const string VirtualHost = "spike.allydeck.local";
        private string _mode = "unknown";
        private string _loadMode = "not loaded";
        private string _webFolder;
        private bool _initialized;

        public WidgetPage()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _mode = e.Parameter as string ?? "unknown";
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_initialized) return;
            _initialized = true;

            HostBridge.HostMessage += OnHostMessage;
            HostBridge.StatusChanged += OnBridgeStatusChanged;

            try
            {
                StatusText.Text = "正在初始化 WebView2…";
                await Web.EnsureCoreWebView2Async();
                CoreWebView2 core = Web.CoreWebView2;
                core.WebMessageReceived += OnWebMessageReceived;
                core.NavigationCompleted += OnNavigationCompleted;

                _webFolder = ResolveWebFolder();
                SpikeLog.Write("web folder: " + _webFolder);
                try
                {
                    core.SetVirtualHostNameToFolderMapping(VirtualHost, _webFolder, CoreWebView2HostResourceAccessKind.Allow);
                    _loadMode = "virtualHost";
                    core.Navigate("https://" + VirtualHost + "/index.html");
                }
                catch (Exception mapEx)
                {
                    // 退路：直接把 HTML 字符串塞进去（不能引用相对路径资源，但 spike 页面是单文件）。
                    SpikeLog.Write("virtual host mapping failed, fallback NavigateToString: " + mapEx);
                    _loadMode = "navigateToString (" + mapEx.Message + ")";
                    string html = File.ReadAllText(Path.Combine(_webFolder, "index.html"));
                    core.NavigateToString(html);
                }
            }
            catch (Exception ex)
            {
                SpikeLog.Write("WebView2 init failed: " + ex);
                StatusText.Text = "WebView2 初始化失败：\n" + ex + "\n\n日志：" + SpikeLog.LogPath;
                StatusPanel.Visibility = Visibility.Visible;
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            HostBridge.HostMessage -= OnHostMessage;
            HostBridge.StatusChanged -= OnBridgeStatusChanged;
        }

        private static string ResolveWebFolder()
        {
            // 打进 wapproj 后，UWP 项目的文件可能在包根目录，也可能在以项目名命名的子目录，两处都试。
            string root = Package.Current.InstalledLocation.Path;
            string[] candidates =
            {
                Path.Combine(root, "web"),
                Path.Combine(root, "AllyDeck.Spike.Widget", "web"),
                Path.Combine(AppContext.BaseDirectory ?? root, "web"),
            };
            foreach (string candidate in candidates)
            {
                if (File.Exists(Path.Combine(candidate, "index.html"))) return candidate;
            }
            throw new FileNotFoundException("包内找不到 web/index.html，已尝试：" + string.Join(" ; ", candidates));
        }

        private void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            SpikeLog.Write("navigation completed: success=" + args.IsSuccess + " status=" + args.WebErrorStatus);
            if (args.IsSuccess)
            {
                StatusPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                StatusText.Text = "页面加载失败：" + args.WebErrorStatus + "\n加载方式：" + _loadMode + "\n目录：" + _webFolder;
                StatusPanel.Visibility = Visibility.Visible;
            }
        }

        private async void OnWebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            string raw = args.WebMessageAsJson;
            string id = string.Empty;
            string method = string.Empty;
            try
            {
                JsonObject request = JsonObject.Parse(raw);
                id = request.GetNamedString("id", string.Empty);
                method = request.GetNamedString("method", string.Empty);

                if (method == "widgetInfo")
                {
                    PostResponse(sender, id, true, BuildWidgetInfo(), null);
                    return;
                }

                // 其余方法原样转发给全信任 Host，回复原样交回页面。
                string reply = await HostBridge.SendAsync(raw);
                sender.PostWebMessageAsJson(reply);
            }
            catch (Exception ex)
            {
                SpikeLog.Write("request " + method + " failed: " + ex);
                PostResponse(sender, id, false, null, ex.GetType().Name + ": " + ex.Message);
            }
        }

        private JsonObject BuildWidgetInfo()
        {
            PackageVersion v = Package.Current.Id.Version;
            var info = new JsonObject();
            info["packageFamilyName"] = JsonValue.CreateStringValue(Package.Current.Id.FamilyName);
            info["packageVersion"] = JsonValue.CreateStringValue(v.Major + "." + v.Minor + "." + v.Build + "." + v.Revision);
            info["activation"] = JsonValue.CreateStringValue(_mode);
            info["loadMode"] = JsonValue.CreateStringValue(_loadMode);
            info["webFolder"] = JsonValue.CreateStringValue(_webFolder ?? string.Empty);
            info["hostConnected"] = JsonValue.CreateBooleanValue(HostBridge.IsConnected);
            info["hostLaunchCount"] = JsonValue.CreateNumberValue(HostBridge.LaunchCount);
            info["widgetLog"] = JsonValue.CreateStringValue(SpikeLog.LogPath ?? string.Empty);
            return info;
        }

        private static void PostResponse(CoreWebView2 target, string id, bool ok, IJsonValue result, string error)
        {
            var msg = new JsonObject();
            msg["type"] = JsonValue.CreateStringValue("response");
            msg["id"] = JsonValue.CreateStringValue(id ?? string.Empty);
            msg["ok"] = JsonValue.CreateBooleanValue(ok);
            if (result != null) msg["result"] = result;
            if (error != null) msg["error"] = JsonValue.CreateStringValue(error);
            target.PostWebMessageAsJson(msg.Stringify());
        }

        private void OnHostMessage(object sender, string json)
        {
            RunOnUi(() =>
            {
                if (Web.CoreWebView2 != null) Web.CoreWebView2.PostWebMessageAsJson(json);
            });
        }

        private void OnBridgeStatusChanged(object sender, string status)
        {
            var evt = new JsonObject();
            evt["type"] = JsonValue.CreateStringValue("event");
            evt["eventName"] = JsonValue.CreateStringValue("bridgeStatus");
            var data = new JsonObject();
            data["status"] = JsonValue.CreateStringValue(status);
            data["at"] = JsonValue.CreateStringValue(DateTimeOffset.Now.ToString("o"));
            evt["data"] = data;
            string json = evt.Stringify();
            RunOnUi(() =>
            {
                if (Web.CoreWebView2 != null) Web.CoreWebView2.PostWebMessageAsJson(json);
            });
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
                SpikeLog.Write("ui dispatch failed: " + ex);
            }
        }
    }
}
