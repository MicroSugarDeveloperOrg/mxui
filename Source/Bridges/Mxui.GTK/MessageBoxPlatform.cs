using GtkMessageType = MicroSugar.Mxui.GTK.Native.Gtk.MessageType;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// <see cref="IMessageBox"/> 在 GTK3 上的"平台元素"。
///
/// <para>
/// <b>★ 它是一个"持有物"，而不是一个长期活着的原生对话框</b>。
/// 这与同工程的 <c>FileChooserNativePlatform</c> 同属一档，但<b>理由不同</b>：
/// 那边是"<c>accept_label</c> / <c>parent</c> 只能在构造期给"，
/// 这边是<b>三个各自独立的硬约束叠在一起</b>，指向同一个结论
/// （本桥属于"没有可复用的原生对象"那一档）：
/// </para>
/// <list type="number">
/// <item><b>构造期需要宿主</b>：<c>Gtk.MessageDialog</c> 的构造函数第一个参数是
/// <c>Gtk.Window parent</c>，而宿主只在<b>呈现那一刻</b>才知道（<c>ShowAsync(owner)</c> 的入参）。</item>
/// <item><b>按钮是"追加"的</b>：<c>Gtk.Dialog.AddButton</c> 把按钮<b>追加</b>到动作区末尾，
/// 没有任何"清空"入口。复用同一个对话框就意味着每呈现一次就多一组按钮。</item>
/// <item><b>原生对话框是一次性的</b>：<c>Run()</c> 返回后 GTK <b>不会</b>自动销毁它
/// （<c>[文档]</c> <c>gtk_dialog_run</c> 的说明：返回之后由调用方决定 hide 还是 destroy），
/// 而本桥每次呈现后都要销毁它 —— 否则每弹一次泄漏一个顶层窗口。
/// 于是"留着一个可复用的对话框"这条路根本走不通。</item>
/// </list>
///
/// <para>
/// ⇒ 本桥在每次呈现时<b>现建一个新对话框</b>，把这里存着的配置整套写进去，用完销毁。
/// 这个形态与 WinForms 桥（<c>MessageBox.Show</c> 是静态方法）<b>逐字同构</b>，
/// 所以那套"持有物即映射落点"的论证在这里同样成立。
/// </para>
///
/// <para>
/// <b>为什么在这里就存"原生值"而不是存契约值</b>（与 <c>WinForms.MessageBoxPlatform</c>
/// 同一段理由）：存契约值只能证明"配置被收到了"，存原生值才能证明
/// "<b>翻译这一步做对了</b>"—— 而翻译正是本桥最容易写错、且错了不报错的地方
/// （按钮 ↔ response id 的对应表）。所以 <see cref="MessageType"/> 是 <c>MicroSugar.Mxui.GTK.Native.Gtk.MessageType</c>，
/// <see cref="Plan"/> 里存的是<b>算好的 response id</b>。
/// </para>
///
/// <para>
/// ⚠️ <b>不要把它读成"原生对象"</b>：探针里断言 <c>MessageType == Warning</c> 证明的是
/// "桥把契约翻成了正确的原生枚举"，<b>不</b>证明"对话框上真的出现了警告图标" ——
/// 后者只有人工点一次才知道。
/// </para>
/// </summary>
public sealed class MessageBoxPlatform : IDisposable
{
    /// <summary>
    /// 对话框标题。落到<b>继承来的</b> <c>Gtk.Window.Title</c>（不是
    /// <c>Gtk.MessageDialog</c> 自己的属性 —— 它没有标题属性，见 <c>MessageBoxHandler.MapTitle</c>）。
    ///
    /// <para>
    /// <c>null</c> 如实落成原生 <c>NULL</c>（= 不设标题，平台的默认行为）。
    /// <b>这条在本桥是安全的、也是对的</b>，因为每次呈现都是新对象，
    /// 不存在"把上一次的标题留在上面"那种复用陷阱。
    /// </para>
    /// </summary>
    public string? Title { get; internal set; }

