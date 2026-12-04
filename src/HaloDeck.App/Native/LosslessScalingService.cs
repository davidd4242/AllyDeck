using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using HaloDeck.App.Native.MultiScreen;
using HaloDeck.Core.MultiScreen;
using Microsoft.Win32;

namespace HaloDeck.App.Native;

public sealed record LosslessStatus(
    bool Installed,
    string? ExePath,
    bool Running,
    bool Scaling,
    string HotkeyText,
    string ProfileSummary,
    bool MultiDisplayMode,
    bool StartAsAdmin);

public sealed record LosslessToggleResult(
    bool Ok,
    string Action,
    string? ErrorCode,
    string? Message,
    LosslessStatus Status);

/// <summary>
/// Lossless Scaling 集成服务：检测安装与运行状态、只读 Settings.xml 快捷键与档位摘要、
/// 按需后台启动 LosslessScaling.exe，并在切回真实前景窗口后通过 SendInput 触发快捷键。
/// </summary>
internal sealed class LosslessScalingService
{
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
    private static extern bool ShowWindow(nint hwnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out RECT lpRect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint hwnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    private readonly object _cacheGate = new();
    private readonly SemaphoreSlim _toggleGate = new(1, 1);
    private string? _cachedExePath;
    private long _exeCheckedAt;
    private DateTime _settingsMtimeUtc;
    private LosslessSettingsInfo _cachedSettings = LosslessConfigParser.DefaultSettings;

    public LosslessStatus GetStatus()
    {
        string? exe = ResolveExePath();
        var settings = ReadSettings();
        var (running, scaling) = InspectProcesses();
        return new LosslessStatus(
            Installed: !string.IsNullOrEmpty(exe),
            ExePath: exe,
            Running: running,
            Scaling: scaling,
            HotkeyText: settings.Hotkey.DisplayText,
            ProfileSummary: settings.ProfileSummary,
            MultiDisplayMode: settings.MultiDisplayMode,
            StartAsAdmin: settings.StartAsAdmin);
    }

    public async Task<LosslessToggleResult> ToggleAsync(
        long? targetHwnd,
        bool ensureStart,
        MultiScreenService multiScreen,
        CancellationToken ct = default)
    {
        await _toggleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var before = GetStatus();
            if (!before.Installed || string.IsNullOrEmpty(before.ExePath))
            {
                return new LosslessToggleResult(false, "none", "NotInstalled", "未检测到 Lossless Scaling（Steam）", before);
            }

            // 已经处于缩放中且调用方要求“确保开启”时直接成功返回，避免误关。
            if (ensureStart && before.Scaling)
            {
                return new LosslessToggleResult(true, "already_running", null, null, before);
            }

            bool launched = false;
            if (!before.Running)
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = before.ExePath,
                        WorkingDirectory = Path.GetDirectoryName(before.ExePath) ?? "",
                        UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Minimized
                    });
                    launched = true;
                }
                catch (Exception ex)
                {
                    return new LosslessToggleResult(false, "launch_failed", "LaunchFailed", $"启动 Lossless Scaling 失败：{ex.Message}", GetStatus());
                }

                // 等待进程出现并初始化全局热键
                var deadline = Environment.TickCount64 + 6000;
                while (Environment.TickCount64 < deadline && !ct.IsCancellationRequested)
                {
                    await Task.Delay(250, ct).ConfigureAwait(false);
                    var (runNow, _) = InspectProcesses();
                    if (runNow) break;
                }
                await Task.Delay(600, ct).ConfigureAwait(false);
            }

            // 解析要缩放的真实前景窗口：优先使用指定窗口，否则回退到多屏内核记录的真实程序
            nint focusHwnd = 0;
            if (targetHwnd.HasValue && targetHwnd.Value != 0 && IsWindow((nint)targetHwnd.Value))
            {
                focusHwnd = (nint)targetHwnd.Value;
            }
            else if (!before.Scaling)
            {
                try
                {
                    var fg = multiScreen.GetForeground();
                    if (fg.Window is not null && fg.Window.Handle != 0 && IsWindow((nint)fg.Window.Handle))
                    {
                        focusHwnd = (nint)fg.Window.Handle;
                    }
                }
                catch { }
            }

            if (focusHwnd != 0)
            {
                if (IsIconic(focusHwnd)) ShowWindow(focusHwnd, SwRestore);
                SetForegroundWindow(focusHwnd);
                await Task.Delay(350, ct).ConfigureAwait(false);
            }
            else
            {
                await Task.Delay(200, ct).ConfigureAwait(false);
            }

            var settings = ReadSettings();
            SendHotkey(settings.Hotkey);
            await Task.Delay(350, ct).ConfigureAwait(false);

            var after = GetStatus();
            string action = before.Scaling ? "stopped" : (launched ? "launched_and_started" : "started");
            return new LosslessToggleResult(true, action, null, null, after);
        }
        finally
        {
            _toggleGate.Release();
        }
    }

    private string? ResolveExePath()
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
                string exe = Path.Combine(lib, "steamapps", "common", inst, "LosslessScaling.exe");
                if (File.Exists(exe)) return exe;
            }
            catch { }
        }
        return null;
    }

    private LosslessSettingsInfo ReadSettings()
    {
        string path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Lossless Scaling",
            "Settings.xml");
        if (!File.Exists(path)) return LosslessConfigParser.DefaultSettings;
        try
        {
            DateTime mtime = File.GetLastWriteTimeUtc(path);
            lock (_cacheGate)
            {
                if (mtime == _settingsMtimeUtc) return _cachedSettings;
            }
            string xml = File.ReadAllText(path, Encoding.UTF8);
            var parsed = LosslessConfigParser.ParseSettingsXml(xml);
            lock (_cacheGate)
            {
                _settingsMtimeUtc = mtime;
                _cachedSettings = parsed;
            }
            return parsed;
        }
        catch
        {
            return LosslessConfigParser.DefaultSettings;
        }
    }

    private static (bool Running, bool Scaling) InspectProcesses()
    {
        var pids = new HashSet<uint>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.ProcessName.Equals("LosslessScaling", StringComparison.OrdinalIgnoreCase)
                    || p.ProcessName.StartsWith("Lossless", StringComparison.OrdinalIgnoreCase))
                {
                    pids.Add((uint)p.Id);
                }
            }
            catch { }
            finally
            {
                p.Dispose();
            }
        }

        if (pids.Count == 0) return (false, false);

        bool scaling = false;
        EnumWindowsProc proc = (hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint wp);
            if (!pids.Contains(wp)) return true;
            if (!IsWindowVisible(hwnd)) return true;
            if (!GetWindowRect(hwnd, out var rc)) return true;
            var cls = new StringBuilder(256);
            var title = new StringBuilder(256);
            _ = GetClassName(hwnd, cls, cls.Capacity);
            _ = GetWindowText(hwnd, title, title.Capacity);
            if (LosslessConfigParser.IsScalingOverlayWindow(
                cls.ToString(), title.ToString(), true, rc.Right - rc.Left, rc.Bottom - rc.Top))
            {
                scaling = true;
                return false;
            }
            return true;
        };
        EnumWindows(proc, 0);
        GC.KeepAlive(proc);
        return (true, scaling);
    }

    private static void SendHotkey(LosslessHotkey hk)
    {
        var down = new List<ushort>(5);
        if (hk.Ctrl) down.Add(VkControl);
        if (hk.Alt) down.Add(VkMenu);
        if (hk.Shift) down.Add(VkShift);
        if (hk.Win) down.Add(VkLwin);
        down.Add(hk.VirtualKey);

        var inputsDown = down.Select(vk => MakeKey(vk, false)).ToArray();
        _ = SendInput((uint)inputsDown.Length, inputsDown, Marshal.SizeOf<INPUT>());

        Thread.Sleep(45);

        down.Reverse();
        var inputsUp = down.Select(vk => MakeKey(vk, true)).ToArray();
        _ = SendInput((uint)inputsUp.Length, inputsUp, Marshal.SizeOf<INPUT>());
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
