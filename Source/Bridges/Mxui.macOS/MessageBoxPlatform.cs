using AppKit;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// <see cref="IMessageBox"/> 在 macOS 上的"平台元素"。
///
/// <para>
/// <b>★ 它是一个"持有物"，而不是一个长期活着的 <c>NSAlert</c></b>。
/// 这一档与同工程的 <c>FileDialogPlatform</c> 同属一类（"没有可复用的原生对象"），
/// 但<b>理由不同</b>：那边是"一个契约 ↔ 多个原生类"（<c>NSOpenPanel : NSSavePanel</c>，
/// 换模式要换对象），这边是<b>一条硬约束</b>：
/// </para>
///
/// <para>
/// <b>按钮只能追加、不能清空。</b> <c>NSAlert.AddButton(string)</c> 把按钮追加到
/// <c>Buttons</c> 数组末尾，而 <c>Buttons</c> 是<b>只读</b>的
/// （<c>[实测]</c> <c>NSButton[] [get/-]</c>）—— 类型上<b>没有任何"清空"入口</b>。
/// 复用同一个 <c>NSAlert</c> 就意味着每呈现一次就多一组按钮
/// （与 GTK3 的 <c>Gtk.Dialog.AddButton</c>、iOS 的 <c>UIAlertController.AddAction</c> 是同一个坑）。
/// </para>
///
/// <para>
/// <b>★ 于是本桥的"默认键"是靠顺序表达的</b>：macOS 约定第一个
/// <c>AddButton</c> 进去的按钮就是默认键，所以按钮的**顺序**属于配置的一部分，
/// 由 <see cref="MessageBoxButtonOrder"/> 算好存在这里（<c>[实测]</c>：<c>NSAlert</c>
/// 的公开属性表里与"默认"有关的成员一个都没有 —— 没有 <c>DefaultButton</c> 可写）。
/// </para>
///
/// <para>
/// ⇒ 每次呈现<b>现建一个 <c>NSAlert</c></b>，把这里存着的配置整套写进去，
/// 呈现完交给系统回收。这个形态与 WinForms / GTK3 / iOS 三桥<b>逐字同构</b>，
/// 所以那套"持有物即映射落点"的论证在这里同样成立。
/// </para>
///
/// <para>
/// <b>它顺带消掉了一整类缺陷</b>：WinUI 的 <c>ContentDialog</c> 会被复用，所以那边
/// 必须<b>显式清空</b>用不到的按钮文案（不写就会留下上一次的字）。本桥
/// <b>没有可持久的状态可残留</b> —— 属性映射只在属性变化时跑，而每次呈现都重新读一遍当前值。
/// </para>
///
/// <para>
/// ⚠️ <b>不要把它读成"原生对象"</b>：单元测试里断言 <see cref="Order"/> 对了，证明的是
/// "桥把契约翻成了正确的按钮顺序"，<b>不</b>证明"对话框上真的按这个顺序画出来了、
/// 回车真的落在第一个上" —— 后者只有真机上按一次才知道。
/// </para>
/// </summary>
public sealed class MessageBoxPlatform : IDisposable
{
    /// <summary>
    /// 主文本。落到 <c>NSAlert.MessageText</c>。
    ///
    /// <para>
    /// ⚠️ <b>它不是标题</b>。<c>MessageText</c> 是"对话框正文"那个槽位，
    /// 而本平台<b>根本没有标题槽位</b>（<c>[实测]</c>：<c>NSAlert</c> 的基类是
    /// <c>Foundation.NSObject</c>，不在 <c>NSWindow</c> 链上；它自己的 15 个公开属性里
    /// 也没有 <c>Title</c>）—— 所以契约的 <c>Title</c> 在本平台如实忽略，
    /// 见 <c>MessageBoxHandler.MapTitle</c>。
    /// </para>
    /// </summary>
    public string MessageText { get; internal set; } = string.Empty;

    /// <summary>
    /// 次级文本。落到 <c>NSAlert.InformativeText</c>。
    ///
    /// <para>
    /// ★ <b>本平台是"原生就有次级文本槽位"的三家之一</b>（另两家是 GTK3 的
    /// <c>SecondaryText</c> 与 GTK4 的 <c>Detail</c>）⇒ <see cref="IMessageBox.Detail"/>
    /// 在这里<b>不需要追加到正文之后</b>，而是各占一行、由平台分层排版。
    /// 这也意味着本桥<b>不需要</b> <c>MessageBoxText</c> 那个正文合成的纯函数
    /// （兄弟桥里已有四份逐字副本，本桥<b>不</b>成为第五份）。
    /// </para>
    /// </summary>
    public string InformativeText { get; internal set; } = string.Empty;

    /// <summary>
    /// 图标档位。落到 <c>NSAlert.AlertStyle</c>。
    ///
    /// <para>
    /// ⚠️ <c>NSAlertStyle</c> 只有三档（<c>Warning = 0</c> / <c>Informational = 1</c> /
    /// <c>Critical = 2</c>，<c>[实测]</c>），所以契约的五档图标在这里<b>会撞车</b>：
    /// <c>None</c> 与 <c>Question</c> 都没有对应档位，一律落成 <c>Informational</c>
    /// （<c>None</c> 的后果是"图标撤不掉"）。这是预期的降级，
    /// <b>不做兜底</b>（不自绘图标贴上去）。
    /// </para>
    /// </summary>
    public NSAlertStyle AlertStyle { get; internal set; }

    /// <summary>
    /// 算好的按钮顺序（<b>下标 0 就是默认键</b>）。
    ///
    /// <para>
    /// <b>存顺序而不是存"要调用几次 <c>AddButton</c>"</b>：呈现时才建原生对象，
    /// 映射跑的时候<b>没有</b> <c>NSAlert</c> 可以加按钮，所以映射只能把
    /// "打算按什么顺序加"记下来。<see cref="MessageBoxButtonOrder"/> 刻意只碰 BCL 与 Core 类型，
    /// 于是这一格可以在<b>没有 Apple 运行时</b>的机器上被单元测试逐格断言。
    /// </para>
    /// </summary>
    internal MessageBoxButtonOrder Order { get; set; }

    /// <summary>
    /// 没有需要释放的资源（不持有原生对象，也没有订阅任何事件）。
    ///
    /// <para>
    /// 留着这个方法是<b>为了与其余桥的形状一致</b>：<c>PlatformView</c> 的释放动作
    /// 在每座桥上都指向持有物的 <c>Dispose</c>，这里缺一个的话
    /// <c>CreatePlatformElement</c> 就要写成另一种样子，读的人会以为漏了什么。
    /// （与 WinForms / GTK3 / Wasm / iOS 四桥逐字同款。）
    /// </para>
    /// </summary>
    public void Dispose() { }
}
