namespace MicroSugar.Mxui.PortalTheme;

/// <summary>
/// XDG Desktop Portal 的固定 D-Bus 常量与 <c>org.freedesktop.portal.Settings</c> 接口契约。
/// </summary>
/// <remarks>
/// <para>
/// <b>规范级确认</b>：服务名 / 对象路径 / 接口名 / namespace / key 全部来自
/// <c>org.freedesktop.portal.Settings</c> 的官方文档
///（<c>https://flatpak.github.io/xdg-desktop-portal/</c>）。
/// </para>
/// <para>
/// 本仓库以 <b>只读消费方</b>身份出现在会话总线上：只调 <c>ReadOne</c> + 订阅
/// <c>SettingChanged</c> 信号，不导出任何对象 —— 与
/// <c>Mxui.Dbus.StatusNotifier</c> 那种"应用→桌面"的反向通道（导出
/// StatusNotifierItem + dbusmenu）不一样。
/// </para>
/// </remarks>
internal static class PortalSettingsContract
{
    /// <summary>
    /// XDG Desktop Portal 在会话总线上的服务名。
    /// 由 <c>xdg-desktop-portal</c>（或其实现：GNOME/KDE 各自的 portal backend）持有。
    /// </summary>
    internal const string Service = "org.freedesktop.portal.Desktop";
    internal const string Interface = "org.freedesktop.portal.Settings";

    /// <summary>Portal 的固定对象路径。</summary>
    internal const string Path = "/org/freedesktop/portal/desktop";

    /// <summary>
    /// "外观"命名空间 —— <see cref="ColorSchemeKey"/> 落在它下面。
    /// 与字体、光标主题等其它外观项共用，所以<b>必须按 namespace+key 过滤</b>
    /// 信号，不能只看 key（见 <see cref="PortalThemeClient.OnSettingChanged"/>）。
    /// </summary>
    internal const string AppearanceNamespace = "org.freedesktop.appearance";

    /// <summary>
    /// 颜色方案键。规范线值是 uint32（0 无偏好，1 深色，2 浅色）；客户端
    /// 解码为下面的规范化字符串，并兼容旧实现直接返回字符串：
    /// <list type="bullet">
    /// <item><c>"default"</c> —— 用户未表态，读取端保留 null，由工具箱基准或消费方解析。</item>
    /// <item><c>"prefer-light"</c> —— 用户显式选了浅色。</item>
    /// <item><c>"prefer-dark"</c> —— 用户显式选了深色。</item>
    /// </list>
    /// <para>
    /// 其它值（规范未定义 / 未来扩展）按"读不出"处理，不擅自收敛 ——
    /// 这是 <see cref="ISystemThemeProvider.GetCurrentTheme"/> 的"返回 null"分支。
    /// </para>
    /// </summary>
    internal const string ColorSchemeKey = "color-scheme";
}
