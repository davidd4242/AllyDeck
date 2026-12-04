using System;
using System.Collections.Generic;
using Microsoft.Gaming.XboxGameBar;
using Windows.Gaming.Input;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;

namespace AllyDeck.GameBarWidget
{
    /// <summary>
    /// 小组件获得焦点时的手柄导航。
    ///
    /// 为什么需要：HaloDeck.exe 的 InputHubService 只在它自己的 QAM / 主控台窗口获得焦点时才把 XInput 翻译成
    /// gamepadAction 推给页面（ActiveUiTarget = "qam"/"console"）。Game Bar 打开、焦点在小组件上时，
    /// ActiveUiTarget 为空，HaloDeck 不发任何导航动作；Game Bar 把手柄输入交给了小组件自己的 CoreWindow。
    ///
    /// 两个输入来源，谁先送到第一个动作，本次运行就只用谁（另一个之后整体忽略），避免同一次按键走两遍：
    ///   1. 按键事件：Game Bar 把手柄转成 VirtualKey.Gamepad* 发给小组件窗口，在 CoreDispatcher.AcceleratorKeyActivated
    ///      这一层截获（早于 XAML 路由和 WebView2），映射后标记 Handled，防止 XAML 的 XY 焦点把焦点移出 WebView2。
    ///   2. Windows.Gaming.Input 轮询（兜底）：只在 小组件可见 + Game Bar 处于前台模式 + 小组件窗口是前台激活状态 时读取，
    ///      Game Bar 收起（仅钉住）或焦点在游戏 / 其他小组件上时不读取，不会在游戏里误触发。
    ///
    /// 只映射 方向键 / 左摇杆 → UP/DOWN/LEFT/RIGHT（按住连发），A、B、LB、RB。
    /// Xbox 键、菜单键、视图键等系统键一律不碰，交给 Game Bar。
    /// </summary>
    internal sealed class GamepadNavigator
    {
        // 与 HaloDeck InputHubService 一致的连发节奏和摇杆阈值
        private const int InitialRepeatMs = 260;
        private const int RepeatIntervalMs = 95;
        private const double StickThreshold = 0.55;
        private const double StickReleaseThreshold = 0.35;

        private enum InputSource { None, KeyEvents, Polling }

        private readonly CoreWindow _window;
        private readonly XboxGameBarWidget _widget;
        private readonly DispatcherTimer _timer;
        private readonly Dictionary<string, DateTime> _repeatAt = new Dictionary<string, DateTime>();

        private InputSource _source = InputSource.None;
        private GamepadButtons _prevButtons = GamepadButtons.None;
        private bool _waitForRelease = true;
        private bool _pollingWasActive;
        private bool _attached;

        /// <summary>导航动作：UP / DOWN / LEFT / RIGHT / A / B / LB / RB（与 app.js handleGamepadAction 的动作名一致）。</summary>
        public event Action<string> NavigationAction;

        public GamepadNavigator(CoreWindow window, XboxGameBarWidget widget)
        {
            _window = window;
            _widget = widget;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += OnPollTick;
        }

        private bool _centralNavigation;
        public void SetCentralNavigation(bool enabled)
        {
            if (_centralNavigation == enabled) return;
            _centralNavigation = enabled;
            ResetPolling();
            UpdateTimer();
        }

        public void Attach()
        {
            if (_attached || _window == null) return;
            _attached = true;
            _window.Dispatcher.AcceleratorKeyActivated += OnAcceleratorKeyActivated;
            _window.Activated += OnWindowActivated;
            if (_widget != null)
            {
                _widget.VisibleChanged += OnWidgetStateChanged;
                _widget.GameBarDisplayModeChanged += OnWidgetStateChanged;
            }
            UpdateTimer();
        }

        public void Detach()
        {
            if (!_attached) return;
            _attached = false;
            _window.Dispatcher.AcceleratorKeyActivated -= OnAcceleratorKeyActivated;
            _window.Activated -= OnWindowActivated;
            if (_widget != null)
            {
                _widget.VisibleChanged -= OnWidgetStateChanged;
                _widget.GameBarDisplayModeChanged -= OnWidgetStateChanged;
            }
            _timer.Stop();
        }

