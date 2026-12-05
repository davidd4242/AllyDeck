using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using HaloDeck.App.Bridge.GameBar;
using HaloDeck.App.Native;
using HaloDeck.Core.Models;
using HaloDeck.Core.MultiScreen;
using HaloDeck.Core.Plugins;
using HaloDeck.Core.Services;
using Xunit;

namespace HaloDeck.Tests;

public sealed class ReviewV029Tests
{
    [Fact]
    public void Probe_only_includes_allowed_values_and_configuration_key_names()
    {
        const string xml = """
            <Settings xmlns:app="urn:private-namespace">
              <Hotkey>F9</Hotkey>
              <HotkeyModifierKeys>Alt Control</HotkeyModifierKeys>
              <GameProfiles><Profile secretAttr="secret-attribute-value">
                <Path>C:\SomePrivateDirectory\SomeGame.exe</Path>
                <Title>private window title</Title>
                <app:ScalingType>private scaling profile</app:ScalingType>
              </Profile></GameProfiles>
            </Settings>
            """;
        var report = LosslessProbe.FormatReport(new Version(3, 2, 1), true, true, false, xml);

        Assert.Contains("3.2.1", report);
        Assert.Contains("Ctrl+Alt+F9", report);
        Assert.Contains("ScalingType", report);
        Assert.Contains("@secretAttr", report);
        Assert.DoesNotContain("SomePrivateDirectory", report);
        Assert.DoesNotContain("private window title", report);
        Assert.DoesNotContain("private scaling profile", report);
        Assert.DoesNotContain("secret-attribute-value", report);
        Assert.DoesNotContain("urn:private-namespace", report);
        Assert.DoesNotContain("private exception content",
            LosslessProbe.FormatReport(null, false, false, null, "<Settings>private exception content"));
        Assert.Equal("steam://rungameid/993090", LosslessScalingService.SteamLaunchUri);
        Assert.InRange(LosslessProbe.IssueUrl.Length, 1, 300);
        Assert.Equal("?title=Lossless Scaling integration report&body=Describe the issue and attach the local diagnostic report if needed.",
            Uri.UnescapeDataString(new Uri(LosslessProbe.IssueUrl).Query));
    }

    [Fact]
    public void Scaling_confirmation_requires_verified_state_transition_and_correct_foreground_monitor()
    {
        var idle = new LosslessScalingService.Observation(100, null, false);
        var active = new LosslessScalingService.Observation(100, (nint)3, false);
        Assert.True(LosslessScalingService.ConfirmsTransition(idle, active, 2, 2, 10, 10));
        Assert.True(LosslessScalingService.ConfirmsTransition(idle, active, 2, 3, 10, 10));
        Assert.False(LosslessScalingService.ConfirmsTransition(idle, active, 2, 4, 10, 10));
        Assert.False(LosslessScalingService.ConfirmsTransition(idle, active, 2, 2, 10, 11));
        Assert.False(LosslessScalingService.ConfirmsTransition(idle, idle, 2, 2, 10, 10));
        Assert.False(LosslessScalingService.ConfirmsTransition(idle, active with { Unknown = true }, 2, 2, 10, 10));
        Assert.False(LosslessScalingService.ConfirmsTransition(idle, active with { ProcessId = 101 }, 2, 2, 10, 10));
        Assert.True(LosslessScalingService.ConfirmsTransition(active, idle, 2, 2, 10, 0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-sha256")]
    public async Task Plugin_package_requires_a_sha256_before_download(string sha256)
    {
        using var handler = new StubHandler(_ => throw new InvalidOperationException("unexpected HTTP request"));
        using var http = new HttpClient(handler);
        using var registry = new PluginRegistryClient(http);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            registry.DownloadAndInstallAsync(null!, "https://example.invalid/plugin.zip", sha256));
        Assert.Contains("SHA-256", ex.Message);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("https://example.invalid/update.zip.sha256", 1)]
    public async Task Portable_update_does_not_download_zip_without_valid_checksum(string sha256Url, int expectedRequests)
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("checksum is missing")
        });
        using var http = new HttpClient(handler);
        using var app = new AppUpdateService(http, selfUpdateSupported: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => app.DownloadAndStageUpdateAsync(new AppUpdateInfo
        {
            DownloadUrl = "https://example.invalid/update.zip",
            Sha256Url = sha256Url
        }));

