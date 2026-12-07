using System.Xml;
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
}

/// <summary>从 Lossless Scaling Settings.xml 只读解析出的摘要。</summary>
public sealed record LosslessSettingsInfo(
    LosslessHotkey Hotkey,
    string ProfileSummary,
    bool MultiDisplayMode,
    bool StartAsAdmin);

public enum LosslessConfigError { None, Missing, Unreadable, UnsupportedHotkey }

public sealed record LosslessConfigResult(LosslessSettingsInfo? Settings, LosslessConfigError Error);

public static class LosslessConfigParser
{
    public static LosslessConfigResult ParseSettingsXml(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) return new(null, LosslessConfigError.Unreadable);
        try
        {
            using var content = new StringReader(xml);
            using var reader = XmlReader.Create(content, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            var root = XDocument.Load(reader).Root;
            if (root is null || root.Name != "Settings")
                return new(null, LosslessConfigError.Unreadable);

            var hotkey = ReadHotkey(root);
            if (hotkey is null) return new(null, LosslessConfigError.UnsupportedHotkey);

            var profile = root.Element("GameProfiles")?.Element("Profile");
            return new(new LosslessSettingsInfo(hotkey, BuildProfileSummary(profile),
                ParseBool(profile?.Element("MultiDisplayMode")?.Value),
                ParseBool(root.Element("StartAsAdmin")?.Value)), LosslessConfigError.None);
        }
        catch (XmlException)
        {
            return new(null, LosslessConfigError.Unreadable);
        }
    }

    public static LosslessHotkey? ReadHotkey(XElement root)
    {
        if (root.Name != "Settings") return null;
        var keys = root.Elements("Hotkey").Take(2).ToArray();
        var modifiers = root.Elements("HotkeyModifierKeys").Take(2).ToArray();
        return keys.Length == 1 && modifiers.Length == 1 && !keys[0].HasElements && !modifiers[0].HasElements
            ? ParseHotkey(keys[0].Value, modifiers[0].Value)
            : null;
    }

    public static LosslessHotkey? ParseHotkey(string? keyRaw, string? modifiersRaw)
    {
        if (!TryParseVirtualKey(keyRaw ?? "", out ushort vk, out string keyLabel)) return null;

        bool ctrl = false, alt = false, shift = false, win = false;
        string mods = (modifiersRaw ?? "").Trim();
        var tokens = mods.Split([' ', ',', '+', '|', ';'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return null;
        if (!mods.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            foreach (string rawToken in tokens)
            {
                switch (rawToken.ToLowerInvariant())
                {
                    case "control" or "ctrl": ctrl = true; break;
                    case "alt" or "menu": alt = true; break;
                    case "shift": shift = true; break;
                    case "win" or "windows" or "lwin" or "rwin": win = true; break;
                    default: return null;
                }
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

    // null 表示窗口可能是未识别的缩放层。
    public static bool? ClassifyScalingWindow(string? className, bool hasTitle, bool isVisible, int width, int height)
    {
        if (!isVisible || width < 200 || height < 200) return false;
        string cls = className ?? "";
        if (!hasTitle && cls.Equals("LosslessScaling", StringComparison.OrdinalIgnoreCase)) return true;
        if (hasTitle || cls.Equals("WinUIDesktopWin32WindowClass", StringComparison.OrdinalIgnoreCase)) return false;
        return null;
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
