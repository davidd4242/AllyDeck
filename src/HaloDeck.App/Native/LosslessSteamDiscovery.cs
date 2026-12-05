using System.IO;
using HaloDeck.Core.Discovery;
using Microsoft.Win32;

namespace HaloDeck.App.Native;

internal static class LosslessSteamDiscovery
{
    private const string AppId = "993090";
    private const string ExeName = "LosslessScaling.exe";
    private const string DefaultInstallDir = "Lossless Scaling";
    private const string SteamKey = @"Software\Valve\Steam";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Steam App " + AppId;

    internal sealed record Result(string? ExePath, string? ErrorCode);

    public static Result FindViaSteam(Action<string> log)
    {
        var roots = new List<string?>();
        var locations = new List<string?>();
        bool hasUninstallEntry = false;

        void Read(RegistryHive hive, RegistryView view, string steamValue)
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var steam = root.OpenSubKey(SteamKey, writable: false);
                roots.Add(steam?.GetValue(steamValue) as string);
                using var uninstall = root.OpenSubKey(UninstallKey, writable: false);
                hasUninstallEntry |= uninstall is not null;
                locations.Add(uninstall?.GetValue("InstallLocation") as string);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                log("lossless detection: registryReadFailed=true");
            }
        }

        Read(RegistryHive.CurrentUser, RegistryView.Default, "SteamPath");
        // Registry32 的 Software\Valve 对应 64 位系统的 SOFTWARE\WOW6432Node\Valve。
        Read(RegistryHive.LocalMachine, RegistryView.Registry32, "InstallPath");
        Read(RegistryHive.LocalMachine, RegistryView.Registry64, "InstallPath");
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (programFiles.Length > 0) roots.Add(Path.Combine(programFiles, "Steam"));
        return Find(roots, locations, hasUninstallEntry, log);
    }

    internal static Result Find(IEnumerable<string?> roots, IEnumerable<string?> uninstallLocations,
        bool hasUninstallEntry, Action<string>? log = null)
    {
        var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in roots)
        {
            string? root = NormalizeDirectory(path);
            if (root is null || !Directory.Exists(Path.Combine(root, "steamapps")) || !steamRoots.Add(root))
                continue;
            libraries.Add(root);
            try
            {
                var vdf = VdfParser.Parse(File.ReadAllText(Path.Combine(root, "steamapps", "libraryfolders.vdf")));
                foreach (var (key, node) in (vdf.Get("libraryfolders") ?? vdf).Children)
                {
                    if (!uint.TryParse(key, out _)) continue;
                    string? library = NormalizeDirectory(node.GetString("path") ?? node.Value);
                    if (library is not null && Directory.Exists(Path.Combine(library, "steamapps")))
                        libraries.Add(library);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 默认库仍可扫描。
            }
        }

        int manifests = 0;
        bool manifestInvalid = false, manifestUnreadable = false, missingExe = false, installDirFound = false;
        Result Finish(string? exe, string? code)
        {
            log?.Invoke($"lossless detection: steamRoots={steamRoots.Count} libraries={libraries.Count} manifests={manifests} " +
                $"uninstallEntry={hasUninstallEntry} manifestInvalid={manifestInvalid} manifestUnreadable={manifestUnreadable} " +
                $"installDirFound={installDirFound} missingExe={missingExe} installed={exe is not null}");
            return new(exe, code);
        }

        foreach (string library in libraries)
        {
            string steamApps = Path.Combine(library, "steamapps");
            string common = Path.Combine(steamApps, "common");
            string defaultDir = Path.Combine(common, DefaultInstallDir);
            installDirFound |= Directory.Exists(defaultDir);
            try
            {
                var vdf = VdfParser.Parse(File.ReadAllText(Path.Combine(steamApps, $"appmanifest_{AppId}.acf")));
                manifests++;
                var app = vdf.Get("AppState") ?? vdf;
                string? appId = app.GetString("appid");
                string? installDir = app.GetString("installdir");
                if ((appId is not null && appId != AppId) || !IsValidInstallDir(installDir))
                {
                    manifestInvalid = true;
                    continue;
                }

                string exe = Path.Combine(common, installDir!, ExeName);
                if (File.Exists(exe)) return Finish(exe, null);
                missingExe = true;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                // Steam 可以安装在其他库。
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                manifestUnreadable = true;
            }
        }

        foreach (var path in uninstallLocations)
        {
            string? directory = NormalizeDirectory(path);
            if (directory is null) continue;
            string exe = Path.Combine(directory, ExeName);
            if (File.Exists(exe)) return Finish(exe, null);
        }

        if (hasUninstallEntry)
        {
            foreach (string library in libraries)
            {
                string exe = Path.Combine(library, "steamapps", "common", DefaultInstallDir, ExeName);
                if (File.Exists(exe)) return Finish(exe, null);
            }
        }

        if (missingExe) return Finish(null, "ExecutableMissing");
        if (manifestInvalid) return Finish(null, "ManifestInvalid");
        if (manifestUnreadable) return Finish(null, "ManifestUnreadable");
        if (steamRoots.Count == 0) return Finish(null, "SteamPathNotFound");
        return Finish(null, installDirFound || hasUninstallEntry ? "ManifestMissing" : "NotInstalled");
    }

    private static bool IsValidInstallDir(string? name)
        => !string.IsNullOrWhiteSpace(name) && !name.EndsWith('.') && !name.EndsWith(' ')
           && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private static string? NormalizeDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        path = path.Trim().Trim('"').Replace('/', Path.DirectorySeparatorChar);
        if (!Path.IsPathFullyQualified(path)) return null;
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }
}
