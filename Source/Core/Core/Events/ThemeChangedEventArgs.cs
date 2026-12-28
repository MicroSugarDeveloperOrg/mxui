namespace MicroSugar.Mxui;

/// <summary>
/// 系统颜色方案发生变化时的事件参数。
///
/// <para>
/// 触发源是系统级的（用户在系统设置里切深色模式），事件也挂在系统级的位置上
///（<see cref="IMxuiApplication.SystemTheme"/> 的 <see cref="ISystemThemeProvider.Changed"/>，
/// 进程一份）—— 与 <see cref="DisplayChangedEventArgs"/> 同一条理由：
/// 主题是操作系统的事实，与窗口数量无关，多窗口应用不会收到 N 份重复通知。
/// </para>
///
/// <para>
/// <b>可能从非 UI 线程触发</b>（WinForms 的 <c>UserPreferenceChanged</c>、
/// macOS 的分布式通知等都不保证 UI 线程）。
/// 要在 UI 上做事的，自己走 <c>IMxuiDispatcher</c>。
/// </para>
/// </summary>
public sealed class ThemeChangedEventArgs : EventArgs
{
    /// <summary>
    /// 变化后的主题。**携带新值而不是只发"变了"**：消费方第一件事就是重读当前值，
    /// 这里直接给省掉一次调用往返 —— 与"只保证有事发生"的
    /// <see cref="DisplayChangedEventArgs"/> 不同，主题的变化性质是精确已知的。
    /// </summary>
    public SystemTheme NewTheme { get; }

    public ThemeChangedEventArgs(SystemTheme newTheme) => NewTheme = newTheme;
}
