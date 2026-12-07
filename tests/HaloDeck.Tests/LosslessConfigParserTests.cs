using HaloDeck.Core.MultiScreen;
using Xunit;

namespace HaloDeck.Tests;

public sealed class LosslessConfigParserTests
{
    [Fact]
    public void Parses_real_lossless_settings_xml_and_profile_summary()
    {
        const string xml = """
            <Settings>
              <Hotkey>S</Hotkey>
              <HotkeyModifierKeys>Alt Control</HotkeyModifierKeys>
              <StartAsAdmin>false</StartAsAdmin>
              <GameProfiles>
                <Profile>
                  <Title>預設</Title>
                  <ScalingType>Off</ScalingType>
                  <FrameGeneration>LSFG3</FrameGeneration>
                  <LSFG3Mode1>FIXED</LSFG3Mode1>
                  <LSFG3Multiplier>2</LSFG3Multiplier>
                  <LSFG3Target>120</LSFG3Target>
                  <MultiDisplayMode>true</MultiDisplayMode>
                </Profile>
              </GameProfiles>
            </Settings>
            """;

        var result = LosslessConfigParser.ParseSettingsXml(xml);
        Assert.Equal(LosslessConfigError.None, result.Error);
        var info = Assert.IsType<LosslessSettingsInfo>(result.Settings);

        Assert.True(info.Hotkey.Ctrl);
        Assert.True(info.Hotkey.Alt);
        Assert.False(info.Hotkey.Shift);
        Assert.False(info.Hotkey.Win);
        Assert.Equal((ushort)'S', info.Hotkey.VirtualKey);
        Assert.Equal("Ctrl+Alt+S", info.Hotkey.DisplayText);
        Assert.Equal("LSFG3 · 2x", info.ProfileSummary);
        Assert.True(info.MultiDisplayMode);
        Assert.False(info.StartAsAdmin);
    }

    [Fact]
    public void Parses_adaptive_lsfg3_with_upscaling_summary()
    {
        const string xml = """
            <Settings>
              <Hotkey>F9</Hotkey>
              <HotkeyModifierKeys>Shift Control</HotkeyModifierKeys>
              <StartAsAdmin>true</StartAsAdmin>
              <GameProfiles>
                <Profile>
                  <ScalingType>LS1</ScalingType>
                  <FrameGeneration>LSFG3</FrameGeneration>
                  <LSFG3Mode1>ADAPTIVE</LSFG3Mode1>
                  <LSFG3Target>120</LSFG3Target>
                  <MultiDisplayMode>false</MultiDisplayMode>
                </Profile>
              </GameProfiles>
            </Settings>
            """;

        var result = LosslessConfigParser.ParseSettingsXml(xml);
        Assert.Equal(LosslessConfigError.None, result.Error);
        var info = Assert.IsType<LosslessSettingsInfo>(result.Settings);

        Assert.True(info.Hotkey.Ctrl);
        Assert.True(info.Hotkey.Shift);
        Assert.False(info.Hotkey.Alt);
        Assert.Equal((ushort)0x78, info.Hotkey.VirtualKey);
        Assert.Equal("Ctrl+Shift+F9", info.Hotkey.DisplayText);
        Assert.Equal("LS1 + LSFG3 · 120FPS", info.ProfileSummary);
        Assert.True(info.StartAsAdmin);
        Assert.False(info.MultiDisplayMode);
    }

    [Theory]
    [InlineData("<broken", LosslessConfigError.Unreadable)]
    [InlineData("", LosslessConfigError.Unreadable)]
    [InlineData("<Settings><Hotkey>S</Hotkey></Settings>", LosslessConfigError.UnsupportedHotkey)]
    [InlineData("<Settings><Hotkey>S</Hotkey><HotkeyModifierKeys>Control Mystery</HotkeyModifierKeys></Settings>",
        LosslessConfigError.UnsupportedHotkey)]
    [InlineData("<Settings><Hotkey>Unknown</Hotkey><HotkeyModifierKeys>Alt Control</HotkeyModifierKeys></Settings>",
        LosslessConfigError.UnsupportedHotkey)]
    [InlineData("<Settings><Hotkey>S</Hotkey><Hotkey>S</Hotkey><HotkeyModifierKeys>Alt</HotkeyModifierKeys></Settings>",
        LosslessConfigError.UnsupportedHotkey)]
    [InlineData("<!DOCTYPE Settings [<!ENTITY x 'S'>]><Settings><Hotkey>&x;</Hotkey></Settings>",
        LosslessConfigError.Unreadable)]
    public void Invalid_config_has_no_injectable_hotkey(string xml, LosslessConfigError error)
    {
        var result = LosslessConfigParser.ParseSettingsXml(xml);
        Assert.Equal(error, result.Error);
        Assert.Null(result.Settings);
    }

    [Fact]
    public void Requires_explicit_none_for_a_modifierless_hotkey()
    {
        Assert.Null(LosslessConfigParser.ParseHotkey("F9", ""));
        Assert.Equal("F9", LosslessConfigParser.ParseHotkey("F9", "None")?.DisplayText);
    }

    [Theory]
    [InlineData("LosslessScaling", false, true, 1920, 1080, true)]
    [InlineData("LosslessScaling", true, true, 1920, 1080, false)]
    [InlineData("WinUIDesktopWin32WindowClass", true, true, 814, 640, false)]
    [InlineData("SomeOverlayClass", false, true, 1920, 1080, null)]
    [InlineData("LosslessScaling", false, false, 1920, 1080, false)]
    [InlineData("SomeOverlayClass", false, true, 50, 50, false)]
    public void Unrecognized_titleless_windows_are_not_confirmed_as_scaling(
        string className, bool hasTitle, bool visible, int width, int height, bool? expected)
    {
        Assert.Equal(expected, LosslessConfigParser.ClassifyScalingWindow(className, hasTitle, visible, width, height));
    }
}
