namespace MicroSugar.Mxui;

/// <summary>
/// 系统文件对话框的虚拟视图契约：覆盖 <b>打开文件 / 选择文件夹 / 保存文件</b> 三种形态。
///
/// <para>
/// <b>它属于"虚拟对象"档</b>（与 <see cref="ITrayIcon"/> 同类）：有平台呈现、
/// 有 Handler，但<b>不是 <see cref="IView"/></b>。判据是"<b>有没有内容 / 几何要布局</b>" ——
/// 文件对话框没有内容、没有几何，不参与 Measure / Arrange。
/// 若让它继承 <see cref="IView"/>，就会凭空得到
/// <c>Width</c> / <c>Height</c> / <c>Background</c> / <c>ClipToBounds</c> /
/// <c>IsVisible</c> / <c>Margin</c> 一整批成员，而<b>没有任何平台会去读它们</b> ——
/// 那是最坏的一种设计噪音：用户设了、没报错、没效果。
/// </para>
///
/// <para>
/// ⚠️ <b>反例澄清</b>（这条最容易推错）：<c>IPopup : IView, IVirtualView</c>，浮层<b>也不进视觉树</b>。
/// 所以"不进视觉树"<b>不能</b>当作判据 —— 浮层之所以是 <see cref="IView"/>，
/// 是因为它有 <c>Child</c> 需要自测自排。
/// </para>
///
/// <para>
/// 应用业务可使用 <see cref="IMxuiApplication.FileDialogs"/>。默认服务复用
/// <see cref="OpenFileDialog"/> 及现有平台处理器。两种入口都可传入触发操作的
/// <c>owner</c>，由平台处理窗口归属。
/// </para>
///
/// <para>
/// <b>为什么不需要子 Provider 模型</b>（对比 WebView）：子 Provider 的判据是
/// "<b>原生载体是否来自主桥 TFM 之外的包</b>"。八平台的对话框入口<b>全在各自 TFM 内</b>
/// （<c>System.Windows.Forms</c> / <c>Windows.Storage.Pickers</c> / <c>Gtk</c> /
/// <c>UIKit</c> / <c>AppKit</c> / <c>Android.Content</c> / DOM），
/// 所以<b>直接登记主桥</b>，不做子桥。
/// 这一点要专门写下来，因为 WebView 用了子桥，容易顺手也套上。
/// </para>
///
/// <para>
/// <b>本接口只放"桥需要读的"</b>（与 WebView 的分法一致）：
/// 桥要读的 = 用户在弹出前配置的那些项，它们会被映射到原生对象上。
/// <b>动作不进本接口</b> —— <see cref="IFileDialogPresenter.ShowAsync"/> 是
/// "本质异步、有返回值"的操作，按本框架的异步划线规则走 <b>handler 侧能力接口</b>。
/// </para>
///
/// </summary>
public interface IFileDialog : IVirtualView
{
    // ================= 桥读：模式 =================

    /// <summary>
    /// 对话框形态（打开 / 选文件夹 / 保存）。默认 <see cref="FileDialogMode.Open"/>。
    ///
    /// <para>
    /// 三种形态共用一个接口而非三个接口的理由，写在 <see cref="FileDialogMode"/> 上。
    /// </para>
    /// </summary>
    FileDialogMode Mode { get; set; }

    /// <summary>
    /// 对话框标题。默认 <c>null</c>（不干预，用平台默认标题）。
    ///
    /// <para>
    /// ⚠️ <b>WinUI 没有标题这个概念</b>（只有 <see cref="CommitButtonText"/>），
    /// 该桥<b>如实忽略</b>本属性 —— <b>刻意不兜底成按钮文案</b>：
    /// 把"标题"画成"按钮文字"是两个语义的混用，用户设了标题却看到按钮上多出一行字，
    /// 比"没生效"更难理解。
    /// </para>
    /// </summary>
    string? Title { get; set; }

