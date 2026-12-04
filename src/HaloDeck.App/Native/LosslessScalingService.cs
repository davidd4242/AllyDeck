using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using HaloDeck.App.Native.MultiScreen;
using HaloDeck.Core.MultiScreen;
using Microsoft.Win32;

namespace HaloDeck.App.Native;

public sealed record LosslessStatus(
    bool Installed,
    bool Running,
    bool? Scaling,
    string HotkeyText,
    string ProfileSummary,
    bool MultiDisplayMode);

public sealed record LosslessToggleResult(
    bool Ok,
    string Action,
    string? ErrorCode,
    string? Message,
    LosslessStatus Status);

internal sealed class LosslessScalingService
{
    internal const string SteamLaunchUri = "steam://rungameid/993090";
    internal static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Lossless Scaling", "Settings.xml");

    internal sealed record WindowIdentity(nint Handle, uint ProcessId, uint ThreadId, DateTime ProcessStart)
    {
        public static WindowIdentity? Capture(nint hwnd)
        {
            uint thread = GetWindowThreadProcessId(hwnd, out uint pid);
            if (thread == 0 || pid == 0) return null;
            try
            {
                using var process = Process.GetProcessById((int)pid);
                return new(hwnd, pid, thread, process.StartTime);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }
    }

    internal sealed record Observation(uint? ProcessId, nint? Overlay, bool Unknown)
    {
        public bool Running => ProcessId.HasValue;
        public bool? Scaling => Unknown ? null : Overlay.HasValue;
    }

