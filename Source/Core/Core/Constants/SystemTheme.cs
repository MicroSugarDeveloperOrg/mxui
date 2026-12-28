namespace MicroSugar.Mxui;

/// <summary>
/// 系统的颜色方案（深色 / 浅色）。
///
/// <para>
/// <b>只有两值是有意的</b>：各平台"没设置"时的原生语义
/// （iOS 的 Unspecified、Wasm 的 no-preference、Android 的 UNDEFINED、
/// Linux portal 的 default/prefer-light、注册表键缺失）**实际渲染结果都是浅色**，
/// 在桥接层收敛为 <see cref="Light"/>，第三态不进公共契约。
/// </para>
///
/// <para>
/// 本枚举表达的是<b>操作系统的偏好</b>，不是应用当前实际的外观 ——
/// 应用自己强制过主题（如 WinUI 的 <c>RequestedTheme</c>）时，
/// 平台桥读到的"最终生效值"可能与系统偏好不一致，那是平台语义，桥内注释写明。
/// </para>
/// </summary>
public enum SystemTheme
{
    /// <summary>浅色方案。系统未设置时的收敛值。</summary>
    Light = 0,

    /// <summary>深色方案。</summary>
    Dark = 1,
}
