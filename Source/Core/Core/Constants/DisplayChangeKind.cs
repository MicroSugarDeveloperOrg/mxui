namespace MicroSugar.Mxui;

/// <summary>
/// 屏幕变化事件的性质。
///
/// <para>
/// <b>只保证"有事发生"，不保证粒度齐全</b> —— 各平台给的信息量差得远：
/// WinUI（<c>DisplayAreaWatcher</c>）与 Android（<c>IDisplayListener</c>）能分开报
/// 增 / 删 / 改；GTK3 有独立的 MonitorAdded / MonitorRemoved；而 macOS
/// （<c>DidChangeScreenParametersNotification</c>）、Wasm（<c>resize</c>）、
/// WinForms（<c>DisplaySettingsChanged</c>）只给一句"屏幕参数变了"，
/// 拿不到性质 —— 那些平台报 <see cref="Unknown"/>。
/// </para>
///
/// <para>
/// <b>所以消费方不要按 Kind 分派逻辑</b>，正确姿势是"收到就重新调
/// <see cref="IDisplayProvider.GetAllDisplays"/> 全量刷新"。<see cref="DisplayChangedEventArgs.Kind"/> 与
/// <see cref="DisplayChangedEventArgs.DisplayId"/> 只是给日志与"少刷一点"的优化用的。
/// </para>
/// </summary>
public enum DisplayChangeKind
{
    /// <summary>平台只知道"变了"，不知道性质。**不要**把它当异常情况处理 —— 这是常态。</summary>
    Unknown = 0,

    /// <summary>接入了新显示器。</summary>
    Added,

    /// <summary>移除了显示器（<see cref="DisplayChangedEventArgs.DisplayId"/> 通常仍有值）。</summary>
    Removed,

    /// <summary>已有显示器的配置变了：分辨率 / 缩放 / 工作区 / 主屏标记 / 位置。</summary>
    Configuration,
}
