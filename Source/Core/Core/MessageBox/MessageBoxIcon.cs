namespace MicroSugar.Mxui;

/// <summary>
/// 消息框的图标。★ <b>本契约里唯一"设了没反应"的成员</b> —— 原生只有 4/8 有落地位
/// （Android 走主题图标，见下）。
///
/// <para>
/// <b>★ 逐平台落地位</b>（<c>[实测]</c>）：
/// </para>
/// <list type="table">
/// <item><term>WinForms</term><description><c>MessageBoxIcon</c> —— 五档全有，<b>映射最干净</b>。</description></item>
/// <item><term>GTK3</term><description><c>Gtk.MessageType</c> —— 五档全有
/// （<see cref="None"/> 落成 <c>Other</c>）。</description></item>
/// <item><term>macOS</term><description><c>NSAlertStyle</c> —— 只有 3 档，两处要降级，见下。</description></item>
/// <item><term>Android</term><description><c>SetIconAttribute(AlertDialogIcon)</c> ——
/// 收的是<b>主题属性的 id</b>，由应用自己的主题决定画成什么样（五档语义塌成一档）。</description></item>
/// <item><term>WinUI / GTK4 / iOS / Wasm</term><description><b>无此属性，如实忽略</b>。
/// WinUI 的 <c>ContentDialog</c>、GTK4 的 <c>AlertDialog</c>、
/// iOS 的 <c>UIAlertController</c> 都<b>没有图标这个概念</b>；
/// Wasm 由浏览器自绘、文案与图形都固定。</description></item>
/// </list>
///
/// <para>
/// <b>⇒ 4/8 有落地位</b>（WinForms / GTK3 / macOS 原生 + Android 主题图标）。
/// 按本框架"部分平台才有的属性→只在该平台生效，不兜底"的原则，
/// 其余四桥<b>静默忽略</b>，<b>不</b>去自绘一个图标贴上去
/// （那会破坏"叶子控件原生优先"，也做不出与系统一致的外观）。
/// </para>
///
/// <para>
/// ⚠️ <b>两条必须知道的事实</b>（都会在代码注释里写死）：
/// </para>
/// <list type="number">
/// <item>
/// <b>macOS 上"没有图标"是不存在的状态</b>：<c>NSAlertStyle</c> 只有
/// <c>Critical</c> / <c>Informational</c> / <c>Warning</c> 三档（<c>[实测]</c>），
/// <b>没有"无图标"</b>。所以 macOS 上 <see cref="None"/> 只能落成 <c>Informational</c>，
/// <b>图标撤不掉</b> —— 这是平台事实，不是桥的偷懒。
/// </item>
/// <item>
/// <b><see cref="Question"/> 在 macOS 上也没有对应</b>，同样落成 <c>Informational</c>。
/// 该值<b>保留在契约里</b>（原倾向是去掉），
/// 保留的理由是"保真"：WinForms 与 GTK3 能真给出问号图标。
/// 但要知道它的原生支持面只有 <b>2/8</b>，且<b>微软自家 HIG 已不建议用问号向用户提问</b>
/// —— 想表达"问一个是/否问题"的正确做法是把问题写进
/// <see cref="IMessageBox.Message"/>，而不是靠图标暗示。
/// </item>
/// </list>
///
/// <para>
/// </para>
/// </summary>
public enum MessageBoxIcon
{
    /// <summary>
    /// 不设图标。
    ///
    /// <para>
    /// ⚠️ <b>macOS 上撤不掉</b>：<c>NSAlertStyle</c> 没有"无图标"这一档，
    /// 该平台会落成 <c>Informational</c>（见类型注释）。
    /// </para>
    /// </summary>
    None = 0,

    /// <summary>信息（蓝色的 i）。macOS 落成 <c>Informational</c>。</summary>
    Information = 1,

    /// <summary>警告（黄色的三角）。macOS 落成 <c>Warning</c>。</summary>
    Warning = 2,

    /// <summary>错误（红色的叉）。macOS 落成 <c>Critical</c>。</summary>
    Error = 3,

    /// <summary>
    /// 问号。⚠️ <b>原生只有 2/8</b>（WinForms / GTK3），macOS 落成 <c>Informational</c>。
    ///
    /// <para>
    /// <b>保留本值</b>（原倾向是去掉）。
    /// 微软自家 HIG 已不建议用问号向用户提问 —— 要问"是 / 否"请把问题写进
    /// <see cref="IMessageBox.Message"/>，图标只作点缀。
    /// </para>
    /// </summary>
    Question = 4,
}
