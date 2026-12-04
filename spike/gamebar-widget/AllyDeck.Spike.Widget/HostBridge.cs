using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.ApplicationModel.AppService;
using Windows.ApplicationModel.Background;
using Windows.Foundation.Collections;

namespace AllyDeck.Spike.Widget
{
    /// <summary>
    /// 小组件（UWP）这一侧的 AppService 桥。
    ///
    /// 承载方式：AppService 由 UWP 应用以“进程内”方式承载（manifest 里 windows.appService 不写 EntryPoint，
    /// 连接到来时走 App.OnBackgroundActivated）；全信任 Host 作为客户端用同包的 PackageFamilyName 连进来。
    /// Win32 进程本身不能声明 AppService，这是微软 “UWP + Desktop Extension” 的标准做法。
    ///
    /// 消息格式：ValueSet { "json": 原始 JSON 字符串 }，请求和回复都一样，桥只做透传。
    /// </summary>
    internal static class HostBridge
    {
        public const string ServiceName = "com.allydeck.spike.bridge";
        private const string JsonKey = "json";
        private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

        private static readonly object Gate = new object();
        private static readonly SemaphoreSlim LaunchLock = new SemaphoreSlim(1, 1);
        private static AppServiceConnection _connection;
        private static BackgroundTaskDeferral _deferral;
        private static TaskCompletionSource<AppServiceConnection> _connected = NewTcs();

        /// <summary>Host 主动推送的消息（原始 JSON），可能在后台线程触发。</summary>
        public static event EventHandler<string> HostMessage;

        /// <summary>连接状态变化（描述字符串），可能在后台线程触发。</summary>
        public static event EventHandler<string> StatusChanged;

        public static bool IsConnected
        {
            get { lock (Gate) { return _connection != null; } }
        }

        public static int LaunchCount { get; private set; }

        public static DateTimeOffset? LastConnectedAt { get; private set; }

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
                SpikeLog.Write("rejected AppService caller: " + details.CallerPackageFamilyName);
                return;
            }

            var connection = details.AppServiceConnection;
            var deferral = taskInstance.GetDeferral();
            taskInstance.Canceled += (sender, reason) => Disconnect(connection, "task canceled: " + reason);
            connection.ServiceClosed += (sender, e) => Disconnect(connection, "service closed: " + e.Status);
            connection.RequestReceived += OnRequestReceived;

            TaskCompletionSource<AppServiceConnection> tcs;
            BackgroundTaskDeferral oldDeferral;
            lock (Gate)
            {
                oldDeferral = _deferral;
                _connection = connection;
                _deferral = deferral;
                tcs = _connected;
                LastConnectedAt = DateTimeOffset.Now;
            }
            if (oldDeferral != null)
            {
                oldDeferral.Complete();
            }

            SpikeLog.Write("host connected");
            tcs.TrySetResult(connection);
            RaiseStatus("connected");
        }

        private static void Disconnect(AppServiceConnection connection, string reason)
        {
            BackgroundTaskDeferral deferral = null;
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
            SpikeLog.Write("host disconnected: " + reason);
            if (deferral != null)
            {
                deferral.Complete();
            }
            RaiseStatus("disconnected: " + reason);
        }

        private static async void OnRequestReceived(AppServiceConnection sender, AppServiceRequestReceivedEventArgs args)
        {
            // Host → 小组件 的推送（事件）。回一个简单确认。
            var deferral = args.GetDeferral();
            try
            {
                object value;
                string json = args.Request.Message.TryGetValue(JsonKey, out value) ? value as string : null;
                if (!string.IsNullOrEmpty(json))
                {
                    var handler = HostMessage;
                    if (handler != null) handler(null, json);
                }
                await args.Request.SendResponseAsync(new ValueSet { { JsonKey, "{\"ok\":true}" } });
            }
            catch (Exception ex)
            {
                SpikeLog.Write("push handling failed: " + ex);
            }
            finally
            {
                deferral.Complete();
            }
        }

        /// <summary>把原始 JSON 请求发给 Host，返回 Host 的原始 JSON 回复。必要时拉起 Host。</summary>
        public static async Task<string> SendAsync(string json)
        {
            for (int attempt = 1; ; attempt++)
            {
                AppServiceConnection connection = await EnsureConnectedAsync().ConfigureAwait(false);
                AppServiceResponse response = await connection.SendMessageAsync(new ValueSet { { JsonKey, json } });
                if (response.Status == AppServiceResponseStatus.Success)
                {
                    object value;
                    if (response.Message != null && response.Message.TryGetValue(JsonKey, out value) && value is string)
                    {
                        return (string)value;
                    }
                    throw new InvalidOperationException("Host 回复里没有 json 字段");
                }

                SpikeLog.Write("SendMessageAsync failed: " + response.Status + " (attempt " + attempt + ")");
                Disconnect(connection, "send failed: " + response.Status);
                if (attempt >= 2)
                {
                    throw new InvalidOperationException("发送到后台失败：" + response.Status);
                }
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

                SpikeLog.Write("host not connected, launching full trust process");
                RaiseStatus("launching host");
                LaunchCount++;
                await Windows.ApplicationModel.FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync();

                Task finished = await Task.WhenAny(waitTask, Task.Delay(ConnectTimeout)).ConfigureAwait(false);
                if (finished != waitTask)
                {
                    RaiseStatus("host connect timeout");
                    throw new TimeoutException("全信任进程已启动，但 " + ConnectTimeout.TotalSeconds + " 秒内没有连上 AppService");
                }
                return await waitTask.ConfigureAwait(false);
            }
            finally
            {
                LaunchLock.Release();
            }
        }

        private static void RaiseStatus(string status)
        {
            var handler = StatusChanged;
            if (handler != null)
            {
                try { handler(null, status); } catch (Exception ex) { SpikeLog.Write("status handler failed: " + ex); }
            }
        }
    }
}
