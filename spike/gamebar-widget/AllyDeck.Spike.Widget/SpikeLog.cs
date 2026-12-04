using System;
using System.IO;
using Windows.Storage;

namespace AllyDeck.Spike.Widget
{
    /// <summary>
    /// 小组件在沙箱里，写不到 %LOCALAPPDATA%\AllyDeck，日志放在包自己的 LocalState\widget.log。
    /// </summary>
    internal static class SpikeLog
    {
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
