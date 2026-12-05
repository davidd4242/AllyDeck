using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Gaming.XboxGameBar;
using Windows.Gaming.Input;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;

namespace AllyDeck.GameBarWidget
{
    internal sealed class GamepadNavigator
    {
        private const int InitialRepeatMs = 260;
        private const int RepeatIntervalMs = 95;
        private const double StickThreshold = 0.55;
        private const double StickReleaseThreshold = 0.35;

        private static readonly Dictionary<VirtualKey, string> KeyActions = new Dictionary<VirtualKey, string>
        {
            { VirtualKey.GamepadDPadUp, "UP" }, { VirtualKey.GamepadLeftThumbstickUp, "UP" },
            { VirtualKey.GamepadDPadDown, "DOWN" }, { VirtualKey.GamepadLeftThumbstickDown, "DOWN" },
            { VirtualKey.GamepadDPadLeft, "LEFT" }, { VirtualKey.GamepadLeftThumbstickLeft, "LEFT" },
            { VirtualKey.GamepadDPadRight, "RIGHT" }, { VirtualKey.GamepadLeftThumbstickRight, "RIGHT" },
            { VirtualKey.GamepadA, "A" }, { VirtualKey.GamepadB, "B" },
            { VirtualKey.GamepadX, "X" }, { VirtualKey.GamepadY, "Y" },
            { VirtualKey.GamepadLeftShoulder, "LB" }, { VirtualKey.GamepadRightShoulder, "RB" }
        };

        private sealed class Button
        {
            public readonly string Action;
            public readonly GamepadButtons Flag;
            public bool Held;
            public bool Suppressed;
            public long RepeatAt;

            public Button(string action, GamepadButtons flag)
            {
                Action = action;
                Flag = flag;
            }
        }

        private readonly Button[] _buttons =
        {
            new Button("UP", GamepadButtons.DPadUp), new Button("DOWN", GamepadButtons.DPadDown),
            new Button("LEFT", GamepadButtons.DPadLeft), new Button("RIGHT", GamepadButtons.DPadRight),
            new Button("A", GamepadButtons.A), new Button("B", GamepadButtons.B),
            new Button("X", GamepadButtons.X), new Button("Y", GamepadButtons.Y),
            new Button("LB", GamepadButtons.LeftShoulder), new Button("RB", GamepadButtons.RightShoulder),
            new Button("START", GamepadButtons.Menu)
        };
        private readonly CoreWindow _window;
        private readonly XboxGameBarWidget _widget;
        private readonly DispatcherTimer _timer;
        private readonly Dictionary<VirtualKey, string> _heldKeys = new Dictionary<VirtualKey, string>();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private bool _viewKey;
        private bool _waitForRelease = true;

        public event Action<string> NavigationAction;
        public event Action Tick;

        public GamepadNavigator(CoreWindow window, XboxGameBarWidget widget)
        {
            _window = window;
            _widget = widget;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += OnPollTick;
        }

        public void Attach()
        {
            _window.Dispatcher.AcceleratorKeyActivated += OnAcceleratorKeyActivated;
            _window.Activated += OnWindowActivated;
            if (_widget != null) _widget.VisibleChanged += OnWidgetStateChanged;
            UpdateTimer();
        }

        public void Detach()
        {
            _window.Dispatcher.AcceleratorKeyActivated -= OnAcceleratorKeyActivated;
            _window.Activated -= OnWindowActivated;
            if (_widget != null) _widget.VisibleChanged -= OnWidgetStateChanged;
            _timer.Stop();
            ResetButtons();
        }

        private void OnAcceleratorKeyActivated(CoreDispatcher sender, AcceleratorKeyEventArgs args)
        {
            bool down = args.EventType == CoreAcceleratorKeyEventType.KeyDown ||
                        args.EventType == CoreAcceleratorKeyEventType.SystemKeyDown;
            bool up = args.EventType == CoreAcceleratorKeyEventType.KeyUp ||
                      args.EventType == CoreAcceleratorKeyEventType.SystemKeyUp;
            if ((!down && !up) || !WidgetVisible()) return;

            // View and Menu remain available to Game Bar. An observed View key also
            // protects shoulder presses when WGI cannot read this controller.
            if (args.VirtualKey == VirtualKey.GamepadView)
            {
                _viewKey = down;
                SampleButtons(null);
                return;
            }

            string action;
            if (!KeyActions.TryGetValue(args.VirtualKey, out action)) return;
            args.Handled = true;
            if (down && args.KeyStatus.WasKeyDown) return;
            if (down) _heldKeys[args.VirtualKey] = action;
            else _heldKeys.Remove(args.VirtualKey);
            SampleButtons(up ? action : null);
        }

        private void OnWindowActivated(CoreWindow sender, Windows.UI.Core.WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState == CoreWindowActivationState.Deactivated) ResetButtons();
        }

        private void OnWidgetStateChanged(XboxGameBarWidget sender, object args)
        {
            if (_window.Dispatcher.HasThreadAccess) UpdateTimer();
            else _ = _window.Dispatcher.RunAsync(CoreDispatcherPriority.Normal, UpdateTimer);
        }

