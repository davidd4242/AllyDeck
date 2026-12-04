using System.IO;
using HaloDeck.Core.Config;

namespace HaloDeck.App.Bridge;

/// <summary>
/// UI 通道 / Game Bar 桥接的诊断日志：%LOCALAPPDATA%\AllyDeck\logs\gamebar-bridge.log（超过 1MB 轮换一次）。
/// 只记录连接状态和错误，不记录消息内容。
/// </summary>
internal static class BridgeLog
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly object Gate = new();
    private static string? _path;

    public static string LogPath => _path ??= ResolvePath();

    public static void Write(string message)
    {
        try
        {
            string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [pid {Environment.ProcessId}] {message}{Environment.NewLine}";
            lock (Gate)
            {
                string path = LogPath;
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                {
                    File.Move(path, path + ".1", overwrite: true);
                }
                File.AppendAllText(path, line);
            }
        }
        catch
        {
            // Logging must never break the bridge
        }
    }

    private static string ResolvePath()
    {
        try
        {
            return Path.Combine(HaloDeckPaths.ResolveLogsDirectory(), "gamebar-bridge.log");
        }
        catch
        {
            return Path.Combine(Path.GetTempPath(), "AllyDeck-gamebar-bridge.log");
        }
    }
}
