namespace MicroSugar.Mxui;

/// <summary>
/// 系统消息框的虚拟视图契约：<b>一次配置 + 一次呈现</b>，
/// 由 <see cref="Buttons"/> 决定按钮组合。
///
/// <para>
/// <b>它属于"虚拟对象"档</b>（与 <see cref="ITrayIcon"/> / <see cref="IFileDialog"/> 同类）：
/// 有平台呈现、有 Handler，但<b>不是 <see cref="IView"/></b>。
/// 判据是"<b>有没有内容 / 几何要布局</b>" —— 消息框的文字与按钮<b>全部由平台自己排</b>，
/// 框架侧没有内容、没有几何，不参与 Measure / Arrange。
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
/// <b>为什么不是全局服务</b>（对比 <c>IMxuiApplication.Displays</c> / <c>.SystemTheme</c>）：
/// 那两者之所以挂在应用上，是因为它们是"<b>操作系统自身的事实，与有没有窗口无关</b>"。
/// 消息框恰好相反 —— 它是<b>模态</b>的，需要 <b>owner</b>
/// （Windows 的 owner 窗口、macOS 的 sheet 依附、Android 的 Activity、iOS 的 ViewController），
/// 而且多窗口应用里"哪个窗口的消息框"是有意义的问题。
/// 所以 owner 是<b>显式参数</b>，见 <see cref="IMessageBoxPresenter.ShowAsync"/>。
/// </para>
///
/// <para>
/// <b>为什么不需要子 Provider 模型</b>（对比 WebView）：子 Provider 的判据是
/// "<b>原生载体是否来自主桥 TFM 之外的包</b>"。八平台的消息框入口<b>全在各自 TFM 内</b>
/// （<c>System.Windows.Forms</c> / <c>Microsoft.UI.Xaml.Controls</c> / <c>Gtk</c> /
/// <c>UIKit</c> / <c>AppKit</c> / <c>Android.App</c> / DOM），所以<b>直接登记主桥</b>。
/// 这一点要专门写下来，因为 WebView 用了子桥，容易顺手也套上。
/// </para>
///
/// <para>
/// <b>★ 两个平台没有"原生对话框对象"可持有</b>（与文件对话框<b>不同</b>）：
/// WinForms 的 <c>MessageBox.Show</c> 是<b>静态方法</b>、Wasm 是 <c>window.alert</c> /
/// <c>window.confirm</c>。这两个平台<b>没有可持有的原生对话框对象</b>，
/// 桥的 <c>CreatePlatformElement()</c> 只能返回<b>占位持有物</b>。
/// ⇒ 写探针时这两桥<b>不能</b>断言"原生对象属性被改了"，只能断言"持有物里的配置对了"。
/// </para>
///
/// <para>
/// <b>本接口只放"桥需要读的"</b>（与 <c>IWebView</c> / <c>IFileDialog</c> 的分法一致）：
/// 桥要读的 = 用户在弹出前配置的那些项，它们会被映射到原生对象上。
/// <b>动作不进本接口</b> —— <see cref="IMessageBoxPresenter.ShowAsync"/> 是
/// "本质异步、有返回值"的操作，按本框架的异步划线规则走 <b>handler 侧能力接口</b>。
/// </para>
///
/// <para>
/// <b>★ 按钮文案由调用方给，桥只保留兜底</b>（四个成员见
/// <see cref="OkText"/> / <see cref="CancelText"/> / <see cref="YesText"/> / <see cref="NoText"/>）。
/// 这条不是"给 WinUI 开的特例"，而是<b>多数平台的共同需要</b>：
/// 八平台里<b>六个必须由桥自己写按钮文案</b> —— WinUI 的 <c>ContentDialog</c>（不给就是没有按钮）、
/// GTK3 / GTK4 的 <c>AddButton(label, response)</c>、iOS 的 <c>UIAlertAction(title:…)</c>、
/// macOS 的 <c>NSAlert.AddButton(withTitle:)</c>、Android 的 <c>SetPositiveButton(text, …)</c>
/// 都是"文案随按钮一起给"；只有 WinForms（<c>MessageBox.Show</c> 静态方法、Windows 自绘）
/// 与 Wasm（<c>alert</c> / <c>confirm</c>、浏览器自绘）是<b>系统给</b>的。
/// 若契约不给这个口子，那六个平台的文案就只能由桥硬编码，应用<b>改不了</b>。
/// </para>
///
/// <para>
/// <b>约定</b>：<c>null</c>（默认）或空串 = <b>不干预</b>，由桥给出该平台惯用的兜底文案。
/// ⚠️ <b>"空串按没给处理"是硬要求</b>：WinUI 的包自带 XML 对 <c>CloseButtonText</c> 写着
/// <c>"To hide this button, set the text to null or an empty string."</c> ——
/// 空串在那边是<b>隐藏按钮</b>。桥若原样透传，调用方写 <c>OkText = ""</c> 就会得到一个
/// <b>没有按钮</b>的对话框，与 <see cref="Buttons"/> 声明的组合直接矛盾。
/// 而"隐藏某个按钮"在本契约里<b>本来就不是可表达的语义</b>（按钮组合由
/// <see cref="Buttons"/> 唯一决定），所以空串只可能是"没想清楚"，按"没给"处理是唯一安全的选择。
/// </para>
///
/// <para>
/// ⚠️ <b>文案与结果判定完全无关</b>：桥<b>永远不许</b>拿按钮上的字去反推用户点了哪个按钮 ——
/// 文案是本地化的、可被调用方任意改写的，靠文案匹配必然出错。
/// 结果一律按 <see cref="Buttons"/> 给定的槽位语义来翻（这条在 WinUI 桥的
/// <c>Translate</c> 里已经写死，其余七桥同样适用）。
/// </para>
///
/// </summary>
public interface IMessageBox : IVirtualView
{
    // ================= 桥读：配置 =================