        Assert.Contains("SHA-256", ex.Message);
        Assert.Equal(expectedRequests, handler.Requests.Count);
        Assert.All(handler.Requests, url => Assert.EndsWith(".sha256", url));
    }

    [Fact]
    public void Plugin_backend_consent_is_bound_to_the_installed_revision()
    {
        string temp = Path.Combine(Path.GetTempPath(), $"AllyDeck-consent-{Guid.NewGuid():N}");
        string source = Directory.CreateDirectory(Path.Combine(temp, "source")).FullName;
        try
        {
            File.WriteAllText(Path.Combine(source, "plugin.json"), """
                {
                  "id":"review.consent","name":"Consent","version":"1.0.0","entry":"index.html",
                  "permissions":["backend"],
                  "backend":{"type":"stdio-jsonrpc","executable":"worker.ps1"}
                }
                """);
            File.WriteAllText(Path.Combine(source, "index.html"), "<!doctype html>");
            File.WriteAllText(Path.Combine(source, "worker.ps1"), "exit 0");
            var store = new PluginStoreService(Path.Combine(temp, "store"));

            var first = store.InstallFromDirectory(source);
            Assert.False(first.BackendConsentAccepted);
            Assert.Throws<InvalidOperationException>(() => store.SetEnabled(first.Id, true));
            Assert.True(store.SetEnabled(first.Id, true, consentAccepted: true, installRevision: first.InstallRevision).BackendConsentAccepted);

            File.WriteAllText(Path.Combine(source, "worker.ps1"), "exit 1");
            var replacement = store.InstallFromDirectory(source);
            Assert.False(replacement.Enabled);
            Assert.False(replacement.BackendConsentAccepted);
            Assert.NotEqual(first.InstallRevision, replacement.InstallRevision);
            Assert.Throws<InvalidOperationException>(() =>
                store.SetEnabled(first.Id, true, consentAccepted: true, installRevision: first.InstallRevision));
            Assert.True(store.SetEnabled(replacement.Id, true, consentAccepted: true,
                installRevision: replacement.InstallRevision).Enabled);
        }
        finally { Directory.Delete(temp, recursive: true); }
    }

    [Fact]
    public async Task Oversize_gamebar_response_has_same_id_and_does_not_close_channel()
    {
        var sent = new ConcurrentQueue<string>();
        var delivered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var channel = new GameBarUiChannel("gamebar-test", (json, _) =>
        {
            sent.Enqueue(json);
            if (sent.Count == 2) delivered.TrySetResult();
            return Task.FromResult(true);
        });
        try
        {
            channel.PostJson(JsonSerializer.Serialize(new { id = "r_1", result = new string('x', GameBarUiChannel.MaxJsonChars) }));
            channel.PostJson("""{"type":"response","id":"r_2","ok":true}""");
            await delivered.Task.WaitAsync(TimeSpan.FromSeconds(3));

            Assert.True(channel.IsOpen);
            var replies = sent.ToArray();
            using var error = JsonDocument.Parse(replies[0]);
            Assert.Equal("r_1", error.RootElement.GetProperty("id").GetString());
            Assert.Equal("GameBarMessageTooLarge", error.RootElement.GetProperty("error").GetString());
            Assert.Contains("r_2", replies[1]);
        }
        finally { channel.Close("test complete"); }
    }

    [Fact]
    public void Window_pages_count_serialized_titles_paths_and_envelope()
    {
        var windows = Enumerable.Range(1, 4).Select(i => new WindowInfo
        {
            Hwnd = HwndText.Format(i),
            Title = new string('界', 2100),
            ExePath = new string('界', 700)
        }).ToArray();
        var header = new MsWindowsResult { SnapshotId = "page", NextOffset = int.MaxValue };
        string Reply(MsWindowsResult result) => JsonSerializer.Serialize(new { type = "response", id = "r_123", ok = true, result });
        int envelope = Reply(header).Length;
        int Measure(WindowInfo window) => JsonSerializer.Serialize(window).Length;

        var first = GameBarWindowPage.Build(windows, 0, header, envelope, Measure,
            window => window with { Icon = new string('x', GameBarUiChannel.MaxJsonChars) });
        Assert.True(first.Ok);
        Assert.Single(first.Windows);
        Assert.Null(first.Windows[0].Icon);
        Assert.Equal<int?>(1, first.NextOffset);
        Assert.InRange(Reply(first).Length, 1, GameBarUiChannel.MaxJsonChars);
        var second = GameBarWindowPage.Build(windows, first.NextOffset!.Value, header, envelope, Measure, null);
        Assert.Equal(windows[1].Hwnd, Assert.Single(second.Windows).Hwnd);
        Assert.Equal<int?>(2, second.NextOffset);
    }

    [Fact]
    public void Qam_shoulder_press_is_deferred_for_combos_and_single_press_still_navigates()
    {
        var bindings = GamepadChordArbiter.ReadBindings(new AppSettings());
        var arbiter = new GamepadChordArbiter();
        var rb = XInputButtons.RightShoulder;
        var combo = rb | XInputButtons.Back;
        var down = arbiter.Update(rb, XInputButtons.None, bindings, uiActive: true);

        Assert.Equal(rb, down.Deferred & rb);
        Assert.Equal(XInputButtons.None, down.Released);
        Assert.Null(down.Command);
        Assert.Equal<GamepadCommand?>(GamepadCommand.Qam, arbiter.Update(combo, rb, bindings, uiActive: true).Command);
        Assert.Equal(XInputButtons.None, arbiter.Update(XInputButtons.None, combo, bindings, uiActive: true).Released);

        arbiter.Update(rb, XInputButtons.None, bindings, uiActive: true);
        Assert.Equal(rb, arbiter.Update(XInputButtons.None, rb, bindings, uiActive: true).Released);
    }

    [Theory]
    [InlineData("LB", null)]
    [InlineData("LB", "A")]
    [InlineData("GUIDE", null)]
    public void Changing_qam_combo_rejects_duplicates_subsets_and_guide(string button, string? extra)
    {
        var updated = new AppSettings();
        updated.QamGamepadCombo.Buttons = extra is null ? ["BACK", button] : ["BACK", button, extra];
        Assert.Throws<ArgumentException>(() => GamepadChordArbiter.ValidateChanges(new AppSettings(), updated));
    }

    [Fact]
    public void Legacy_overlapping_combos_only_claim_one_action_per_press()
    {
        var legacy = new AppSettings();
        legacy.QamGamepadCombo.Buttons = ["BACK", "LB"];
        var bindings = GamepadChordArbiter.ReadBindings(legacy);
        var arbiter = new GamepadChordArbiter();
        var combo = XInputButtons.Back | XInputButtons.LeftShoulder;
        Assert.Equal<GamepadCommand?>(GamepadCommand.Console, arbiter.Update(combo, XInputButtons.None, bindings, uiActive: true).Command);
        Assert.Null(arbiter.Update(combo | XInputButtons.RightShoulder, combo, bindings, uiActive: true).Command);
    }

    [Fact]
    public void Recording_is_owned_by_its_channel_and_times_out_without_a_controller()
    {
        var recorder = new GamepadComboRecorder();
        var owner = new object();
        var other = new object();
        bool timedOut = false;
        Assert.True(recorder.Begin(owner, "r1", 100, buttons => timedOut = buttons is null));
        Assert.False(recorder.Begin(other, "r2", 100, _ => { }));
        Assert.False(recorder.Cancel(other, "r1"));
        Assert.False(recorder.Cancel(owner, "old"));
        Assert.Equal((true, true), recorder.Observe(XInputButtons.None, connected: false, now: 100 + GamepadComboRecorder.TimeoutMs));
        Assert.True(timedOut);
        Assert.True(recorder.Begin(other, "r2", 20_000, _ => throw new InvalidOperationException("cancelled")));
        Assert.True(recorder.Cancel(other));
        Assert.Equal((false, false), recorder.Observe(XInputButtons.None, connected: true, now: 20_001));
    }

    [Fact]
    public void Recording_ignores_guide_chords_and_records_simultaneous_buttons()
    {
        var recorder = new GamepadComboRecorder();
        List<string>? recorded = null;
        recorder.Begin(new object(), "r1", 0, buttons => recorded = buttons);
        recorder.Observe(XInputButtons.None, true, 1);
        recorder.Observe(XInputButtons.Guide | XInputButtons.Back | XInputButtons.LeftShoulder, true, 2);
        recorder.Observe(XInputButtons.None, true, 3);
        Assert.Null(recorded);
        recorder.Observe(XInputButtons.Back | XInputButtons.RightShoulder, true, 4);
        recorder.Observe(XInputButtons.None, true, 5);
        Assert.Equal(new[] { "BACK", "RB" }, recorded);
    }

    [Fact]
    public void Transferring_navigation_does_not_replay_the_held_console_chord()
    {
        var bindings = GamepadChordArbiter.ReadBindings(new AppSettings());
        var arbiter = new GamepadChordArbiter();
        var combo = XInputButtons.Back | XInputButtons.LeftShoulder;
        Assert.Equal<GamepadCommand?>(GamepadCommand.Console, arbiter.Update(combo, XInputButtons.None, bindings, uiActive: false).Command);

        arbiter.ClearPendingNavigation();
        Assert.Null(arbiter.Update(combo, combo, bindings, uiActive: true).Command);
        Assert.Equal(XInputButtons.None, arbiter.Update(XInputButtons.None, combo, bindings, uiActive: true).Released);
        Assert.Equal<GamepadCommand?>(GamepadCommand.Console, arbiter.Update(combo, XInputButtons.None, bindings, uiActive: true).Command);
    }

    [Fact]
    public void Opening_console_cancels_recording_and_releases_its_owner()
    {
        var recorder = new GamepadComboRecorder();
        int completions = 0;
        Assert.True(recorder.Begin(new object(), "widget", 0, buttons =>
        {
            Assert.NotNull(buttons);
            Assert.Empty(buttons);
            completions++;
        }));
        Assert.True(recorder.IsActive);

        recorder.CancelActive();
        Assert.False(recorder.IsActive);
        Assert.Equal(1, completions);
        Assert.Equal((false, false), recorder.Observe(XInputButtons.A, true, 1));
        Assert.True(recorder.Begin(new object(), "console", 2, _ => { }));
    }

    [Fact]
    public void Combining_xinput_sticks_accepts_the_full_negative_axis_range()
    {
        Assert.Equal(short.MinValue, XInputInterop.SelectDominantAxis(short.MaxValue, short.MinValue));
        Assert.Equal(short.MinValue, XInputInterop.SelectDominantAxis(short.MinValue, 0));
        Assert.Equal((short)100, XInputInterop.SelectDominantAxis(100, -100));
    }

    [Fact]
    public async Task Power_control_publishes_queued_disable_after_delayed_enable_completes()
    {
        var queue = new PowerControlQueue();
        var hardware = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var applied = new List<bool>();

        var enable = queue.RunAsync(async () =>
        {
            await hardware.Task;
            applied.Add(true);
            return true;
        });
        var disable = queue.RunAsync(() =>
        {
            applied.Add(false);
            return Task.FromResult(false);
        });
        Assert.Empty(applied);
        hardware.SetResult();
        await Task.WhenAll(enable, disable).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(new[] { true, false }, applied);
    }

    [Fact]
    public void Pagefile_elevation_uses_a_fixed_command_and_registry_value()
    {
        Assert.Equal("--configure-system-pagefile", PagefileRegistry.Command);
        Assert.Equal(@"C:\pagefile.sys 24576 40960", PagefileRegistry.FormatEntry(@"C:\"));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        internal List<string> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(respond(request));
        }
    }
}
