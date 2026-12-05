using System;
using System.Collections.Generic;

namespace AllyDeck.GameBarWidget
{
    // Runs on the widget dispatcher. Each local observation can be delivered once,
    // with a matching host action or by replaying the pending observations locally.
    internal sealed class GameBarNavigationInput
    {
        internal const int FallbackMs = 150;

        private sealed class Input
        {
            public string Action = string.Empty;
            public long Deadline;
            public bool Confirmed;
        }

        private readonly Action<string> _deliver;
        private readonly Action _timedOut;
        private readonly List<Input> _local = new List<Input>();
        private readonly List<Input> _host = new List<Input>();
        private long _lastHostAction;

        internal GameBarNavigationInput(Action<string> deliver, Action timedOut)
        {
            _deliver = deliver;
            _timedOut = timedOut;
        }

        internal bool IsCentral { get; private set; }

        internal void StartCentral()
        {
            if (IsCentral) return;
            _lastHostAction = 0;
            IsCentral = true;
        }

        internal void UseLocal(bool replayPending)
        {
            IsCentral = false;
            _host.Clear();
            if (replayPending)
            {
                foreach (Input input in _local) _deliver(input.Action);
            }
            _local.Clear();
        }

        internal void DiscardPending()
        {
            _host.Clear();
            _local.Clear();
        }

        internal void ObserveLocal(string action, long now)
        {
            Advance(now);
            if (!IsCentral)
            {
                _deliver(action);
                return;
            }

            int match = _host.FindIndex(input => input.Action == action);
            _local.Add(new Input { Action = action, Deadline = now + FallbackMs, Confirmed = match >= 0 });
            if (match >= 0) _host.RemoveAt(match);
            DeliverConfirmed();
        }

        internal void ObserveHost(string action, long actionSequence, long now)
        {
            Advance(now);
            if (!IsCentral || actionSequence <= _lastHostAction) return;
            _lastHostAction = actionSequence;

            var match = _local.Find(input => !input.Confirmed && input.Action == action);
            if (match == null)
                _host.Add(new Input { Action = action, Deadline = now + FallbackMs });
            else
                match.Confirmed = true;
            DeliverConfirmed();
        }

        internal void Advance(long now)
        {
            if (!IsCentral) return;
            _host.RemoveAll(input => now >= input.Deadline);
            if (_local.Count == 0 || now < _local[0].Deadline) return;

            UseLocal(replayPending: true);
            _timedOut();
        }

        private void DeliverConfirmed()
        {
            while (_local.Count > 0 && _local[0].Confirmed)
            {
                string action = _local[0].Action;
                _local.RemoveAt(0);
                _deliver(action);
            }
        }
    }
}