    /// <summary>
    /// 对话框标题（窗口标题栏 / 原生对话框的 caption）。默认 <c>null</c>（不干预，用平台默认）。
    ///
    /// <para>
    /// ⚠️ <b>部分平台无此概念，如实忽略</b>（Wasm 的 <c>alert</c> / <c>confirm</c> 由浏览器自绘、
    /// 文案固定，标题给不出去）。WinUI 的 <c>Title</c> 是 <c>object</c>（可放 <c>UIElement</c>），
    /// 赋 <c>string</c> 成立 —— <b>已过编译级检查</b>。
    /// </para>
    /// </summary>
    string? Title { get; set; }

    /// <summary>
    /// 主体文本。<b>八平台都有落地位</b>，是本契约唯一的"处处能看见"的成员。
    ///
    /// <para>
    /// 想表达"是 / 否"的提问，<b>请把问题写在这里</b>，而不是靠
    /// <see cref="MessageBoxIcon.Question"/> 暗示（见那里的说明）。
    /// </para>
    /// </summary>
    string? Message { get; set; }

    /// <summary>
    /// 次级文本（补充说明、路径、错误详情）。默认 <c>null</c>。
    ///
    /// <para>
    /// <b>★ 原生 3/8，但其余五桥"降级而非空操作"</b>：
    /// GTK3 的 <c>SecondaryText</c> / GTK4 的 <c>Detail</c> / macOS 的 <c>InformativeText</c>
    /// 有专门的次级文本槽位（<c>[实测]</c>）；其余五桥把它<b>追加到
    /// <see cref="Message"/> 之后</b>（用空行分隔）。
    /// ⇒ <b>八平台都看得见</b>，只是"排版上是否分层"有平台差异。
    /// 这正是"能被降级但仍可见地兑现"，所以它留在契约里。
    /// </para>
    /// </summary>
    string? Detail { get; set; }

