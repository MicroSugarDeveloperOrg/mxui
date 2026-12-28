namespace MicroSugar.Mxui.Hosting;

/// <summary>
/// 嵌挂时对 guest 外框（非客户区）的处理。默认 <see cref="Borderless"/>。
/// </summary>
public enum HostedWindowChrome
{
    /// <summary>
    /// 剥除标题栏 / 可调边框 / 系统菜单 / 最小化最大化盒 —— guest 以纯客户区形态嵌入。
    /// 这是嵌挂的主流形态（外框由宿主 UI 提供）。
    /// </summary>
    Borderless,

    /// <summary>
    /// 保留 guest 的非客户区外观（标题栏等），只做平台嵌挂必需的"弹出态 → 子态"样式转换。
    /// </summary>
    RetainFrame,
}
