using System.IO;
using HaloDeck.Core.Config;

namespace HaloDeck.App.Native.MultiScreen;

/// <summary>多屏诊断日志：%LOCALAPPDATA%\AllyDeck\logs\multiscreen.log（超过 1MB 轮换一次）。</summary>
internal static class MultiScreenLog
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
            // 日志失败不能影响功能
        }
    }

    private static string ResolvePath()
    {
        try
        {
            return Path.Combine(HaloDeckPaths.ResolveLogsDirectory(), "multiscreen.log");
        }
        catch
        {
            return Path.Combine(Path.GetTempPath(), "AllyDeck-multiscreen.log");
        }
    }
}
