namespace MicroSugar.Mxui;

/// <summary>
/// 对话框内容的呈现方式。默认 <see cref="List"/>。
///
/// <para>
/// <b>为什么只有两档</b>：WinUI 的 <c>PickerViewMode</c> 恰好就是
/// <c>List</c> / <c>Thumbnail</c> 两档，而"列表 / 缩略图"也是用户能感知的最小有意义区分。
/// 其余平台的视图模式集合各不相同（macOS 的图标 / 列表 / 分栏 / 画廊、GTK 的列表 / 网格），
/// 强行把它们的全集搬进契约只会得到一堆在别的平台上无意义的取值。
/// </para>
///
/// <para>
/// <b>实现要求</b>：不支持的平台（Wasm / Android / iOS 等）<b>静默忽略</b> ——
/// 视图模式是纯外观偏好，属于可降级能力。
/// </para>
/// </summary>
public enum FilePickerViewMode
{
    /// <summary>列表（明细）视图。</summary>
    List,

    /// <summary>缩略图（图标）视图。</summary>
    Thumbnail,
}
