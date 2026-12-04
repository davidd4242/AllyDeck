using System.Diagnostics;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using HaloDeck.Core.MultiScreen;

namespace HaloDeck.App.Native;

internal static class LosslessProbe
{
    private const string IssueBaseUrl = "https://github.com/davidd4242/AllyDeck/issues/new";
    internal static string IssueUrl { get; } = IssueBaseUrl
        + "?title=" + Uri.EscapeDataString("Lossless Scaling integration report")
        + "&body=" + Uri.EscapeDataString("Describe the issue and attach the local diagnostic report if needed.");

    public static string Collect(LosslessScalingService service)
    {
        string? exe = service.ResolveExePath();
        Version? version = null;
        if (exe is not null)
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(exe);
                version = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
            }
            catch { }
        }

        bool? running = null;
        bool? elevated = null;
        try
        {
            var state = LosslessScalingService.InspectProcesses(exe);
            running = state.Running ? true : state.Unknown ? null : false;
            if (state.ProcessId is uint pid) elevated = Win32Interop.QueryProcessElevation(pid);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        string? xml = null;
        try
        {
            using var stream = new FileStream(LosslessScalingService.SettingsPath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            xml = reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        return FormatReport(version, exe is not null, running, elevated, xml);
    }

    internal static string FormatReport(Version? version, bool installed, bool? running, bool? elevated, string? xml)
    {
        var text = new StringBuilder();
        text.AppendLine("AllyDeck · Lossless Scaling");
        text.AppendLine($"版本：{version?.ToString() ?? "未知"}");
        text.AppendLine($"已安装：{(installed ? "是" : "否")}");
        text.AppendLine($"正在运行：{(running is null ? "未知" : running.Value ? "是" : "否")}");
        text.AppendLine($"已提权：{(elevated is null ? "未知" : elevated.Value ? "是" : "否")}");
        XElement? root = null;
        if (!string.IsNullOrWhiteSpace(xml))
        {
            try
            {
                using var content = new StringReader(xml);
                using var reader = XmlReader.Create(content, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
                root = XDocument.Load(reader).Root;
            }
            catch (XmlException) { }
        }

        text.AppendLine($"快捷键：{(root is null ? null : LosslessConfigParser.ReadHotkey(root)?.DisplayText) ?? "未知"}");
        text.AppendLine("Settings.xml 结构键名：");
        if (root is not null)
        {
            foreach (var element in root.DescendantsAndSelf())
            {
                text.Append("  ").AppendLine(element.Name.LocalName);
                foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration))
                    text.Append("    @").AppendLine(attribute.Name.LocalName);
            }
        }
        return text.ToString();
    }

    public static string Save(string report)
    {
        string folder = Path.Combine(HaloDeck.Core.Config.HaloDeckPaths.ResolveAppDataRoot(), "reports");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, $"lossless-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, report, Encoding.UTF8);
        return path;
    }
}
