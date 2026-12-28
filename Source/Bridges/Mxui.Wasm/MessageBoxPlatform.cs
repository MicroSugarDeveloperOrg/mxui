namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// Wasm 桥的平台元素：一个<b>持有物</b>，不是原生对话框对象。
///
/// <para>
/// <b>为什么必须是持有物</b>（与 WinForms 桥同因）：
/// 本平台的入口是 <c>window.alert</c> / <c>window.confirm</c> —— 两个<b>全局函数</b>，
/// 没有实例可持有、也没有对象可配置。于是"配置映射"在这里会全部变成
/// <b>没有可观测结果的空操作</b>，所以必须有一个东西把"将要传进那两个函数的那组实参"
/// 接住。本类型就是这个接住的地方。
/// </para>
///
/// <para>
/// ⚠️ <b>它是"将要传进去的实参"，不是"对话框的当前状态"</b>：
/// 浏览器把两个原语<b>画在自己的界面里</b>，网页既看不到也改不了。
/// 所以探针断言本类型的字段，只能证明"<b>桥把契约翻对了</b>"，
/// <b>不能</b>证明"对话框真的长成那样"—— 后者只有人工看。
/// </para>
///
/// <para>
/// <b>与文件对话框那个持有物的区别</b>：<c>FileDialogPlatform</c> 必须持有一个
/// <b>会被换掉</b>的 <c>&lt;input&gt;</c> 元素（元素用过就得重建），所以它是个"会变的容器"；
/// 本类型<b>没有任何 DOM 元素</b>，只是两个字段 —— <c>alert</c> / <c>confirm</c>
/// 不需要元素，也没有"用过就不能再用"这回事。所以本桥<b>不需要重建、也就不需要重放配置键</b>
/// （与 WinForms / GTK3 两桥同构）。
/// </para>
/// </summary>
public sealed class MessageBoxPlatform : IDisposable
{
    /// <summary>
    /// 要显示的那段正文。<b>已经由 <see cref="MessageBoxText.Compose"/> 合成好</b>
    /// （<c>Message</c> + 空行 + <c>Detail</c>），因为浏览器原语只收一个字符串。
    ///
    /// <para>
    /// 初值是空串而不是 <c>null</c>：本字段是"将要传给 JS 的实参"，
    /// 而 JS 侧收 <c>null</c> 会得到字符串 <c>"null"</c> —— 一个<b>看起来像正文的假正文</b>。
    /// 空串至少是"没有正文"的如实表达。
    /// </para>
    /// </summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// 本次呈现调哪一个原语、以及每个答案翻成什么结果。
    ///
    /// <para>
    /// 由 <c>MessageBoxHandler.MapButtons</c> 从
    /// <see cref="IMessageBox.Buttons"/> 算出。它<b>只读 <c>Buttons</c></b>：
    /// 四个文案属性在本平台如实无落地位（浏览器自绘），<c>DefaultResult</c> 也没有
    /// "默认按钮"这个概念可设 —— 三者都是空映射，不进本结构。
    /// </para>
    /// </summary>
    internal MessageBoxCallPlan Plan { get; set; }

    /// <summary>
    /// 没有要释放的东西。<b>刻意保留</b>这个实现而不是省略接口：
    /// <c>PlatformView&lt;T&gt;</c> 要求一个释放动作，八桥的形状一致便于对照
    /// （GTK3 那个持有物同样是空实现 —— 它的资源由每次呈现时新建/销毁承担）。
    /// </summary>
    public void Dispose()
    {
    }
}
