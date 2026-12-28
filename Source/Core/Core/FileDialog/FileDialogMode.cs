namespace MicroSugar.Mxui;

/// <summary>
/// 文件对话框的三种形态：打开文件 / 选择文件夹 / 保存文件。
///
/// <para>
/// <b>为什么是"一个接口 + 一个 <see cref="FileDialogMode"/>"，而不是三个接口</b>：
/// 八平台的这三套入口共享绝大部分配置面 ——
/// GTK 干脆就是<b>一个枚举</b>（<c>Gtk.FileChooserAction</c> 的
/// <c>Open</c> / <c>Save</c> / <c>SelectFolder</c>）；
/// macOS 的 <c>NSOpenPanel</c> 是 <c>NSSavePanel</c> 的<b>子类</b>，配置项几乎全在基类上；
/// WinUI 是三个类，但 <c>CommitButtonText</c> 与 <c>SuggestedStartLocation</c>
/// （<c>[实测]</c> 三个选择器都有）；<c>ViewMode</c> 则<b>只有 Open 与 SelectFolder 有</b>，
/// <c>FileSavePicker</c> 上根本没有这个属性（同为 <c>[实测]</c>）。
/// 拆成三个接口会让 8 桥 × 3 的矩阵里出现大片重复。
/// </para>
///
/// <para>
/// <b>代价（如实写下来）</b>：<see cref="IFileDialog.SuggestedFileName"/> 只在
/// <see cref="Save"/> 下有效、<see cref="IFileDialog.AllowMultiple"/> 在
/// <see cref="Save"/> 下无意义 —— 契约上会出现"只在某个 Mode 下有效"的成员。
/// 这与"只在部分平台生效"是同一类噪音，本框架对它的态度是
/// <b>如实降级 + 文档写死</b>，所以接受。
/// </para>
/// </summary>
public enum FileDialogMode
{
    /// <summary>打开一个或多个已存在的文件。</summary>
    Open,

    /// <summary>选择一个已存在的文件夹。</summary>
    SelectFolder,

    /// <summary>
    /// 保存（新建或覆盖）一个文件。
    ///
    /// <para>
    /// ⚠️ <b>Wasm 上这条<b>不是</b>原生保存对话框</b>：浏览器没有对应的原生能力
    /// （<c>showSaveFilePicker</c> 仅 Chromium 有且必须由用户手势触发），
    /// 该桥<b>如实降级</b>为"触发下载"。
    /// </para>
    /// </summary>
    Save,
}
