using System.Collections.Concurrent;
using HaloDeck.App.Bridge.Channels;
using HaloDeck.App.Bridge.GameBar;
using HaloDeck.Core.Services;
using Xunit;

namespace HaloDeck.Tests;

public sealed class UiChannelHubTests
{
    private sealed class FakeChannel : IUiChannel
    {
        public FakeChannel(string id, string kind = "test") { Id = id; Kind = kind; }
        public string Id { get; }
        public string Kind { get; }
        public bool IsOpen { get; set; } = true;
        public bool ThrowOnPost { get; set; }
        public List<string> Received { get; } = new();
        public event EventHandler? Closed;

        public void PostJson(string json)
        {
            if (ThrowOnPost) throw new InvalidOperationException("boom");
            lock (Received) Received.Add(json);
        }

        public void RaiseClosed() => Closed?.Invoke(this, EventArgs.Empty);
    }

    [Fact]
    public void Reply_GoesOnlyToRequestingChannel()
    {
        var hub = new UiChannelHub();
        var console = new FakeChannel("console");
        var qam = new FakeChannel("qam");
        var gamebar = new FakeChannel("gamebar#1", "gamebar");
        hub.Register(console);
        hub.Register(qam);
        hub.Register(gamebar);

        Assert.True(hub.Reply(gamebar, "{\"type\":\"response\",\"id\":\"r_1\"}"));

        Assert.Single(gamebar.Received);
        Assert.Empty(console.Received);
        Assert.Empty(qam.Received);
    }

    [Fact]
    public void Broadcast_ReachesAllConnectedChannels()
    {
        var hub = new UiChannelHub();
        var channels = new[] { new FakeChannel("console"), new FakeChannel("qam"), new FakeChannel("gamebar#1", "gamebar") };
        foreach (var c in channels) hub.Register(c);

        int delivered = hub.Broadcast("{\"type\":\"event\",\"eventName\":\"stateChanged\"}");

        Assert.Equal(3, delivered);
        Assert.All(channels, c => Assert.Single(c.Received));
    }

    [Fact]
    public void ClosedEvent_RemovesChannel_AndLaterBroadcastSkipsIt()
    {
        var hub = new UiChannelHub();
        var console = new FakeChannel("console");
        var gamebar = new FakeChannel("gamebar#1", "gamebar");
        hub.Register(console);
        hub.Register(gamebar);
        int lastCount = -1;
        hub.ChannelsChanged += n => lastCount = n;

        gamebar.RaiseClosed();

        Assert.False(hub.IsRegistered(gamebar));
        Assert.Equal(1, lastCount);
        Assert.Equal(1, hub.Broadcast("{}"));
        Assert.Empty(gamebar.Received);
        Assert.False(hub.Reply(gamebar, "{}"));
    }

    [Fact]
    public void ChannelThatReportsNotOpen_IsDroppedOnNextSend()
    {
        var hub = new UiChannelHub();
        var console = new FakeChannel("console");
        var gamebar = new FakeChannel("gamebar#1", "gamebar");
        hub.Register(console);
        hub.Register(gamebar);

        gamebar.IsOpen = false;
        Assert.Equal(1, hub.Broadcast("{}"));
        Assert.Equal(1, hub.Count);
        Assert.False(hub.IsRegistered(gamebar));
    }

    [Fact]
    public void ChannelThatThrowsOnPost_IsDropped_OthersStillReceive()
    {
        var hub = new UiChannelHub();
        var bad = new FakeChannel("gamebar#1", "gamebar") { ThrowOnPost = true };
        var good = new FakeChannel("console");
        hub.Register(bad);
        hub.Register(good);

        Assert.Equal(1, hub.Broadcast("{}"));
        Assert.Single(good.Received);
        Assert.False(hub.IsRegistered(bad));
    }

    [Fact]
    public void RegisterTwice_IsIdempotent_AndReconnectGetsNewChannel()
    {
        var hub = new UiChannelHub();
        var first = new FakeChannel("gamebar#1", "gamebar");
        Assert.True(hub.Register(first));
        Assert.False(hub.Register(first));
        Assert.Equal(1, hub.Count);

        first.RaiseClosed();
        var second = new FakeChannel("gamebar#2", "gamebar");
        hub.Register(second);
        hub.Broadcast("{}");

        Assert.Empty(first.Received);
        Assert.Single(second.Received);
    }
}

public sealed class GameBarUiChannelTests
{
    [Fact]
    public async Task Messages_AreSentInOrder()
    {
        var sent = new ConcurrentQueue<string>();
        var channel = new GameBarUiChannel("gamebar#1", async (json, ct) =>
        {
            await Task.Delay(json.EndsWith("0") ? 20 : 1, ct);
            sent.Enqueue(json);
            return true;
        });

        for (int i = 0; i < 30; i++) channel.PostJson("m" + i);
        await channel.FlushAsync(TimeSpan.FromSeconds(5));
        await WaitUntil(() => sent.Count == 30);

        Assert.Equal(Enumerable.Range(0, 30).Select(i => "m" + i), sent.ToArray());
        Assert.True(channel.IsOpen);
        channel.Close("test done");
    }

    [Fact]
    public async Task A_navigation_action_is_revalidated_after_waiting_in_the_send_queue()
    {
        var sent = new ConcurrentQueue<string>();
        var sending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var unblock = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var channel = new GameBarUiChannel("gamebar#1", async (json, ct) =>
        {
            if (json == "state")
            {
                sending.TrySetResult(true);
                await unblock.Task.WaitAsync(ct);
            }
            sent.Enqueue(json);
            return true;
        });

        try
        {
            bool stillOwnsNavigation = true;
            channel.PostJson("state");
            await sending.Task.WaitAsync(TimeSpan.FromSeconds(5));
            channel.PostNavigationAction("stale action", () => stillOwnsNavigation);
            stillOwnsNavigation = false;
            channel.PostJson("next state");
            unblock.TrySetResult(true);

            await WaitUntil(() => sent.Contains("next state"));
            Assert.Equal(new[] { "state", "next state" }, sent.ToArray());
        }
        finally
        {
            channel.Close("test done");
        }
    }

