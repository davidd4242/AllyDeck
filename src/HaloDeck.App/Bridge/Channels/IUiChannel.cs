namespace HaloDeck.App.Bridge.Channels;

/// <summary>
/// 一条连接到 <see cref="WebUiBridge"/> 的前端通道（WPF WebView2 主控台 / 旧 QAM 窗口 / Game Bar 小组件）。
/// 通道只负责把已经序列化好的 JSON 原样送到对应前端；线程切换由实现自己处理，调用方可以在任意线程调用。
/// </summary>
public interface IUiChannel
{
    /// <summary>进程内唯一的通道标识，例如 "console"、"qam"、"gamebar#3"。</summary>
    string Id { get; }

    /// <summary>来源类型：console / qam / gamebar。用于日志和诊断，不参与路由。</summary>
    string Kind { get; }

    /// <summary>通道是否仍然可用。返回 false 的通道会被 <see cref="UiChannelHub"/> 自动移除。</summary>
    bool IsOpen { get; }

    /// <summary>把一条 JSON 消息（response 或 event）发给前端。失败可以抛异常，hub 会把通道当作已断开。</summary>
    void PostJson(string json);

    /// <summary>通道断开时触发（可在任意线程）。</summary>
    event EventHandler? Closed;
}
