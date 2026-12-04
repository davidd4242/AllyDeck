using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace HaloDeck.App.Native;

/// <summary>
/// 只读 Lossless Scaling 环境探针：收集 Steam 安装目录、exe 版本、Settings.xml 结构、运行进程与窗口，
/// 脱敏用户名和用户目录后保存至桌面，并生成指向 davidd4242/AllyDeck 的预填 Issue 链接。
/// </summary>
internal static class LosslessProbe
{
    private const string IssueBaseUrl = "https://github.com/davidd4242/AllyDeck/issues/new";

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint hwnd, StringBuilder lpString, int nMaxCount);

    public sealed record ProbeOutput(string Report, string? SavedPath, string IssueUrl);

    public static ProbeOutput Run()
    {
        var sb = new StringBuilder();
        void Line(string s = "") => sb.AppendLine(s);

        Line("== AllyDeck · Lossless Scaling 探针 ==");
        Line($"时间: {DateTime.Now:s}   系统: {Environment.OSVersion.VersionString}");

        // 1. 安装位置
        Line();
        Line("[1] 安装");
        string? steamPath = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            steamPath = key?.GetValue("SteamPath") as string;
        }
        catch { }

        string? lsDir = null;
        if (!string.IsNullOrWhiteSpace(steamPath))
        {
            var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { steamPath.Replace('/', '\\') };
            string vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
            {
                try
                {
                    foreach (string rawLine in File.ReadLines(vdf))
                    {
                        var m = Regex.Match(rawLine, "\"path\"\\s+\"(.+?)\"");
                        if (m.Success) libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                    }
                }
                catch { }
            }

            foreach (string lib in libs)
            {
                string acf = Path.Combine(lib, "steamapps", "appmanifest_993090.acf");
                if (!File.Exists(acf)) continue;
                try
                {
                    string acfText = File.ReadAllText(acf);
                    var mInst = Regex.Match(acfText, "\"installdir\"\\s+\"(.+?)\"");
                    var mBuild = Regex.Match(acfText, "\"buildid\"\\s+\"(\\d+)\"");
                    string inst = mInst.Success ? mInst.Groups[1].Value : "Lossless Scaling";
                    string build = mBuild.Success ? mBuild.Groups[1].Value : "?";
                    lsDir = Path.Combine(lib, "steamapps", "common", inst);
                    Line($"Steam 库: {Redact(lib)}   buildid: {build}");
                }
                catch (Exception ex)
                {
                    Line($"读取 manifest 失败: {ex.Message}");
                }
            }
        }
        else
        {
            Line("未找到 Steam 注册表项");
        }

        if (!string.IsNullOrWhiteSpace(lsDir) && Directory.Exists(lsDir))
        {
            Line($"安装目录: {Redact(lsDir)}");
            try
            {
                foreach (string exe in Directory.EnumerateFiles(lsDir, "*.exe"))
                {
                    string ver = "";
                    try { ver = FileVersionInfo.GetVersionInfo(exe).FileVersion ?? ""; } catch { }
                    Line($"  exe: {Path.GetFileName(exe)}  版本 {ver}");
                }
            }
            catch { }
        }
        else
        {
            Line("没找到 Lossless Scaling 安装 (appid 993090)");
        }

        // 2. Settings.xml 结构
        Line();
        Line("[2] Settings.xml");
        string settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Lossless Scaling",
            "Settings.xml");
        if (File.Exists(settingsPath))
        {
            try
            {
                var fi = new FileInfo(settingsPath);
                Line($"路径: %LOCALAPPDATA%\\Lossless Scaling\\Settings.xml   大小 {fi.Length} 字节   修改 {fi.LastWriteTime:s}");
                var doc = XDocument.Load(settingsPath);
                if (doc.Root is not null)
                {
                    Line($"根元素: <{doc.Root.Name.LocalName}>");
                    WalkXml(doc.Root, 1, Line);
                }
            }
            catch (Exception ex)
            {
                Line($"解析失败: {ex.Message}");
            }
        }
        else
        {
            Line("没有 Settings.xml（还没运行过 Lossless Scaling？）");
        }

        // 3. 运行状态
        Line();
        Line("[3] 进程");
        var procs = Process.GetProcesses()
            .Where(p => p.ProcessName.StartsWith("Lossless", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (procs.Count == 0)
        {
            Line("Lossless Scaling 未运行");
        }
        foreach (var p in procs)
        {
            try
            {
                string elev = "否";
                try
                {
                    if (string.IsNullOrEmpty(p.MainModule?.FileName)) elev = "可能是（读不到路径）";
                }
                catch
                {
                    elev = "可能是（访问被拒绝）";
                }
                Line($"PID {p.Id}  {p.ProcessName}  以管理员运行: {elev}");
                foreach (string w in EnumProcessWindows((uint)p.Id))
                {
                    Line($"  窗口 {w}");
                }
            }
            finally
            {
                p.Dispose();
            }
        }

        string report = sb.ToString().TrimEnd();
        string? savedPath = null;
        try
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrWhiteSpace(desktop) && Directory.Exists(desktop))
            {
                savedPath = Path.Combine(desktop, "AllyDeck-lossless-probe.txt");
                File.WriteAllText(savedPath, report + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            savedPath = null;
        }

        string body = report.Length > 3500 ? report[..3500] + "\n…(已截断，完整内容见桌面 AllyDeck-lossless-probe.txt)" : report;
        string title = Uri.EscapeDataString("Lossless Scaling 探针报告");
        string encodedBody = Uri.EscapeDataString("```text\n" + body + "\n```");
        string issueUrl = $"{IssueBaseUrl}?title={title}&body={encodedBody}";

        return new ProbeOutput(report, savedPath, issueUrl);
    }

    private static void WalkXml(XElement node, int depth, Action<string> line)
    {
        if (depth > 5) return;
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        string pad = new string(' ', depth * 2);
        foreach (var c in node.Elements())
        {
            string name = c.Name.LocalName;
            if (seen.TryGetValue(name, out int count))
            {
                seen[name] = count + 1;
                continue;
            }
            seen[name] = 1;
            if (c.HasElements)
            {
                line($"{pad}<{name}>");
                WalkXml(c, depth + 1, line);
            }
            else
            {
                string val = Redact(c.Value ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (val.Length > 60) val = val[..60] + "…";
                line($"{pad}{name} = {val}");
            }
        }
        foreach (var kv in seen)
        {
            if (kv.Value > 1) line($"{pad}({kv.Key} 共 {kv.Value} 个，只列出第一个)");
        }
    }

    private static List<string> EnumProcessWindows(uint pid)
    {
        var list = new List<string>();
        EnumWindowsProc proc = (hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint wp);
            if (wp == pid)
            {
                var cls = new StringBuilder(256);
                var title = new StringBuilder(256);
                _ = GetClassName(hwnd, cls, cls.Capacity);
                _ = GetWindowText(hwnd, title, title.Capacity);
                list.Add($"{(IsWindowVisible(hwnd) ? "visible " : "hidden  ")}{cls} | {title}");
            }
            return true;
        };
        EnumWindows(proc, 0);
        GC.KeepAlive(proc);
        return list;
    }

    private static string Redact(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
            s = Regex.Replace(s, Regex.Escape(profile), "%USERPROFILE%", RegexOptions.IgnoreCase);
        string user = Environment.UserName;
        if (!string.IsNullOrEmpty(user))
            s = Regex.Replace(s, Regex.Escape(user), "<user>", RegexOptions.IgnoreCase);
        return s;
    }
}