    /// <summary>
    /// 主文本。落到 <c>Gtk.MessageDialog.Text</c>。
    ///
    /// <para>
    /// ⚠️ <b>非空字符串</b>（<c>null</c> 在映射里就被归一成空串了）：
    /// <c>gtk_label_set_text</c> 收到 <c>NULL</c> 会走 <c>g_return_if_fail</c> ——
    /// 既不生效、还会往 stderr 刷一行 <c>Gtk-CRITICAL</c>，而本桥的验收口径是
    /// "<b>stderr 必须为空</b>"。见 <c>MessageBoxHandler.MapMessage</c>。
    /// </para>
    /// </summary>
    public string Message { get; internal set; } = string.Empty;

    /// <summary>
    /// 次级文本。落到 <c>Gtk.MessageDialog.SecondaryText</c>。
    ///
    /// <para>
    /// <b>本平台是"原生真有次级槽位"的 3/8 之一</b>（另两家是 GTK4 的 <c>Detail</c>
    /// 与 macOS 的 <c>InformativeText</c>），所以这里是"映射到某个属性"，
    /// 不是 WinForms / WinUI 那种"追加到正文之后"。
    /// </para>
    ///
    /// <para>
    /// <b>★ <c>null</c> 在这里是一个有意义的值，必须原样传下去</b>（与 <see cref="Message"/>
    /// 的处理<b>刻意不同</b>）：<c>GtkMessageDialog</c> 的 <c>secondary-text</c> 属性 setter
    /// 见到 <c>NULL</c> 会把次级标签 <b>隐藏</b>（<c>has_secondary_text = FALSE</c>），
    /// 而写空串会把它<b>显示成一个空标签</b>，并且顺带把主文本放大成标题字号
    /// （<c>[文档]</c> <c>gtkmessagedialog.c</c> 的 <c>setup_primary_label_font</c>：
    /// 有次级文本时主标签额外加 <c>PANGO_SCALE_LARGE</c>）。
    /// ⇒ 写空串不是"无害的等价写法"，它<b>会改变正文的观感</b>。
    /// </para>
    /// </summary>
    public string? Detail { get; internal set; }

    /// <summary>
    /// 原生消息类型，落到构造函数与 <c>MessageType</c> 属性。
    ///
    /// <para>
    /// <b>本平台四档全有落地位</b>：
    /// <c>Info</c> / <c>Warning</c> / <c>Error</c> / <c>Question</c> 一一对应，
    /// 而契约的 <see cref="MessageBoxIcon.None"/> 落到 <c>MicroSugar.Mxui.GTK.Native.Gtk.MessageType.Other</c>。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>必须显式给</b>，不能靠"不设"：<c>message-type</c> 是 <c>G_PARAM_CONSTRUCT</c>
    /// 且默认值是 <c>GTK_MESSAGE_INFO</c>（<c>[文档]</c> 属性注册那一行），
    /// 而构造函数<b>强制要求</b>传一个 <c>MicroSugar.Mxui.GTK.Native.Gtk.MessageType</c> —— 所以"什么都不设"
    /// 得到的是<b>信息图标</b>，不是"没有图标"。
    /// </para>
    /// </summary>
    public GtkMessageType MessageType { get; internal set; }

    /// <summary>
    /// 算好的按钮计划（文案 + response id + 默认按钮）。
    ///
    /// <para>
    /// <b>存计划而不是存"要调用几次 AddButton"</b>：呈现时才建原生对象，
    /// 映射跑的时候<b>没有</b>对话框可以 <c>AddButton</c>，所以映射只能把
    /// "打算怎么加"记下来。<see cref="MessageBoxButtonPlan"/> 刻意只碰 BCL 类型，
    /// 于是这一格可以在<b>没有 GTK 运行时</b>的机器上被单元测试逐格断言。
    /// </para>
    /// </summary>
    internal MessageBoxButtonPlan Plan { get; set; }

    /// <summary>
    /// 没有需要释放的资源（不持有原生对象，也没有订阅任何事件）。
    ///
    /// <para>
    /// 留着这个方法是<b>为了与其余桥的形状一致</b>：<c>PlatformView</c> 的释放动作
    /// 在每座桥上都指向持有物的 <c>Dispose</c>，这里缺一个的话
    /// <c>CreatePlatformElement</c> 就要写成另一种样子，读的人会以为漏了什么。
    /// （与 <c>WinForms.MessageBoxPlatform.Dispose</c> 逐字同款。）
    /// </para>
    /// </summary>
    public void Dispose() { }
}