        // ---------------- 来源 1：Game Bar 转发给小组件窗口的 Gamepad 虚拟键 ----------------

        private void OnAcceleratorKeyActivated(CoreDispatcher sender, AcceleratorKeyEventArgs args)
        {
            if (args.EventType != CoreAcceleratorKeyEventType.KeyDown &&
                args.EventType != CoreAcceleratorKeyEventType.SystemKeyDown)
            {
                return;
            }

            bool isDirection;
            string action = MapVirtualKey(args.VirtualKey, out isDirection);
            if (action == null) return; // 系统键和未映射的键原样放行

            args.Handled = true;
            // 按钮只在首次按下时触发；方向键按住时由系统自动重复，照常连发
            if (_centralNavigation || (!isDirection && args.KeyStatus.WasKeyDown)) return;
            Emit(InputSource.KeyEvents, action);
        }

        internal static string MapVirtualKey(VirtualKey key, out bool isDirection)
        {
            isDirection = true;
            switch (key)
            {
                case VirtualKey.GamepadDPadUp:
                case VirtualKey.GamepadLeftThumbstickUp:
                    return "UP";
                case VirtualKey.GamepadDPadDown:
                case VirtualKey.GamepadLeftThumbstickDown:
                    return "DOWN";
                case VirtualKey.GamepadDPadLeft:
                case VirtualKey.GamepadLeftThumbstickLeft:
                    return "LEFT";
                case VirtualKey.GamepadDPadRight:
                case VirtualKey.GamepadLeftThumbstickRight:
                    return "RIGHT";
            }

            isDirection = false;
            switch (key)
            {
                case VirtualKey.GamepadA: return "A";
                case VirtualKey.GamepadB: return "B";
                case VirtualKey.GamepadLeftShoulder: return "LB";
                case VirtualKey.GamepadRightShoulder: return "RB";
                default: return null; // GamepadMenu / GamepadView / 扳机 / 右摇杆等不处理
            }
        }

        // ---------------- 来源 2：Windows.Gaming.Input 轮询（兜底） ----------------

        private void OnWindowActivated(CoreWindow sender, Windows.UI.Core.WindowActivatedEventArgs args)
        {
            WidgetLog.Write("gamepad: window activation=" + args.WindowActivationState + " mode=" + SafeActivationMode());
            UpdateTimer();
        }

        private void OnWidgetStateChanged(XboxGameBarWidget sender, object args)
        {
            UpdateTimer();
        }

        private void UpdateTimer()
        {
            bool shouldRun = _attached && !_centralNavigation && _source != InputSource.KeyEvents && WidgetShown();
            if (shouldRun && !_timer.IsEnabled)
            {
                _timer.Start();
            }
            else if (!shouldRun && _timer.IsEnabled)
            {
                _timer.Stop();
                ResetPolling();
            }
        }

        private bool WidgetShown()
        {
            if (_widget == null) return true; // 从开始菜单直接启动（调试）
            try
            {
                return _widget.Visible && _widget.GameBarDisplayMode == XboxGameBarDisplayMode.Foreground;
            }
            catch
            {
                return false;
            }
        }

        private string SafeActivationMode()
        {
            try { return _window.ActivationMode.ToString(); } catch { return "?"; }
        }

        private bool PollingAllowed()
        {
            if (_source == InputSource.KeyEvents || !WidgetShown()) return false;
            try
            {
                return _window.ActivationMode == CoreWindowActivationMode.ActivatedInForeground;
            }
            catch
            {
                return false;
            }
        }

        private void ResetPolling()
        {
            _repeatAt.Clear();
            _waitForRelease = true;
            _pollingWasActive = false;
        }