    private const uint InputKeyboard = 1;
    private const uint KeyeventfKeyup = 0x0002;
    private const ushort VkControl = 0x11;
    private const ushort VkMenu = 0x12; // Alt
    private const ushort VkShift = 0x10;
    private const ushort VkLwin = 0x5B;
    private const int SwRestore = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public MOUSEINPUT mi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nuint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public nuint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(nint hwnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out RECT lpRect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(nint hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);

    private readonly object _cacheGate = new();
    private readonly SemaphoreSlim _toggleGate = new(1, 1);
    private string? _cachedExePath;
    private long _exeCheckedAt;
    private (DateTime ModifiedUtc, long Length) _settingsStamp;
    private LosslessConfigResult? _cachedSettings;

    public LosslessStatus GetStatus()
    {
        string? exe = ResolveExePath();
        return BuildStatus(exe, InspectProcesses(exe), ReadSettings());
    }

    private static LosslessStatus BuildStatus(string? exe, Observation observation, LosslessConfigResult config)
        => new(exe is not null, observation.Running, observation.Scaling,
            config.Settings?.Hotkey.DisplayText ?? "", config.Settings?.ProfileSummary ?? "",
            config.Settings?.MultiDisplayMode ?? false);

    public async Task<LosslessToggleResult> ToggleAsync(
        long? targetHwnd, bool ensureStart, MultiScreenService multiScreen, Dispatcher dispatcher,
        CancellationToken ct = default, WindowIdentity? requiredTarget = null, string? displayId = null)
    {
        await _toggleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string? exe = ResolveExePath();
            var observation = InspectProcesses(exe);
            var config = ReadSettings();
            LosslessToggleResult Fail(string code, string message)
                => new(false, "none", code, message, BuildStatus(exe, observation, config));

            if (exe is null) return Fail("NotInstalled", "未检测到 Lossless Scaling（Steam）");
            if (observation.Scaling is null)
                return Fail("ScalingStateUnknown", "无法确认当前 Lossless 缩放状态");
            if (ensureStart && observation.Scaling == true)
                return Fail("ScalingTargetUnverified", "已有 Lossless 缩放，无法确认它属于此窗口");

            long hwnd = targetHwnd ?? multiScreen.GetForeground().Window?.Handle ?? 0;
            var target = requiredTarget ?? WindowIdentity.Capture((nint)hwnd);
            if (target is null || target.Handle != (nint)hwnd || target.ProcessId == observation.ProcessId)
                return Fail("WindowGone", "找不到可缩放的目标窗口");

            bool launched = false;
            if (!observation.Running)
            {
                try
                {
                    await dispatcher.InvokeAsync(LaunchViaSteam, DispatcherPriority.Normal, ct).Task.ConfigureAwait(false);
                    launched = true;
                }
                catch (Exception) when (!ct.IsCancellationRequested)
                {
                    return Fail("LaunchFailed", "无法通过 Steam 启动 Lossless Scaling");
                }

                long deadline = Environment.TickCount64 + 6000;
                do
                {
                    await Task.Delay(200, ct).ConfigureAwait(false);
                    observation = InspectProcesses(exe);
                } while (!observation.Running && Environment.TickCount64 < deadline);

                if (!observation.Running)
                    return Fail("LaunchTimeout", "等待 Lossless Scaling 启动超时");
                await Task.Delay(600, ct).ConfigureAwait(false);
            }

            for (int attempt = 0; attempt < 3; attempt++)
            {
                config = ReadSettings(useCache: false);
                if (config.Settings is not null || attempt == 2) break;
                await Task.Delay(120, ct).ConfigureAwait(false);
            }

            if (config.Settings is null)
                return config.Error switch
                {
                    LosslessConfigError.Missing => Fail("ConfigMissing", "未找到 Lossless Settings.xml，请先在 Lossless 中保存快捷键"),
                    LosslessConfigError.UnsupportedHotkey => Fail("UnsupportedHotkey", "无法识别 Lossless 配置中的快捷键"),
                    _ => Fail("ConfigUnreadable", "暂时无法读取完整的 Lossless 配置")
                };

            if (!IsWindow(target.Handle) || WindowIdentity.Capture(target.Handle) != target)
                return Fail("WindowGone", "目标窗口已关闭或已被替换");
            if (displayId is not null && !multiScreen.IsWindowOnDisplay(hwnd, displayId))
                return Fail("TargetDisplayChanged", "目标窗口已离开所选屏幕");

            if (IsIconic(target.Handle))
            {
                if (!ShowWindowAsync(target.Handle, SwRestore))
                    return Fail("FocusFailed", "无法还原目标窗口");
                await Task.Delay(100, ct).ConfigureAwait(false);
            }
            if (Win32Interop.GetForegroundWindow() != target.Handle)
            {
                bool requested = SetForegroundWindow(target.Handle);
                if (!requested && Win32Interop.GetForegroundWindow() != target.Handle)
                    return Fail("FocusFailed", "无法切回目标窗口，请先激活目标程序");
                await Task.Delay(100, ct).ConfigureAwait(false);
            }

            var before = InspectProcesses(exe);
            observation = before;
            if (!before.Running || before.Scaling is null)
                return Fail("ScalingStateUnknown", "发送快捷键前无法确认 Lossless 状态");
            bool stopping = before.Scaling == true;
            if (ensureStart && stopping)
                return Fail("ScalingTargetUnverified", "已有 Lossless 缩放，无法确认它属于此窗口");

            if (WindowIdentity.Capture(target.Handle) != target)
                return Fail("WindowGone", "目标窗口已关闭或已被替换");
            nint monitor = MonitorFromWindow(target.Handle, 0);
            if (monitor == 0 || (displayId is not null && !multiScreen.IsWindowOnDisplay(hwnd, displayId)))
                return Fail("TargetDisplayChanged", "无法确认目标窗口仍在所选屏幕");
            if (Win32Interop.GetForegroundWindow() != target.Handle)
                return Fail("FocusFailed", "目标窗口未取得前台焦点");
            if (Win32Interop.QueryProcessElevation(before.ProcessId!.Value) == true && !Win32Interop.IsCurrentProcessElevated())
                return Fail("InputFailed", "Lossless Scaling 的权限高于当前进程，无法确认快捷键注入");

            ct.ThrowIfCancellationRequested();
            if (Win32Interop.GetForegroundWindow() != target.Handle)
                return Fail("FocusFailed", "目标窗口已失去前台焦点");
            string? inputError = SendHotkey(config.Settings.Hotkey);
            if (inputError == "InputBusy")
                return Fail(inputError, "请松开快捷键涉及的按键后重试");
            if (inputError is not null)
                return Fail(inputError, "Windows 未接受完整的 Lossless 快捷键");

            long confirmUntil = Environment.TickCount64 + 4500;
            do
            {
                await Task.Delay(150, ct).ConfigureAwait(false);
                observation = InspectProcesses(exe);
                if (!stopping && WindowIdentity.Capture(target.Handle) != target)
                    return Fail("WindowGone", "等待缩放确认时目标窗口已关闭");
                if (!stopping && MonitorFromWindow(target.Handle, 0) != monitor)
                    return Fail("TargetDisplayChanged", "等待缩放确认时目标窗口已离开所选屏幕");
                nint foreground = Win32Interop.GetForegroundWindow();
                nint overlayMonitor = observation.Overlay is nint overlay ? MonitorFromWindow(overlay, 0) : 0;
                if (ConfirmsTransition(before, observation, target.Handle, foreground, monitor, overlayMonitor))
                {
                    string action = stopping ? "stopped" : launched ? "launched_and_started" : "started";
                    return new(true, action, null, null, BuildStatus(exe, observation, config));
                }

                if (!stopping && foreground != target.Handle && foreground != observation.Overlay)
                    return Fail("FocusFailed", "确认缩放前目标窗口已失去前台焦点");
            } while (Environment.TickCount64 < confirmUntil);

            return Fail("ScalingNotConfirmed", "已发送快捷键，但未确认 Lossless 缩放状态变化");
        }
        finally
        {
            _toggleGate.Release();
        }
    }

