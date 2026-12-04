using System;
using System.IO;
using Windows.Storage;

namespace AllyDeck.GameBarWidget
{
    /// <summary>
    /// 小组件在 AppContainer 沙箱里，写不到 %LOCALAPPDATA%\AllyDeck，日志放在包自己的 LocalState\widget.log。
    /// 只记录连接状态和错误，不记录消息内容。
    /// </summary>
    internal static class WidgetLog
    {
        private const long MaxBytes = 512 * 1024;
        private static readonly object Gate = new object();

        public static string LogPath
        {
            get
            {
                try { return Path.Combine(ApplicationData.Current.LocalFolder.Path, "widget.log"); }
                catch { return null; }
            }
        }

        public static void Write(string message)
        {
            string line = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz") + " [widget] " + message;
            System.Diagnostics.Debug.WriteLine(line);
            try
            {
                string path = LogPath;
                if (path == null) return;
                lock (Gate)
                {
                    var info = new FileInfo(path);
                    if (info.Exists && info.Length > MaxBytes)
                    {
                        File.Copy(path, path + ".1", true);
                        File.Delete(path);
                    }
                    File.AppendAllText(path, line + Environment.NewLine);
                }
            }
            catch
            {
                // 日志失败不影响主流程
            }
        }
    }
}
