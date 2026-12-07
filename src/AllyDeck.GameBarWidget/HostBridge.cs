using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.ApplicationModel.AppService;
using Windows.ApplicationModel.Background;
using Windows.Foundation.Collections;

namespace AllyDeck.GameBarWidget
{
    /// <summary>
    /// 小组件（UWP）这一侧的 AppService 桥。
    ///
    /// 承载方式：AppService 由小组件以“进程内”方式承载（manifest 里 windows.appService 不写 EntryPoint，
    /// 连接到来时走 App.OnBackgroundActivated）；全信任的 HaloDeck.exe 作为客户端用同包的 PackageFamilyName 连进来。
    ///
    /// 消息：ValueSet { "json": 原始 JSON 字符串 }，双向都是“单向投递 + ack”：
    /// - 小组件 → HaloDeck：前端的 RPC 请求原样发送，HaloDeck 立即回 ack；
    /// - HaloDeck → 小组件：RPC 回复和推送事件，小组件转给 WebView2 后回 ack。
    ///
    /// 启动 / 通知：没连上时调用 FullTrustProcessLauncher（参数组 GameBar → HaloDeck.exe --gamebar）。
    /// HaloDeck 没在运行就冷启动；已经在运行（包括提权运行）时，新实例通过命名事件通知旧实例来连接，然后自己退出。
    /// </summary>
    internal static class HostBridge
    {
        public const string ServiceName = "com.allydeck.bridge";
        private const string FullTrustParameterGroup = "GameBar";
        private const string JsonKey = "json";

        // 冷启动 HaloDeck（扫描游戏库、初始化硬件）以及可能出现的 UAC 提权确认都算在内
        private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(60);
        // 同一次等待里，过了这么久还没连上就再拉一次（例如第一次拉起的进程因为单实例竞争退出了）
        private static readonly TimeSpan RelaunchInterval = TimeSpan.FromSeconds(20);

        private static readonly object Gate = new object();
        private static readonly SemaphoreSlim LaunchLock = new SemaphoreSlim(1, 1);
        private static AppServiceConnection _connection;
        private static BackgroundTaskDeferral _deferral;
        private static TaskCompletionSource<AppServiceConnection> _connected = NewTcs();

        /// <summary>HaloDeck 主动推送的消息（原始 JSON），可能在后台线程触发。</summary>
        public static event EventHandler<string> HostMessage;

        /// <summary>连接状态变化：true = 已连接，false = 已断开 / 正在启动。可能在后台线程触发。</summary>
        public static event EventHandler<bool> ConnectionChanged;

        public static bool IsConnected => CurrentConnection != null;

        public static AppServiceConnection CurrentConnection
        {
            get { lock (Gate) { return _connection; } }
        }