        private void OnPollTick(object sender, object e)
        {
            if (_source == InputSource.KeyEvents)
            {
                UpdateTimer();
                return;
            }

            if (!PollingAllowed())
            {
                if (_pollingWasActive) ResetPolling();
                return;
            }
            _pollingWasActive = true;

            GamepadReading reading;
            if (!TryReadMerged(out reading))
            {
                _prevButtons = GamepadButtons.None;
                _repeatAt.Clear();
                return;
            }

            GamepadButtons buttons = reading.Buttons;
            bool up = Has(buttons, GamepadButtons.DPadUp) || reading.LeftThumbstickY > StickThreshold;
            bool down = Has(buttons, GamepadButtons.DPadDown) || reading.LeftThumbstickY < -StickThreshold;
            bool left = Has(buttons, GamepadButtons.DPadLeft) || reading.LeftThumbstickX < -StickThreshold;
            bool right = Has(buttons, GamepadButtons.DPadRight) || reading.LeftThumbstickX > StickThreshold;

            // 刚进入可读状态时，正按着的键（例如打开 Game Bar 用的键）要先全部松开，避免一进来就误触发
            if (_waitForRelease)
            {
                bool sticksIdle = Math.Abs(reading.LeftThumbstickX) < StickReleaseThreshold &&
                                  Math.Abs(reading.LeftThumbstickY) < StickReleaseThreshold;
                bool anyNavButton = Has(buttons, GamepadButtons.A | GamepadButtons.B |
                                                 GamepadButtons.LeftShoulder | GamepadButtons.RightShoulder |
                                                 GamepadButtons.DPadUp | GamepadButtons.DPadDown |
                                                 GamepadButtons.DPadLeft | GamepadButtons.DPadRight);
                _prevButtons = buttons;
                if (anyNavButton || !sticksIdle) return;
                _waitForRelease = false;
                return;
            }

            GamepadButtons pressed = buttons & ~_prevButtons;
            _prevButtons = buttons;
            if (Has(pressed, GamepadButtons.A)) Emit(InputSource.Polling, "A");
            if (Has(pressed, GamepadButtons.B)) Emit(InputSource.Polling, "B");
            if (Has(pressed, GamepadButtons.LeftShoulder)) Emit(InputSource.Polling, "LB");
            if (Has(pressed, GamepadButtons.RightShoulder)) Emit(InputSource.Polling, "RB");

            DateTime now = DateTime.UtcNow;
            Repeat("UP", up, now);
            Repeat("DOWN", down, now);
            Repeat("LEFT", left, now);
            Repeat("RIGHT", right, now);
        }

        private static bool TryReadMerged(out GamepadReading merged)
        {
            merged = default(GamepadReading);
            IReadOnlyList<Gamepad> pads;
            try
            {
                pads = Gamepad.Gamepads;
            }
            catch
            {
                return false;
            }
            if (pads == null || pads.Count == 0) return false;

            bool any = false;
            foreach (Gamepad pad in pads)
            {
                GamepadReading r;
                try { r = pad.GetCurrentReading(); } catch { continue; }
                if (!any)
                {
                    merged = r;
                    any = true;
                    continue;
                }
                merged.Buttons |= r.Buttons;
                if (Math.Abs(r.LeftThumbstickX) > Math.Abs(merged.LeftThumbstickX)) merged.LeftThumbstickX = r.LeftThumbstickX;
                if (Math.Abs(r.LeftThumbstickY) > Math.Abs(merged.LeftThumbstickY)) merged.LeftThumbstickY = r.LeftThumbstickY;
            }
            return any;
        }

        private void Repeat(string direction, bool held, DateTime now)
        {
            if (!held)
            {
                _repeatAt.Remove(direction);
                return;
            }

            DateTime nextAt;
            if (!_repeatAt.TryGetValue(direction, out nextAt))
            {
                _repeatAt[direction] = now.AddMilliseconds(InitialRepeatMs);
                Emit(InputSource.Polling, direction);
            }
            else if (now >= nextAt)
            {
                _repeatAt[direction] = now.AddMilliseconds(RepeatIntervalMs);
                Emit(InputSource.Polling, direction);
            }
        }

        private static bool Has(GamepadButtons value, GamepadButtons flags)
        {
            return (value & flags) != GamepadButtons.None;
        }

        // ---------------- 去重：第一个送达的来源胜出 ----------------

        private void Emit(InputSource source, string action)
        {
            if (_source == InputSource.None)
            {
                _source = source;
                WidgetLog.Write("gamepad: input source = " + source + " (first action " + action + ")");
                if (source == InputSource.KeyEvents) UpdateTimer();
            }
            else if (_source != source)
            {
                return;
            }

            Action<string> handler = NavigationAction;
            if (handler != null) handler(action);
        }
    }
}