    /// <summary>
    /// 按钮组合。默认 <see cref="MessageBoxButtons.Ok"/>。
    /// 逐平台落地位（含 Wasm 的降级）见 <see cref="MessageBoxButtons"/>。
    /// </summary>
    MessageBoxButtons Buttons { get; set; }

    /// <summary>
    /// 「确定」按钮的文案。<c>null</c>（默认）或空串 = 由桥给出兜底文案。
    /// 只在 <see cref="Buttons"/> 含「确定」键（<see cref="MessageBoxButtons.Ok"/> /
    /// <see cref="MessageBoxButtons.OkCancel"/>）时被读，另两组<b>如实忽略</b>。
    /// 完整理由（含"空串为什么必须按没给处理"）见 <see cref="IMessageBox"/> 的类注释。
    /// </summary>
    string? OkText { get; set; }

    /// <summary>
    /// 「取消」按钮的文案。<c>null</c>（默认）或空串 = 由桥给出兜底文案。
    /// 只在 <see cref="Buttons"/> 含「取消」键（<see cref="MessageBoxButtons.OkCancel"/> /
    /// <see cref="MessageBoxButtons.YesNoCancel"/>）时被读。
    ///
    /// <para>
    /// ⚠️ <b>改这个文案不会改变它的语义</b>：它永远报
    /// <see cref="MessageBoxResult.Cancel"/>，与 <see cref="MessageBoxResult.None"/>
    /// （Esc / 点外部关掉）是两件事，见 <see cref="IMessageBoxPresenter.ShowAsync"/>。
    /// </para>
    /// </summary>
    string? CancelText { get; set; }

    /// <summary>
    /// 「是」按钮的文案。<c>null</c>（默认）或空串 = 由桥给出兜底文案。
    /// 只在 <see cref="Buttons"/> 含「是」键（<see cref="MessageBoxButtons.YesNo"/> /
    /// <see cref="MessageBoxButtons.YesNoCancel"/>）时被读。
    /// </summary>
    string? YesText { get; set; }

    /// <summary>
    /// 「否」按钮的文案。<c>null</c>（默认）或空串 = 由桥给出兜底文案。
    /// 只在 <see cref="Buttons"/> 含「否」键（<see cref="MessageBoxButtons.YesNo"/> /
    /// <see cref="MessageBoxButtons.YesNoCancel"/>）时被读。
    /// </summary>
    string? NoText { get; set; }

    /// <summary>
    /// 图标。默认 <see cref="MessageBoxIcon.None"/>。
    ///
    /// <para>
    /// ⚠️ <b>本契约唯一一个"在部分平台上设了没反应"的成员</b>：
    /// 原生只有 <b>4/8</b> 有落地位（Android 走主题图标，见 <see cref="MessageBoxIcon"/>）。
    /// 按本框架"部分平台才有的属性→只在该平台生效，
    /// 不兜底"的原则接受，逐平台写死在 <see cref="MessageBoxIcon"/> 上，
    /// <b>不在代码里做兜底</b>（不自绘图标贴上去）。
    /// </para>
    /// </summary>
    MessageBoxIcon Icon { get; set; }

    /// <summary>
    /// 默认聚焦哪个按钮（用户直接回车时的结果）。默认 <see cref="MessageBoxResult.None"/>，
    /// 语义是"不干预，用平台默认"。
    ///
    /// <para>
    /// <b>6/8 有落地位</b>：Android 与 Wasm <b>没有"默认按钮"这个概念</b>，如实忽略。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>取值必须落在 <see cref="Buttons"/> 给定的集合里</b>
    /// （例如 <see cref="Buttons"/> 是 <see cref="MessageBoxButtons.YesNo"/> 时，
    /// 设成 <see cref="MessageBoxResult.Ok"/> 是没有意义的）。
    /// 桥应当<b>只接受与当前按钮组合相符的取值</b>，不相符时静默按平台默认处理 ——
    /// 契约接口"绝不抛"的硬约束在这里同样成立。
    /// </para>
    /// </summary>
    MessageBoxResult DefaultResult { get; set; }
}
