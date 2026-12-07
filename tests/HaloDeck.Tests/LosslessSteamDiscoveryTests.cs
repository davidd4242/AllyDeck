using System.Text.Json;
using HaloDeck.App.Native;
using Xunit;

namespace HaloDeck.Tests;

public sealed class LosslessSteamDiscoveryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AllyDeck-Lossless-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Detects_default_library_without_libraryfolders_using_normalized_steam_path()
    {
        string root = MakeLibrary("steam");
        string expected = MakeExe(Path.Combine(root, "steamapps", "common", "Lossless Scaling"));
        WriteManifest(root, "Lossless Scaling");

        var result = LosslessSteamDiscovery.Find(new[] { "C:stale", root.ToLowerInvariant().Replace('\\', '/') },
            Array.Empty<string>(), false);
        Assert.Null(result.ErrorCode);
        Assert.True(string.Equals(expected, result.ExePath, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_secondary_steam_library_in_current_and_legacy_vdf_layouts(bool modern)
    {
        string root = MakeLibrary("steam");
        string library = MakeLibrary("Steam Games");
        string vdfPath = library.Replace("\\", "\\\\");
        string value = modern ? $$""" { "Path" "{{vdfPath}}" "apps" { "993090" "1" } } """ : $"\"{vdfPath}\"";
        File.WriteAllText(Path.Combine(root, "steamapps", "libraryfolders.vdf"),
            $$""" "LibraryFolders" { "1" {{value}} } """);
        string expected = MakeExe(Path.Combine(library, "steamapps", "common", "LS"));
        WriteManifest(library, "LS");

        Assert.Equal(expected, LosslessSteamDiscovery.Find(new[] { root }, Array.Empty<string>(), false).ExePath);
    }

    [Fact]
    public void Uses_app_uninstall_location_when_steam_root_is_unavailable()
    {
        string directory = Path.Combine(_root, "Installed");
        string expected = MakeExe(directory);
        var result = LosslessSteamDiscovery.Find(Array.Empty<string>(), new[] { directory.Replace('\\', '/') }, true);
        Assert.Equal(expected, result.ExePath);
        Assert.Null(result.ErrorCode);
    }

    [Fact]
    public void Uninstall_entry_can_confirm_default_directory_without_a_manifest()
    {
        string root = MakeLibrary("steam");
        string exe = MakeExe(Path.Combine(root, "steamapps", "common", "Lossless Scaling"));
        Assert.Equal(exe, LosslessSteamDiscovery.Find(new[] { root }, Array.Empty<string>(), true).ExePath);
    }

    [Fact]
    public void Reports_absent_steam_absent_app_and_missing_manifest_separately()
    {
        var log = new List<string>();
        Assert.Equal("SteamPathNotFound", LosslessSteamDiscovery.Find(new[] { _root }, Array.Empty<string>(), false, log.Add).ErrorCode);
        string root = MakeLibrary("steam");
        Assert.Equal("NotInstalled", LosslessSteamDiscovery.Find(new[] { root }, Array.Empty<string>(), false, log.Add).ErrorCode);
        MakeExe(Path.Combine(root, "steamapps", "common", "Lossless Scaling"));
        Assert.Equal("ManifestMissing", LosslessSteamDiscovery.Find(new[] { root }, Array.Empty<string>(), false, log.Add).ErrorCode);
        Assert.All(log, line => Assert.DoesNotContain(_root, line, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("../LS")]
    [InlineData("C:/LS")]
    [InlineData(".")]
    [InlineData("")]
    public void Rejects_invalid_install_directory_in_manifest(string directory)
    {
        string root = MakeLibrary("steam");
        WriteManifest(root, directory);
        Assert.Equal("ManifestInvalid", LosslessSteamDiscovery.Find(new[] { root }, Array.Empty<string>(), false).ErrorCode);
    }

    [Fact]
    public void Valid_manifest_with_no_executable_reports_missing_executable()
    {
        string root = MakeLibrary("steam");
        WriteManifest(root, "Lossless Scaling");
        Assert.Equal("ExecutableMissing", LosslessSteamDiscovery.Find(new[] { root }, Array.Empty<string>(), false).ErrorCode);
    }

    [Fact]
    public void Fresh_request_bypasses_cached_negative_detection()
    {
        var absent = new LosslessSteamDiscovery.Result(null, "ManifestMissing");
        var installed = new LosslessSteamDiscovery.Result(MakeExe(_root), null);
        var current = absent;
        var service = new LosslessScalingService(() => current);
        Assert.Same(absent, service.ResolveInstallation());
        current = installed;
        Assert.Same(absent, service.ResolveInstallation());
        Assert.Same(installed, service.ResolveInstallation(refresh: true));
        Assert.Same(installed, service.ResolveInstallation());
    }

    [Fact]
    public void Undetected_status_reports_code_in_the_widget_payload()
    {
        var service = new LosslessScalingService(() => new(null, "SteamPathNotFound"));
        var json = JsonSerializer.Serialize(service.GetStatus(), new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        using var doc = JsonDocument.Parse(json);
        Assert.False(doc.RootElement.GetProperty("installed").GetBoolean());
        Assert.Equal("SteamPathNotFound", doc.RootElement.GetProperty("installErrorCode").GetString());
    }

    private string MakeLibrary(string name)
    {
        string directory = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(directory, "steamapps"));
        return directory;
    }

    private static string MakeExe(string directory)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "LosslessScaling.exe");
        File.WriteAllText(path, "");
        return path;
    }

    private static void WriteManifest(string root, string directory)
        => File.WriteAllText(Path.Combine(root, "steamapps", "appmanifest_993090.acf"),
            $$""" "APPSTATE" { "appid" "993090" "InstallDir" "{{directory}}" } """);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