    /// <summary>
    /// 文件类型过滤器集合。默认空（不过滤）。
    ///
    /// <para>
    /// 集合一直可用；增删改会自动通知平台
    /// （见 <see cref="FileTypeFilterCollection"/>）。
    /// </para>
    /// </summary>
    FileTypeFilterCollection Filters { get; }

    /// <summary>
    /// 是否允许多选。默认 <c>false</c>。
    ///
    /// <para>
    /// <b>仅 <see cref="FileDialogMode.Open"/> 与 <see cref="FileDialogMode.SelectFolder"/>
    /// 有效</b>；<see cref="FileDialogMode.Save"/> 下无意义（保存永远是单个目标），
    /// 桥应忽略它。
    /// </para>
    /// <para>
    /// 选目录时，多选指同一个父目录下的若干直接子目录。支持目录多选的桌面平台由原生选择器完成。
    /// iOS 与 Android 先通过系统选择器授权一个父目录，再从列表勾选其直接子目录，或显式返回父目录。
    /// Android SAF 的系统权限覆盖该父树。浏览器能返回的目录数量由浏览器选择器决定。
    /// </para>
    /// </summary>
    bool AllowMultiple { get; set; }

    /// <summary>
    /// 初始目录，<b>文件系统路径</b>。默认 <c>null</c>（不干预）。
    ///
    /// <para>
    /// <b>与 <see cref="SuggestedStartLocation"/> 的分工</b>：本属性表达<b>精确</b>的起点，
    /// 只能用路径；<see cref="SuggestedStartLocation"/> 表达<b>抽象</b>的起点
    /// （"从下载目录开始"），八平台都能映射。
    /// 两者都设时由桥择优 —— 一般路径更具体，优先它；给不了路径的平台退回抽象位置。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>部分平台忽略</b>：Wasm 没有初始目录这个概念（浏览器不给）；
    /// Android 的 <c>DocumentsContract.ExtraInitialUri</c> <b>只是一条建议</b>，
    /// provider 可以忽略；WinUI 打开与保存文件模式只能使用 <see cref="SuggestedStartLocation"/>，
    /// 选择目录时可接收完整路径。
    /// 这些桥都<b>静默忽略</b>，不是错误。
    /// </para>
    /// </summary>
    string? InitialDirectory { get; set; }

    /// <summary>
    /// 抽象的建议起始位置。默认 <see cref="FilePickerLocation.Unspecified"/>。
    /// 语义见 <see cref="FilePickerLocation"/>。
    /// </summary>
    FilePickerLocation SuggestedStartLocation { get; set; }

    /// <summary>
    /// 建议的文件名（含扩展名）。默认 <c>null</c>。
    ///
    /// <para>
    /// <b>仅 <see cref="FileDialogMode.Save"/> 有效</b> —— 打开 / 选文件夹时用户选的是
    /// 已存在的项，没有"建议新名字"这回事。其余模式下桥应忽略它。
    /// </para>
    /// </summary>
    string? SuggestedFileName { get; set; }

    /// <summary>
    /// 内容呈现方式（列表 / 缩略图）。默认 <see cref="FilePickerViewMode.List"/>。
    /// 不支持的平台静默忽略。
    /// </summary>
    FilePickerViewMode ViewMode { get; set; }

    /// <summary>
    /// 确认按钮的文案。默认 <c>null</c>（不干预，用平台默认文案，通常是"打开"/"保存"）。
    ///
    /// <para>
    /// ⚠️ <b>部分平台无此能力</b>（Wasm / iOS / Android），这些桥静默忽略。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>WinUI 不在此列</b>（2026-09-19 订正）：<c>[实测]</c> 三个选择器
    /// （<b>含 <c>FileOpenPicker</c></b>）<b>都有</b> <c>CommitButtonText</c>，
    /// 所以 WinUI 桥三档一起落地。本注释此前把它写成"Open 侧无此能力"，
    /// 与实现一起订正。
    /// </para>
    /// </summary>
    string? CommitButtonText { get; set; }
}