        private void UpdateTimer()
        {
            if (WidgetVisible())
            {
                if (!_timer.IsEnabled) _timer.Start();
            }
            else
            {
                _timer.Stop();
                ResetButtons();
            }
        }

        private bool WidgetVisible()
        {
            try { return _widget == null || _widget.Visible; }
            catch { return false; }
        }

        private bool PollingAllowed()
        {
            // CoreWindow foreground activation protects pinned and unfocused widgets.
            // Routed keys are addressed to this window, so they can still work if FSE
            // reports a different activation or display mode.
            try { return _window.ActivationMode == CoreWindowActivationMode.ActivatedInForeground; }
            catch { return false; }
        }

        private void ResetButtons()
        {
            _heldKeys.Clear();
            _viewKey = false;
            _waitForRelease = true;
            foreach (Button button in _buttons)
            {
                button.Held = false;
                button.Suppressed = false;
                button.RepeatAt = 0;
            }
        }

        private void OnPollTick(object sender, object e)
        {
            if (!WidgetVisible()) return;
            Tick?.Invoke();
            SampleButtons(null);
        }

        private void SampleButtons(string releasedKey)
        {
            bool pollingAllowed = PollingAllowed();
            GamepadReading reading = default(GamepadReading);
            bool read = (pollingAllowed || _heldKeys.ContainsValue("LB") || _heldKeys.ContainsValue("RB") ||
                         releasedKey == "LB" || releasedKey == "RB") && TryReadMerged(out reading);
            bool viewHeld = _viewKey || Has(reading.Buttons, GamepadButtons.View);
            if (!pollingAllowed || !read)
            {
                _waitForRelease = true;
            }
            else if (_waitForRelease && !viewHeld &&
                     Math.Abs(reading.LeftThumbstickX) < StickReleaseThreshold &&
                     Math.Abs(reading.LeftThumbstickY) < StickReleaseThreshold)
            {
                bool allReleased = true;
                foreach (Button button in _buttons) allReleased &= !Has(reading.Buttons, button.Flag);
                if (allReleased) _waitForRelease = false;
            }

            bool useReading = pollingAllowed && read && !_waitForRelease;
            long now = _clock.ElapsedMilliseconds;
            foreach (Button button in _buttons)
            {
                bool held = _heldKeys.ContainsValue(button.Action) ||
                            (useReading && (Has(reading.Buttons, button.Flag) || StickHeld(button.Action, reading)));
                bool shoulder = button.Flag == GamepadButtons.LeftShoulder || button.Flag == GamepadButtons.RightShoulder;
                if (shoulder && viewHeld && (held || button.Held)) button.Suppressed = true;
                if (!held)
                {
                    // Shoulder taps are committed on release so View may arrive in either order.
                    if (shoulder && button.Held && !button.Suppressed && (useReading || releasedKey == button.Action))
                        NavigationAction?.Invoke(button.Action);
                    button.Held = false;
                    button.Suppressed = false;
                    continue;
                }

                bool direction = button.Flag == GamepadButtons.DPadUp || button.Flag == GamepadButtons.DPadDown ||
                                 button.Flag == GamepadButtons.DPadLeft || button.Flag == GamepadButtons.DPadRight;
                if (!button.Held)
                {
                    button.Held = true;
                    button.RepeatAt = now + InitialRepeatMs;
                    if (!shoulder) NavigationAction?.Invoke(button.Action);
                }
                else if (direction && now >= button.RepeatAt)
                {
                    button.RepeatAt = now + RepeatIntervalMs;
                    NavigationAction?.Invoke(button.Action);
                }
            }
        }

        private static bool StickHeld(string action, GamepadReading reading)
        {
            switch (action)
            {
                case "UP": return reading.LeftThumbstickY > StickThreshold;
                case "DOWN": return reading.LeftThumbstickY < -StickThreshold;
                case "LEFT": return reading.LeftThumbstickX < -StickThreshold;
                case "RIGHT": return reading.LeftThumbstickX > StickThreshold;
                default: return false;
            }
        }

        private static bool TryReadMerged(out GamepadReading merged)
        {
            merged = default(GamepadReading);
            IReadOnlyList<Gamepad> pads;
            try { pads = Gamepad.Gamepads; }
            catch { return false; }

            bool any = false;
            foreach (Gamepad pad in pads)
            {
                GamepadReading r;
                try { r = pad.GetCurrentReading(); }
                catch { continue; }
                any = true;
                merged.Buttons |= r.Buttons;
                if (Math.Abs(r.LeftThumbstickX) > Math.Abs(merged.LeftThumbstickX)) merged.LeftThumbstickX = r.LeftThumbstickX;
                if (Math.Abs(r.LeftThumbstickY) > Math.Abs(merged.LeftThumbstickY)) merged.LeftThumbstickY = r.LeftThumbstickY;
            }
            return any;
        }

        private static bool Has(GamepadButtons value, GamepadButtons flag)
        {
            return (value & flag) != GamepadButtons.None;
        }
    }
}
