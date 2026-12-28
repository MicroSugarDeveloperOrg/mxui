using System.Windows.Forms;

// WinForms 侧的同名类型一律走别名（与 FileDialogHandler 同一姿态）。
//
// ⚠️ 本文件里这三个别名是**必需**的，不是"将来防身"：
// 本文件所在命名空间 MicroSugar.Mxui.WinForms 位于 MicroSugar.Mxui **之内**，
// 而 Core 里恰好有三个同名类型 —— IMessageBox 所在的命名空间里就有
// MicroSugar.Mxui.MessageBoxButtons / .MessageBoxIcon / .MessageBoxResult。
// 不写别名的话，裸名会解析到**契约的那三个枚举**上，
// 而本文件要的正是原生那三个 —— 症状是"赋值类型不匹配"，
// 或者更糟：枚举值恰好能隐式转换时静默编译通过、语义全错。
using WinFormsMessageBoxButtons = System.Windows.Forms.MessageBoxButtons;
using WinFormsMessageBoxDefaultButton = System.Windows.Forms.MessageBoxDefaultButton;
using WinFormsMessageBoxIcon = System.Windows.Forms.MessageBoxIcon;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// <see cref="IMessageBox"/> 在 WinForms 上的"平台元素"。
///
/// <para>
/// <b>★ 它不持有任何原生对话框对象 —— 因为它不可能有</b>：
/// <c>System.Windows.Forms.MessageBox</c> 的入口是<b>静态方法</b> <c>Show(...)</c>，
/// 没有可 <c>new</c> 出来的实例，也就没有对象可以持有。
/// 这一点与 <c>FileDialogPlatform</c>（持有 <c>OpenFileDialog</c> 等三个真实对象）
/// 以及 WebView / 托盘那些桥<b>都不同</b>，是本平台独有的形态。
/// </para>
///
/// <para>
/// <b>那它持有什么</b>：<b>将要传给 <c>MessageBox.Show</c> 的那一组实参</b>
/// （标题 / 正文 / 三个原生枚举）。这不是"为了有个东西可放"的凑数 ——
/// 它承担两件事：
/// <list type="number">
/// <item><b>它是映射的落点</b>。八个桥里本桥唯一没有"写进原生对象"这一步，
/// 若不落在这里，全部配置映射都会变成<b>没有可观测结果</b>的空操作
/// （而空操作是查不出来的 —— 这正是"设了没反应"那类黑洞的成因）。</item>
/// <item><b>它让本桥可被探针验证</b>。验证方式如下。
/// 本平台与 Wasm 的探针<b>不能</b>断言"原生对象被改了"，只能断言
/// "<b>持有物里的配置对了</b>"。所以这一组属性就是本桥自动化验收的全部抓手。</item>
/// </list>
/// </para>
///
/// <para>
/// ⚠️ <b>不要把它读成"原生对象"</b>：探针里断言 <c>NativeButtons == YesNo</c>
/// 证明的是"<b>桥把契约翻成了正确的原生枚举</b>"，<b>不</b>证明"对话框上真的出现了两个按钮" ——
/// 后者只有人工点一次才知道。
/// </para>
///
/// <para>
/// <b>为什么在这里就存"原生枚举"而不是存契约枚举</b>：存契约枚举只能证明"配置被收到了"，
/// 存原生枚举才能证明"<b>翻译这一步做对了</b>"—— 而翻译正是本桥最容易写错、
/// 且错了不报错的地方（四个组合 × 三个枚举的对应表）。
/// </para>
/// </summary>
public sealed class MessageBoxPlatform : IDisposable
{
    /// <summary>
    /// 对话框标题（原生 caption）。
    /// <c>null</c> 如实落成空串 —— Win32 的 <c>MessageBox</c> 收的就是字符串，
    /// 空串在那里等价于"用可执行文件名当标题"的平台默认行为。
    /// </summary>
    public string Caption { get; internal set; } = string.Empty;

    /// <summary>
    /// 正文（<c>Message</c> 与 <c>Detail</c> <b>已合成</b>）。
    /// Win32 的 <c>MessageBox</c> 只有一段文本，<b>没有次级槽位</b>，
    /// 所以 <c>Detail</c> 在这里是"追加"而不是"映射到某个属性"。
    /// </summary>
    public string Text { get; internal set; } = string.Empty;

    /// <summary>
    /// 原生按钮组合。<b>只可能是 <c>OK</c> / <c>OKCancel</c> / <c>YesNo</c> / <c>YesNoCancel</c>
    /// 四个值</b> —— 契约的四档一一对应，没有降级
    /// （WinForms 自己还有 <c>AbortRetryIgnore</c> 等三个值，但契约里没有对应档位，
    /// 所以本桥永远不会产出它们）。
    /// </summary>
    public WinFormsMessageBoxButtons Buttons { get; internal set; }

    /// <summary>原生图标。</summary>
    public WinFormsMessageBoxIcon Icon { get; internal set; }

    /// <summary>
    /// 原生默认按钮。
    /// ⚠️ <b>与契约的 <see cref="IMessageBox.DefaultResult"/> 不同</b>：
    /// 那边有五个取值（含"不干预"），这边只有 <c>Button1</c>/<c>Button2</c>/<c>Button3</c>
    /// 三个 —— Win32 的 <c>MB_DEFBUTTON1</c> 就是"第一个按钮"，
    /// <b>没有"我不指定"这一档</b>，所以"不干预"必须落成某个具体值（<c>Button1</c>，
    /// 也就是平台默认）。见 <see cref="MessageBoxHandler.ResolveDefaultButton"/>。
    /// </summary>
    public WinFormsMessageBoxDefaultButton DefaultButton { get; internal set; }

    /// <summary>
    /// 没有需要释放的资源（不持有原生对象，也没有订阅任何事件）。
    ///
    /// <para>
    /// 留着这个方法是<b>为了与其余桥的形状一致</b>：<c>PlatformView</c> 的释放动作
    /// 在每座桥上都指向持有物的 <c>Dispose</c>，这里缺一个的话
    /// <c>CreatePlatformElement</c> 就要写成另一种样子，读的人会以为漏了什么。
    /// </para>
    /// </summary>
    public void Dispose() { }
}
