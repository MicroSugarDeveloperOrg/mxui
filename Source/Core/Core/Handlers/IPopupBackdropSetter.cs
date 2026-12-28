namespace MicroSugar.Mxui;

/// <summary>
/// 「能给浮层内容之下铺一层平台合成器材质」的能力声明。
///
/// <para>
/// <b>为什么浮层的材质不能像窗口那样直接进契约</b>：<see cref="IWindow.Backdrop"/> 是
/// <see cref="IWindow"/> 上的契约成员，八平台都实现（哪怕只是降级为无操作）。
/// 但浮层不同 —— <see cref="IPopup"/> 的八平台落地里，<b>只有一部分平台</b>的原生浮层
/// 拥有独立的合成目标，"在内容之下铺材质"这件事在那里才有意义。
/// 按框架惯例（见「能力接口保留，各桥自行决定实现深度」），
/// 这类"部分平台才有"的能力<b>做成能力接口，而不是往契约里加成员</b> ——
/// 后者是破坏性变更（八桥 + 全部测试桩都要同步补），而前者各桥自选。
/// </para>
///
/// <para>
/// <b>本能力为什么是"半透明"的正解，而不是"透明"</b>：浮层要能越出宿主窗口边界，
/// 就必然被平台放进自己的顶层窗口（WinUI 的 <c>ShouldConstrainToRootBounds = false</c>
/// 正是如此）。而<b>顶层窗口的"真透明"（逐像素 alpha、透出桌面）在多个平台上是做不到的</b> ——
/// WinUI 3 就是典型：官方明确"默认不支持真正的窗口透明度控制"。
/// 所以浮层能拿到的不是"透明"，而是"<b>半透明的合成器材质</b>"（亚克力 / 云母）。
/// 本能力表达的就是后者。
/// </para>
///
/// <para>
/// <b>★ 一个反直觉但已实测的事实</b>：WinUI 3 的 <c>Popup.SystemBackdrop</c>
/// <b>只在"窗口化"浮层上才真正生效</b>（官方设计文档原文：<i>"This property only has the
/// proper effect when the popup is backed by a separate Composition target. Today that means
/// a windowed popup"</i>）。也就是说 —— <b>恰恰因为浮层被放进了自己的窗口，
/// 半透明材质才可用</b>。若哪天为了"真透明"把浮层改回约束在窗口内，
/// 这条路会一起失效。
/// </para>
///
/// <para>
/// <b>取值复用 <see cref="WindowBackdropKind"/></b>，不另立一套枚举 ——
/// "材质"这个概念在窗口与浮层上是同一件事，两套词汇只会让调用方困惑。
/// 浮层只消费其中的<b>材质子集</b>（<see cref="WindowBackdropKind.Mica"/> /
/// <see cref="WindowBackdropKind.MicaAlt"/> / <see cref="WindowBackdropKind.Acrylic"/> /
/// <see cref="WindowBackdropKind.AcrylicThin"/>）；<see cref="WindowBackdropKind.Solid"/>
/// 与 <see cref="WindowBackdropKind.Transparent"/> 是"窗口表面"才有的概念
/// （浮层要纯色填充请用 <see cref="IView.Background"/>），
/// 传入时与 <see cref="WindowBackdropKind.None"/> 同样处置 —— 撤下材质。
/// </para>
/// </summary>
public interface IPopupBackdropSetter
{
    /// <summary>
    /// 设置浮层的背景材质。
    ///
    /// <para>
    /// <b>实现要求</b>（与 <see cref="IBackgroundSetter"/> 同一套约束）：
    /// <list type="number">
    /// <item>平台视图类型不符时静默返回。</item>
    /// <item>值未变化时不要重建原生材质对象 —— 那会触发无谓的合成开销。</item>
    /// <item>允许被重复调用（同一值重复传入应当是无操作）。</item>
    /// <item>
    /// <b>本平台没有对应材质、或系统不支持该材质时，一律降级为"不铺材质"，
    /// 绝不抛异常。</b>降级方式请写进实现的 XML 注释，
    /// 让"这里做不到"是一句有据可查的结论，而不是静默的黑洞。
    /// </item>
    /// </list>
    /// </para>
    /// </summary>
    /// <param name="kind">
    /// 期望的材质。传 <see cref="WindowBackdropKind.None"/>（或材质子集之外的取值）
    /// 表示撤下材质。
    /// </param>
    void SetPopupBackdrop(WindowBackdropKind kind);
}
