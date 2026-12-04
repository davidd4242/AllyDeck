using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Nodes;
using Windows.ApplicationModel;
using Windows.ApplicationModel.AppService;
using Windows.Foundation.Collections;

namespace AllyDeck.Spike.Host;

/// <summary>
/// 全信任后台进程。作为 AppService 客户端连接同包 UWP 小组件承载的 com.allydeck.spike.bridge，
/// 处理小组件转发过来的 {id, method, payload} 请求，回复 {type:"response", id, ok, result|error}。
/// 连接断开就退出，下次小组件需要时再用 FullTrustProcessLauncher 拉起。
/// </summary>
internal static class Program
{
    private const string ServiceName = "com.allydeck.spike.bridge";
    private const string JsonKey = "json";
    private static readonly DateTimeOffset StartedAt = DateTimeOffset.Now;
    private static readonly TaskCompletionSource<string> Closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static async Task<int> Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("unhandled: " + e.ExceptionObject);
        Log.Write($"host starting pid={Environment.ProcessId} args=[{string.Join(' ', args)}] path={Environment.ProcessPath}");

        string familyName;
        try
        {
            familyName = Package.Current.Id.FamilyName;
        }
        catch (Exception ex)
        {
            Log.Write("not running with package identity, exiting: " + ex.Message);
            return 2;
        }

        using var connection = new AppServiceConnection
        {
            AppServiceName = ServiceName,
            PackageFamilyName = familyName,
        };
        connection.RequestReceived += OnRequestReceived;
        connection.ServiceClosed += (_, e) => Closed.TrySetResult("service closed: " + e.Status);

        AppServiceConnectionStatus status = await connection.OpenAsync();
        Log.Write($"AppService open ({familyName}): {status}");
        if (status != AppServiceConnectionStatus.Success)
        {
            return 3;
        }

        // 验证反向推送：Host 主动发一条事件给小组件。
        try
        {
            string hello = JsonSerializer.Serialize(new
            {
                type = "event",
                eventName = "hostReady",
                data = new { pid = Environment.ProcessId, startedAt = StartedAt.ToString("o") },
            }, JsonOptions);
            AppServiceResponse pushResponse = await connection.SendMessageAsync(new ValueSet { { JsonKey, hello } });
            Log.Write("hostReady push: " + pushResponse.Status);
        }
        catch (Exception ex)
        {
            Log.Write("hostReady push failed: " + ex.Message);
        }

        string reason = await Closed.Task;
        Log.Write("host exiting: " + reason);
        return 0;
    }

    private static async void OnRequestReceived(AppServiceConnection sender, AppServiceRequestReceivedEventArgs args)
    {
        AppServiceDeferral deferral = args.GetDeferral();
        try
        {
            string? raw = args.Request.Message.TryGetValue(JsonKey, out object? value) ? value as string : null;
            string reply = Dispatch(raw);
            AppServiceResponseStatus status = await args.Request.SendResponseAsync(new ValueSet { { JsonKey, reply } });
            if (status != AppServiceResponseStatus.Success)
            {
                Log.Write("SendResponseAsync: " + status);
            }
        }
        catch (Exception ex)
        {
            Log.Write("request handling failed: " + ex);
        }
        finally
        {
            deferral.Complete();
        }
    }

    private static string Dispatch(string? raw)
    {
        string id = string.Empty;
        string method = string.Empty;
        try
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new InvalidOperationException("empty request");
            }

            JsonNode? request = JsonNode.Parse(raw);
            id = request?["id"]?.GetValue<string>() ?? string.Empty;
            method = request?["method"]?.GetValue<string>() ?? string.Empty;
            Log.Write($"request id={id} method={method}");

            object result = method switch
            {
                "ping" => Diagnostics.Ping(StartedAt),
                _ => throw new NotSupportedException("unknown method: " + method),
            };
            return JsonSerializer.Serialize(new { type = "response", id, ok = true, result }, JsonOptions);
        }
        catch (Exception ex)
        {
            Log.Write($"request id={id} method={method} failed: {ex.Message}");
            return JsonSerializer.Serialize(new { type = "response", id, ok = false, error = ex.GetType().Name + ": " + ex.Message }, JsonOptions);
        }
    }
}

internal static class Diagnostics
{
    // 以后 FSE 检测的样本：这些进程在两种模式下是否存在。只读，不做判断。
    private static readonly string[] ShellHintProcesses =
    {
        "explorer", "XboxPcApp", "XboxPcAppFT", "GameBar", "GameBarFTServer", "XboxGameBarWidgets", "gamingservices",
    };

    public static object Ping(DateTimeOffset startedAt)
    {
        int sessionId = Process.GetCurrentProcess().SessionId;
        var monitors = NativeMethods.GetMonitors();

        var explorer = Process.GetProcessesByName("explorer");
        int explorerInSession = explorer.Count(p => SafeSession(p) == sessionId);
        foreach (var p in explorer) p.Dispose();

        var shellHints = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in ShellHintProcesses)
        {
            var procs = Process.GetProcessesByName(name);
            shellHints[name] = procs.Count(p => SafeSession(p) == sessionId);
            foreach (var p in procs) p.Dispose();
        }

        string packageVersion;
        try
        {
            PackageVersion v = Package.Current.Id.Version;
            packageVersion = $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
        }
        catch
        {
            packageVersion = "n/a";
        }

        return new
        {
            pid = Environment.ProcessId,
            elevated = IsElevated(),
            now = DateTimeOffset.Now.ToString("o"),
            hostStartedAt = startedAt.ToString("o"),
            hostVersion = typeof(Diagnostics).Assembly.GetName().Version?.ToString(),
            packageVersion,
            runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            os = Environment.OSVersion.VersionString,
            sessionId,
            monitorCount = monitors.Count,
            monitors,
            explorer = new { running = explorerInSession > 0, processesInSession = explorerInSession },
            shellHints,
            logPath = Log.LogPath,
        };
    }

    private static int SafeSession(Process p)
    {
        try { return p.SessionId; } catch { return -1; }
    }

    private static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}

internal static class Log
{
    private static readonly object Gate = new();

    public static string LogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AllyDeck", "spike.log");

    public static void Write(string message)
    {
        string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [host {Environment.ProcessId}] {message}";
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                File.AppendAllText(LogPath, line + Environment.NewLine);
            }
        }
        catch
        {
            // 写日志失败不影响主流程
        }
    }
}
