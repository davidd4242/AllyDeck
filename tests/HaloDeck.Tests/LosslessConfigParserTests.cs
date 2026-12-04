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

        var info = LosslessConfigParser.ParseSettingsXml(xml);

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

        var info = LosslessConfigParser.ParseSettingsXml(xml);

        Assert.True(info.Hotkey.Ctrl);
        Assert.True(info.Hotkey.Shift);
        Assert.False(info.Hotkey.Alt);
        Assert.Equal((ushort)0x78, info.Hotkey.VirtualKey);
        Assert.Equal("Ctrl+Shift+F9", info.Hotkey.DisplayText);
        Assert.Equal("LS1 + LSFG3 · 120FPS", info.ProfileSummary);
        Assert.True(info.StartAsAdmin);
        Assert.False(info.MultiDisplayMode);
    }

    [Fact]
    public void Invalid_or_empty_xml_falls_back_to_default_hotkey()
    {
        var info = LosslessConfigParser.ParseSettingsXml("<broken");

        Assert.Equal("Ctrl+Alt+S", info.Hotkey.DisplayText);
        Assert.Equal((ushort)0x53, info.Hotkey.VirtualKey);
        Assert.Equal("", info.ProfileSummary);
    }

    [Theory]
    [InlineData("LosslessScaling", "", true, 1920, 1080, true)]
    [InlineData("WinUIDesktopWin32WindowClass", "Lossless Scaling", true, 814, 640, false)]
    [InlineData("SomeOverlayClass", "", true, 1920, 1080, true)]
    [InlineData("LosslessScaling", "", false, 1920, 1080, false)]
    [InlineData("SomeOverlayClass", "", true, 50, 50, false)]
    public void Distinguishes_scaling_overlay_from_main_window(
        string className, string title, bool visible, int width, int height, bool expected)
    {
        Assert.Equal(expected, LosslessConfigParser.IsScalingOverlayWindow(className, title, visible, width, height));
    }
}
