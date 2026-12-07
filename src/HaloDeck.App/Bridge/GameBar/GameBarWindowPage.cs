using HaloDeck.Core.MultiScreen;

namespace HaloDeck.App.Bridge.GameBar;

internal static class GameBarWindowPage
{
    internal static MsWindowsResult Build(
        IReadOnlyList<WindowInfo> windows, int offset, MsWindowsResult header, int envelopeLength,
        Func<WindowInfo, int> serializedLength, Func<WindowInfo, WindowInfo>? addIcon)
    {
        var page = new List<WindowInfo>();
        int length = envelopeLength;
        int i = offset;
        for (; i < windows.Count; i++)
        {
            var window = windows[i];
            int comma = page.Count == 0 ? 0 : 1;
            int windowLength = serializedLength(window);
            if (length + comma + windowLength > GameBarUiChannel.MaxJsonChars)
            {
                if (page.Count != 0) break;
                return new MsWindowsResult
                {
                    Ok = false, ErrorCode = GameBarUiChannel.MessageTooLarge,
                    Message = "单个窗口的信息超出 Game Bar 消息上限"
                };
            }

            if (addIcon is not null)
            {
                var withIcon = addIcon(window);
                int iconLength = serializedLength(withIcon);
                if (length + comma + iconLength <= GameBarUiChannel.MaxJsonChars)
                {
                    window = withIcon;
                    windowLength = iconLength;
                }
            }

            length += comma + windowLength;
            page.Add(window);
        }

        return header with { Windows = page, NextOffset = i < windows.Count ? i : null };
    }
}