    [Fact]
    public async Task SendFailure_ClosesChannel_AndHubRemovesIt()
    {
        var hub = new UiChannelHub();
        var channel = new GameBarUiChannel("gamebar#1", (json, ct) => Task.FromResult(false));
        hub.Register(channel);

        hub.Broadcast("{}");
        await WaitUntil(() => !channel.IsOpen);

        Assert.False(channel.IsOpen);
        Assert.False(hub.IsRegistered(channel));
        Assert.Throws<InvalidOperationException>(() => channel.PostJson("{}"));
    }

    [Fact]
    public async Task SendTimeout_ClosesChannel()
    {
        var channel = new GameBarUiChannel(
            "gamebar#1",
            async (json, ct) => { await Task.Delay(Timeout.Infinite, ct); return true; },
            sendTimeout: TimeSpan.FromMilliseconds(100));
        bool closedRaised = false;
        channel.Closed += (_, _) => closedRaised = true;

        channel.PostJson("{}");
        await WaitUntil(() => !channel.IsOpen);

        Assert.True(closedRaised);
        Assert.Contains("timed out", channel.CloseReason);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(10);
        Assert.True(condition(), "condition not met within 5s");
    }
}

public sealed class GameBarActivationSignalTests
{
    private static string UniqueName() => $@"Local\AllyDeck.Test.{Guid.NewGuid():N}";

    [Fact]
    public void SecondInstance_SignalsFirstInstance()
    {
        string name = UniqueName();
        using var primary = GameBarActivationSignal.CreatePrimary(name);
        using var signaled = new ManualResetEventSlim(false);
        primary.Signaled += () => signaled.Set();

        Assert.True(GameBarActivationSignal.TrySignalExisting(name));
        Assert.True(signaled.Wait(TimeSpan.FromSeconds(5)), "primary did not observe the signal");
        Assert.False(primary.OpenedExisting);
    }

    [Fact]
    public void RepeatedSignals_AreEachDelivered()
    {
        string name = UniqueName();
        using var primary = GameBarActivationSignal.CreatePrimary(name);
        int count = 0;
        using var second = new ManualResetEventSlim(false);
        primary.Signaled += () => { if (Interlocked.Increment(ref count) >= 2) second.Set(); };

        Assert.True(GameBarActivationSignal.TrySignalExisting(name));
        SpinWait.SpinUntil(() => Volatile.Read(ref count) >= 1, TimeSpan.FromSeconds(5));
        Assert.True(GameBarActivationSignal.TrySignalExisting(name));
        Assert.True(second.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void NoRunningInstance_TrySignalReturnsFalse()
    {
        Assert.False(GameBarActivationSignal.TrySignalExisting(UniqueName()));
    }

    [Fact]
    public void AfterPrimaryDisposed_TrySignalReturnsFalse()
    {
        string name = UniqueName();
        var primary = GameBarActivationSignal.CreatePrimary(name);
        primary.Dispose();
        // 线程池等待线程可能在 Unregister 回调之后才释放它持有的句柄引用，允许短暂延迟
        bool gone = SpinWait.SpinUntil(() => !GameBarActivationSignal.TrySignalExisting(name), TimeSpan.FromSeconds(2));
        Assert.True(gone, "named event still exists 2s after the primary was disposed");
    }

    [Fact]
    public void SecurityDescriptor_GrantsOnlyCurrentUserSignalRights_WithMediumLabel()
    {
        string sid = GameBarActivationSignal.CurrentUserSid();
        string sddl = GameBarActivationSignal.BuildSecurityDescriptorSddl(sid);

        Assert.StartsWith("D:P", sddl);                         // protected DACL
        Assert.Contains($"(A;;0x100002;;;{sid})", sddl);        // SYNCHRONIZE | EVENT_MODIFY_STATE only
        Assert.Contains("S:(ML;;NW;;;ME)", sddl);               // medium integrity, no-write-up
        Assert.DoesNotContain(";;;WD)", sddl);                  // no Everyone
        Assert.DoesNotContain(";;;AN)", sddl);                  // no anonymous
        Assert.Throws<ArgumentException>(() => GameBarActivationSignal.BuildSecurityDescriptorSddl("Everyone"));
    }
}

public sealed class PackagedSelfUpdateTests
{
    [Fact]
    public async Task PackagedRuntime_RefusesInPlaceUpdate()
    {
        using var svc = new AppUpdateService(new HttpClient(), selfUpdateSupported: false);
        Assert.False(svc.SelfUpdateSupported);
        var info = new AppUpdateInfo { HasUpdate = true, DownloadUrl = "https://github.com/davidd4242/AllyDeck/releases/download/v9.9.9/x.zip" };
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.DownloadAndStageUpdateAsync(info));
        Assert.Contains("MSIX", ex.Message);
    }

    [Fact]
    public void UnpackagedTestHost_SupportsSelfUpdate_ByDefault()
    {
        // 测试进程没有包身份
        Assert.False(PackageIdentity.IsPackaged);
        using var svc = new AppUpdateService(new HttpClient());
        Assert.True(svc.SelfUpdateSupported);
        Assert.Equal(@"C:\x\HaloDeck.exe", PackageIdentity.ResolveSelfLaunchPath(@"C:\x\HaloDeck.exe"));
    }
}
