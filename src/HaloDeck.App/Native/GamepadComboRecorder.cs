using System.Numerics;

namespace HaloDeck.App.Native;

internal sealed class GamepadComboRecorder
{
    internal const long TimeoutMs = 12_000;
    private readonly object _gate = new();
    private Recording? _recording;

    internal bool IsActive
    {
        get { lock (_gate) return _recording is not null; }
    }

    private sealed class Recording(object owner, string id, long deadline, Action<List<string>?> complete)
    {
        public object Owner { get; } = owner;
        public string Id { get; } = id;
        public long Deadline { get; } = deadline;
        public Action<List<string>?> Complete { get; } = complete;
        public bool WaitRelease { get; set; } = true;
        public XInputButtons Mask { get; set; }
    }

    internal bool Begin(object owner, string id, long now, Action<List<string>?> complete)
    {
        lock (_gate)
        {
            if (_recording is { } active && !ReferenceEquals(active.Owner, owner)) return false;
            _recording = new(owner, id, now + TimeoutMs, complete);
            return true;
        }
    }

    internal bool Cancel(object owner, string? id = null, bool notify = false)
    {
        Recording cancelled;
        lock (_gate)
        {
            if (_recording is not { } active || !ReferenceEquals(active.Owner, owner) ||
                (id is not null && active.Id != id)) return false;
            cancelled = active;
            _recording = null;
        }
        if (notify) cancelled.Complete([]);
        return true;
    }

    internal void CancelActive()
    {
        Recording? cancelled;
        lock (_gate)
        {
            cancelled = _recording;
            _recording = null;
        }
        // An empty capture clears the page's recorder. Null is reserved for timeouts.
        cancelled?.Complete([]);
    }

    internal (bool WasRecording, bool Ended) Observe(XInputButtons buttons, bool connected, long now)
    {
        Recording? finished = null;
        List<string>? captured = null;
        lock (_gate)
        {
            if (_recording is not { } active) return (false, false);
            if (now >= active.Deadline)
            {
                finished = active;
            }
            else if (connected)
            {
                if ((buttons & XInputButtons.Guide) != 0)
                {
                    active.WaitRelease = true;
                    active.Mask = XInputButtons.None;
                }
                else if (active.WaitRelease)
                {
                    active.WaitRelease = buttons != XInputButtons.None;
                }
                else if (buttons == XInputButtons.None && active.Mask != XInputButtons.None)
                {
                    finished = active;
                    captured = XInputInterop.ToButtonNames(active.Mask);
                }
                else
                {
                    var known = buttons & XInputInterop.KnownNonGuideButtonsMask;
                    if (BitOperations.PopCount((uint)known) >= BitOperations.PopCount((uint)active.Mask))
                        active.Mask = known;
                }
            }

            if (finished is not null) _recording = null;
        }
        finished?.Complete(captured);
        return (true, finished is not null);
    }
}