    internal static bool ConfirmsTransition(
        Observation before, Observation after, nint target, nint foreground, nint targetMonitor, nint overlayMonitor)
    {
        if (!before.Running || !after.Running || before.ProcessId != after.ProcessId) return false;
        if (before.Scaling == true) return after.Scaling == false;
        return before.Scaling == false && after.Scaling == true && targetMonitor != 0 && targetMonitor == overlayMonitor
            && (foreground == target || foreground == after.Overlay);
    }

    private static void LaunchViaSteam()
    {
        if (!Win32Interop.IsCurrentProcessElevated())
        {
            using var process = Process.Start(new ProcessStartInfo(SteamLaunchUri) { UseShellExecute = true });
            return;
        }

        // 通过已运行的非提权 Explorer 桌面执行协议，避免以提权令牌派发用户的 URL 处理器。
        nint shell = GetShellWindow();
        GetWindowThreadProcessId(shell, out uint pid);
        if (shell == 0 || Win32Interop.QueryProcessElevation(pid) != false)
            throw new InvalidOperationException("普通权限的桌面 Shell 不可用");

        var shellWindowsType = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), throwOnError: true)!;
        dynamic windows = Activator.CreateInstance(shellWindowsType)!;
        object location = 0, root = Type.Missing;
        int desktopHwnd;
        dynamic desktop = windows.FindWindowSW(ref location, ref root, 8, out desktopHwnd, 1);
        GetWindowThreadProcessId((nint)desktopHwnd, out uint desktopPid);
        if (desktopPid != pid) throw new InvalidOperationException("无法确认桌面 Shell 身份");
        desktop.Document.Application.ShellExecute(SteamLaunchUri, "", "", "open", 1);
    }

    internal string? ResolveExePath()
    {
        long now = Environment.TickCount64;
        lock (_cacheGate)
        {
            if (_exeCheckedAt != 0 && now - _exeCheckedAt < 30_000)
            {
                if (_cachedExePath is null || File.Exists(_cachedExePath)) return _cachedExePath;
            }
        }

        string? found = FindViaSteam();
        lock (_cacheGate)
        {
            _cachedExePath = found;
            _exeCheckedAt = now;
        }
        return found;
    }

    private static string? FindViaSteam()
    {
        string? steamPath = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            steamPath = key?.GetValue("SteamPath") as string;
        }
        catch { }

        if (string.IsNullOrWhiteSpace(steamPath)) return null;

        var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { steamPath.Replace('/', '\\') };
        string vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            try
            {
                foreach (string line in File.ReadLines(vdf))
                {
                    var m = Regex.Match(line, "\"path\"\\s+\"(.+?)\"");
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
                string inst = mInst.Success ? mInst.Groups[1].Value : "Lossless Scaling";
                if (!Path.IsPathFullyQualified(lib) || inst is "." or ".." || inst.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    continue;
                string exe = Path.GetFullPath(Path.Combine(lib, "steamapps", "common", inst, "LosslessScaling.exe"));
                if (File.Exists(exe)) return exe;
            }
            catch { }
        }
        return null;
    }

    private LosslessConfigResult ReadSettings(bool useCache = true)
    {
        try
        {
            var info = new FileInfo(SettingsPath);
            var stamp = (info.LastWriteTimeUtc, info.Length);
            lock (_cacheGate)
            {
                if (useCache && stamp == _settingsStamp && _cachedSettings is not null)
                    return _cachedSettings;
            }

            using var stream = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var parsed = LosslessConfigParser.ParseSettingsXml(reader.ReadToEnd());
            info.Refresh();
            if (!info.Exists || stamp != (info.LastWriteTimeUtc, info.Length))
                parsed = new(null, LosslessConfigError.Unreadable);
            lock (_cacheGate)
            {
                _cachedSettings = parsed.Settings is not null ? parsed : null;
                _settingsStamp = stamp;
            }
            return parsed;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            lock (_cacheGate) _cachedSettings = null;
            return new(null, LosslessConfigError.Missing);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lock (_cacheGate) _cachedSettings = null;
            return new(null, LosslessConfigError.Unreadable);
        }
    }

    internal static Observation InspectProcesses(string? expectedExe)
    {
        if (expectedExe is null) return new(null, null, false);
        using var self = Process.GetCurrentProcess();
        int session = self.SessionId;
        uint? pid = null;
        bool uncertain = false;
        foreach (var p in Process.GetProcessesByName("LosslessScaling"))
        {
            using (p)
            {
                try
                {
                    if (p.SessionId != session) continue;
                    var path = Win32Interop.QueryProcessPath((uint)p.Id);
                    if (path is null) uncertain = true;
                    if (!string.Equals(expectedExe, path, StringComparison.OrdinalIgnoreCase)) continue;
                    if (pid.HasValue) uncertain = true;
                    pid = (uint)p.Id;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    uncertain = true;
                }
            }
        }

        if (!pid.HasValue) return new(null, null, uncertain);

        nint? overlay = null;
        bool ambiguousWindow = false;
        EnumWindowsProc proc = (hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint wp);
            if (wp != pid.Value || !IsWindowVisible(hwnd) || !GetWindowRect(hwnd, out var rc)) return true;
            var cls = new StringBuilder(256);
            _ = GetClassName(hwnd, cls, cls.Capacity);
            bool? scaling = LosslessConfigParser.ClassifyScalingWindow(
                cls.ToString(), GetWindowTextLength(hwnd) > 0, true, rc.Right - rc.Left, rc.Bottom - rc.Top);
            if (scaling == true)
            {
                if (overlay.HasValue) uncertain = true;
                overlay = hwnd;
            }
            else if (scaling is null)
            {
                ambiguousWindow = true;
            }
            return true;
        };
        if (!EnumWindows(proc, 0)) uncertain = true;
        return new(pid, overlay, uncertain || (!overlay.HasValue && ambiguousWindow));
    }

    private static string? SendHotkey(LosslessHotkey hk)
    {
        var down = new List<ushort>(5);
        if (hk.Ctrl) down.Add(VkControl);
        if (hk.Alt) down.Add(VkMenu);
        if (hk.Shift) down.Add(VkShift);
        if (hk.Win) down.Add(VkLwin);
        down.Add(hk.VirtualKey);
        if (down.Any(vk => (Win32Interop.GetAsyncKeyState(vk) & 0x8000) != 0)) return "InputBusy";

        var inputs = down.Select(vk => MakeKey(vk, false))
            .Concat(down.AsEnumerable().Reverse().Select(vk => MakeKey(vk, true))).ToArray();
        int size = Marshal.SizeOf<INPUT>();
        uint inserted = SendInput((uint)inputs.Length, inputs, size);
        if (inserted == inputs.Length) return null;
        // 尽力释放此调用已按下但尚未释放的键。
        int pressed = Math.Min((int)inserted, inputs.Length - (int)inserted);
        if (pressed > 0)
        {
            var release = down.Take(pressed).Reverse().Select(vk => MakeKey(vk, true)).ToArray();
            _ = SendInput((uint)release.Length, release, size);
        }
        return "InputFailed";
    }

    private static INPUT MakeKey(ushort vk, bool keyUp) => new()
    {
        type = InputKeyboard,
        u = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                dwFlags = keyUp ? KeyeventfKeyup : 0
            }
        }
    };
}