        private static TaskCompletionSource<AppServiceConnection> NewTcs()
        {
            return new TaskCompletionSource<AppServiceConnection>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public static void OnBackgroundActivated(IBackgroundTaskInstance taskInstance)
        {
            var details = taskInstance.TriggerDetails as AppServiceTriggerDetails;
            if (details == null || !string.Equals(details.Name, ServiceName, StringComparison.Ordinal))
            {
                return;
            }

            string ownFamily = Package.Current.Id.FamilyName;
            if (!string.Equals(details.CallerPackageFamilyName, ownFamily, StringComparison.OrdinalIgnoreCase))
            {
                // 只接受同包的全信任进程；别的包连进来直接不拿 deferral，连接随即关闭。
                WidgetLog.Write("rejected AppService caller: " + details.CallerPackageFamilyName);
                return;
            }

            var connection = details.AppServiceConnection;
            var deferral = taskInstance.GetDeferral();
            taskInstance.Canceled += (sender, reason) => Disconnect(connection, "task canceled: " + reason);
            connection.ServiceClosed += (sender, e) => Disconnect(connection, "service closed: " + e.Status);
            connection.RequestReceived += (_, args) => OnRequestReceived(connection, args);

            TaskCompletionSource<AppServiceConnection> tcs;
            BackgroundTaskDeferral oldDeferral;
            AppServiceConnection oldConnection;
            lock (Gate)
            {
                oldDeferral = _deferral;
                oldConnection = _connection;
                _connection = connection;
                _deferral = deferral;
                tcs = _connected;
            }
            if (oldConnection != null && !ReferenceEquals(oldConnection, connection))
            {
                try { oldConnection.Dispose(); } catch { }
            }
            if (oldDeferral != null)
            {
                oldDeferral.Complete();
            }

            WidgetLog.Write("host connected");
            tcs.TrySetResult(connection);
            RaiseConnectionChanged(true);
        }

        private static void Disconnect(AppServiceConnection connection, string reason)
        {
            BackgroundTaskDeferral deferral;
            lock (Gate)
            {
                if (!ReferenceEquals(_connection, connection))
                {
                    return;
                }
                _connection = null;
                deferral = _deferral;
                _deferral = null;
                _connected = NewTcs();
            }
            WidgetLog.Write("host disconnected: " + reason);
            if (deferral != null)
            {
                deferral.Complete();
            }
            RaiseConnectionChanged(false);
        }

        private static async void OnRequestReceived(AppServiceConnection sender, AppServiceRequestReceivedEventArgs args)
        {
            // HaloDeck → 小组件：RPC 回复或推送事件，交给页面后回 ack。
            var deferral = args.GetDeferral();
            try
            {
                object value;
                string json = args.Request.Message.TryGetValue(JsonKey, out value) ? value as string : null;
                if (!string.IsNullOrEmpty(json))
                {
                    var handler = HostMessage;
                    if (handler != null) handler(sender, json);
                }
                await args.Request.SendResponseAsync(new ValueSet { { JsonKey, "{\"ok\":true}" } });
            }
            catch (Exception ex)
            {
                WidgetLog.Write("push handling failed: " + ex.Message);
            }
            finally
            {
                deferral.Complete();
            }
        }

        /// <summary>把页面发来的原始 JSON 请求发给 HaloDeck。必要时拉起 HaloDeck。失败抛异常。</summary>
        public static async Task SendAsync(string json)
        {
            for (int attempt = 1; ; attempt++)
            {
                AppServiceConnection connection = await EnsureConnectedAsync().ConfigureAwait(false);
                AppServiceResponse response = await connection.SendMessageAsync(new ValueSet { { JsonKey, json } });
                if (response.Status == AppServiceResponseStatus.Success)
                {
                    return;
                }

                WidgetLog.Write("SendMessageAsync failed: " + response.Status + " (attempt " + attempt + ")");
                Disconnect(connection, "send failed: " + response.Status);
                if (attempt >= 2)
                {
                    throw new InvalidOperationException("发送到 AllyDeck 后台失败：" + response.Status);
                }
            }
        }

        /// <summary>发控制消息（例如小组件可见性），未连接时直接忽略，不会拉起 HaloDeck。</summary>
        public static async void SendControlIfConnected(AppServiceConnection connection, string json)
        {
            if (connection == null || !ReferenceEquals(connection, CurrentConnection)) return;
            try
            {
                AppServiceResponse response = await connection.SendMessageAsync(new ValueSet { { JsonKey, json } });
                if (response.Status != AppServiceResponseStatus.Success)
                    WidgetLog.Write("gamepad: control status=" + response.Status);
            }
            catch
            {
                WidgetLog.Write("gamepad: controlFailed=True");
            }
        }

        /// <summary>后台确保连接（小组件打开 / 重新可见 / 恢复时调用），失败只记日志。</summary>
        public static async void EnsureConnectedInBackground(string reason)
        {
            if (IsConnected) return;
            try
            {
                WidgetLog.Write("ensure connected: " + reason);
                await EnsureConnectedAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                WidgetLog.Write("ensure connected (" + reason + ") failed: " + ex.Message);
            }
        }

        private static async Task<AppServiceConnection> EnsureConnectedAsync()
        {
            lock (Gate)
            {
                if (_connection != null) return _connection;
            }

            await LaunchLock.WaitAsync().ConfigureAwait(false);
            try
            {
                Task<AppServiceConnection> waitTask;
                lock (Gate)
                {
                    if (_connection != null) return _connection;
                    waitTask = _connected.Task;
                }

                RaiseConnectionChanged(false);
                DateTime deadline = DateTime.UtcNow + ConnectTimeout;
                while (true)
                {
                    WidgetLog.Write("host not connected, launching full trust process (--gamebar)");
                    await FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync(FullTrustParameterGroup);

                    TimeSpan remaining = deadline - DateTime.UtcNow;
                    if (remaining <= TimeSpan.Zero) break;
                    TimeSpan wait = remaining < RelaunchInterval ? remaining : RelaunchInterval;
                    Task finished = await Task.WhenAny(waitTask, Task.Delay(wait)).ConfigureAwait(false);
                    if (finished == waitTask)
                    {
                        return await waitTask.ConfigureAwait(false);
                    }
                    if (DateTime.UtcNow >= deadline) break;
                }

                throw new TimeoutException("AllyDeck 后台在 " + ConnectTimeout.TotalSeconds + " 秒内没有连上小组件");
            }
            finally
            {
                LaunchLock.Release();
            }
        }

        private static void RaiseConnectionChanged(bool connected)
        {
            var handler = ConnectionChanged;
            if (handler != null)
            {
                try { handler(null, connected); } catch (Exception ex) { WidgetLog.Write("status handler failed: " + ex.Message); }
            }
        }
    }
}
