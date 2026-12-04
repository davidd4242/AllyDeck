using System.Xml.Linq;

namespace HaloDeck.Core.MultiScreen;

/// <summary>解析后的 Lossless Scaling 全局快捷键。</summary>
public sealed record LosslessHotkey(
    bool Ctrl,
    bool Alt,
    bool Shift,
    bool Win,
    ushort VirtualKey,
    string DisplayText)
{
    public static LosslessHotkey Default { get; } = new(true, true, false, false, 0x53, "Ctrl+Alt+S");
}

/// <summary>从 %LOCALAPPDATA%\Lossless Scaling\Settings.xml 只读解析出的摘要。</summary>
public sealed record LosslessSettingsInfo(
    LosslessHotkey Hotkey,
    string ProfileSummary,
    bool MultiDisplayMode,
    bool StartAsAdmin);

/// <summary>Lossless Scaling Settings.xml 与窗口状态的纯逻辑解析（可单元测试，不依赖 Win32）。</summary>
public static class LosslessConfigParser
{
    public static LosslessSettingsInfo DefaultSettings { get; } = new(
        LosslessHotkey.Default,
        "",
        false,
        false);

    public static LosslessSettingsInfo ParseSettingsXml(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) return DefaultSettings;
        try
        {
            var doc = XDocument.Parse(xml);
            var root = doc.Root;
            if (root is null) return DefaultSettings;

            string? key = root.Element("Hotkey")?.Value;
            string? mods = root.Element("HotkeyModifierKeys")?.Value;
            bool admin = ParseBool(root.Element("StartAsAdmin")?.Value);

            var hotkey = ParseHotkey(key, mods);
            var profile = root.Element("GameProfiles")?.Element("Profile");
            bool multiDisplay = ParseBool(profile?.Element("MultiDisplayMode")?.Value);
            string summary = BuildProfileSummary(profile);

            return new LosslessSettingsInfo(hotkey, summary, multiDisplay, admin);
        }
        catch
        {
            return DefaultSettings;
        }
    }

    public static LosslessHotkey ParseHotkey(string? keyRaw, string? modifiersRaw)
    {
        string key = (keyRaw ?? "").Trim();
        if (!TryParseVirtualKey(key, out ushort vk, out string keyLabel))
        {
            return LosslessHotkey.Default;
        }

        bool ctrl = false, alt = false, shift = false, win = false;
        string mods = (modifiersRaw ?? "").Trim();
        if (!string.IsNullOrEmpty(mods))
        {
            foreach (string rawToken in mods.Split([' ', ',', '+', '|', ';'], StringSplitOptions.RemoveEmptyEntries))
            {
                string t = rawToken.Trim().ToLowerInvariant();
                if (t is "control" or "ctrl") ctrl = true;
                else if (t is "alt" or "menu") alt = true;
                else if (t is "shift") shift = true;
                else if (t is "win" or "windows" or "lwin" or "rwin") win = true;
            }
        }

        var parts = new List<string>(5);
        if (ctrl) parts.Add("Ctrl");
        if (alt) parts.Add("Alt");
        if (shift) parts.Add("Shift");
        if (win) parts.Add("Win");
        parts.Add(keyLabel);
        return new LosslessHotkey(ctrl, alt, shift, win, vk, string.Join("+", parts));
    }

    public static bool TryParseVirtualKey(string key, out ushort vk, out string label)
    {
        vk = 0;
        label = "";
        if (string.IsNullOrWhiteSpace(key)) return false;

        string k = key.Trim().ToUpperInvariant();
        if (k.Length == 1 && k[0] >= 'A' && k[0] <= 'Z')
        {
            vk = k[0];
            label = k;
            return true;
        }
        if (k.Length == 1 && k[0] >= '0' && k[0] <= '9')
        {
            vk = k[0];
            label = k;
            return true;
        }
        if (k.Length == 2 && k[0] == 'D' && k[1] >= '0' && k[1] <= '9')
        {
            vk = k[1];
            label = k[1].ToString();
            return true;
        }
        if (k.StartsWith('F') && int.TryParse(k[1..], out int fn) && fn >= 1 && fn <= 24)
        {
            vk = (ushort)(0x6F + fn);
            label = $"F{fn}";
            return true;
        }

        (vk, label) = k switch
        {
            "INSERT" => ((ushort)0x2D, "Insert"),
            "DELETE" => ((ushort)0x2E, "Delete"),
            "HOME" => ((ushort)0x24, "Home"),
            "END" => ((ushort)0x23, "End"),
            "PRIOR" or "PAGEUP" => ((ushort)0x21, "PageUp"),
            "NEXT" or "PAGEDOWN" => ((ushort)0x22, "PageDown"),
            "SPACE" => ((ushort)0x20, "Space"),
            "OEMTILDE" or "OEM3" => ((ushort)0xC0, "`"),
            _ => ((ushort)0, "")
        };
        return vk != 0;
    }

    /// <summary>
    /// 判断 Lossless Scaling 进程的顶层窗口是否为正在缩放的叠加层窗口（而非主设置界面）。
    /// </summary>
    public static bool IsScalingOverlayWindow(string? className, string? title, bool isVisible, int width, int height)
    {
        if (!isVisible) return false;
        if (width < 200 || height < 200) return false;
        string cls = (className ?? "").Trim();
        string t = (title ?? "").Trim();

        if (cls.Equals("LosslessScaling", StringComparison.OrdinalIgnoreCase)) return true;
        if (t.Equals("Lossless Scaling", StringComparison.OrdinalIgnoreCase)) return false;
        if (cls.Contains("WinUIDesktopWin32WindowClass", StringComparison.OrdinalIgnoreCase)) return false;
        if (cls.Contains("HwndWrapper", StringComparison.OrdinalIgnoreCase) && t.Contains("Lossless", StringComparison.OrdinalIgnoreCase)) return false;
        if (cls.Contains("Tooltip", StringComparison.OrdinalIgnoreCase) || cls.Contains("Popup", StringComparison.OrdinalIgnoreCase)) return false;

        return string.IsNullOrEmpty(t);
    }

    private static string BuildProfileSummary(XElement? profile)
    {
        if (profile is null) return "";
        var parts = new List<string>(2);

        string scaling = (profile.Element("ScalingType")?.Value ?? "").Trim();
        if (!string.IsNullOrEmpty(scaling) && !scaling.Equals("Off", StringComparison.OrdinalIgnoreCase))
        {
            parts.Add(scaling);
        }

        string fg = (profile.Element("FrameGeneration")?.Value ?? "").Trim();
        if (!string.IsNullOrEmpty(fg) && !fg.Equals("Off", StringComparison.OrdinalIgnoreCase))
        {
            if (fg.Equals("LSFG3", StringComparison.OrdinalIgnoreCase))
            {
                string mode = (profile.Element("LSFG3Mode1")?.Value ?? "FIXED").Trim();
                if (mode.Equals("ADAPTIVE", StringComparison.OrdinalIgnoreCase))
                {
                    string target = (profile.Element("LSFG3Target")?.Value ?? "").Trim();
                    parts.Add(string.IsNullOrEmpty(target) ? "LSFG3 自适应" : $"LSFG3 · {target}FPS");
                }
                else
                {
                    string mult = (profile.Element("LSFG3Multiplier")?.Value ?? "2").Trim();
                    parts.Add($"LSFG3 · {mult}x");
                }
            }
            else if (fg.Equals("LSFG2", StringComparison.OrdinalIgnoreCase))
            {
                string mode = (profile.Element("LSFG2Mode")?.Value ?? "X2").Trim();
                parts.Add($"LSFG2 · {mode}");
            }
            else
            {
                parts.Add(fg);
            }
        }

        return string.Join(" + ", parts);
    }

    private static bool ParseBool(string? value)
        => bool.TryParse((value ?? "").Trim(), out bool b) && b;
}
