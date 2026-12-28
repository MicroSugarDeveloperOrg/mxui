namespace MicroSugar.Mxui;

/// <summary>
/// 「能去掉浮层宿主自己那圈描边」的能力声明。
///
/// <para>
/// <b>它管的是宿主的描边，不是内容的边框</b>：八平台的原生浮层里，<b>有的</b>会给自己的
/// 可见表面画一圈描边（GTK3 / GTK4 的 <c>Gtk.Popover</c> 由主题给 1px 线），
/// <b>有的什么都不画</b>（WinUI 的 <c>Popup</c> 是 <c>FrameworkElement</c>、
/// Android 的 <c>PopupWindow</c> 只有内容自己设的 <c>background</c>、Wasm 侧是一个裸 div）。
/// 于是"内容根自己画了一圈 <c>Border</c>"的界面在 GTK 两桥上会多出<b>第二圈线</b>，
/// 与另几个平台对不上。本能力就是那条"去掉宿主描边"的开关 ——
/// 它<b>不</b>干预内容根画的边框（那是 <see cref="IBorderSetter"/> 的事）。
/// </para>
///
/// <para>
/// <b>为什么做成能力接口，而不是往 <see cref="IPopup"/> 里加成员</b>：
/// "宿主自己画不画描边"是平台事实，只有一部分平台有这圈线可去 ——
/// 在 WinUI / Android / Wasm 上这个能力<b>不是降级，而是天然无事可做</b>。
/// 往契约里加成员是破坏性变更（八桥 + 全部测试桩都要同步补），
/// 而能力接口各桥自选 —— 与 <see cref="IPopupBackdropSetter"/> 同一条理由、
/// 同一套「IsXxxSupported + 转发方法」形状。
/// </para>
///
/// <para>
/// <b>为什么框架不干脆一律抹掉宿主描边</b>：那圈线是平台自己的视觉语言
/// （GTK 的 popover 长什么样由主题决定），框架不擅自替用户改写它 ——
/// 与「色键透明必须 opt-in」（见 WinForms 的 <c>PopupExtensions.SetTransparencyKey</c>）
/// 是同一条纪律。<b>不调用本方法 = 不干预</b>，宿主外观原样保留。
/// </para>
///
/// <para>
/// <b>降级边界（写明"做不到"的部分）</b>：只处理描边（<c>border</c>）。
/// 主题画在更深层节点上的装饰、以及浮层的<b>阴影</b>不在范围内 ——
/// 阴影是"轮廓观感"而不是描边，且 macOS / iOS 的原生浮层同样带阴影，
/// 抹掉它反而会让那两处变得不统一。
/// </para>
/// </summary>
public interface IPopupBorderSetter
{
    /// <summary>
    /// 控制浮层宿主自己那圈描边的显隐。
    ///
    /// <para>
    /// <b>实现要求</b>（与 <see cref="IBackgroundSetter"/> 同一套约束）：
    /// <list type="number">
    /// <item>平台视图类型不符时静默返回。</item>
    /// <item>允许被重复调用（同一值重复传入应当是无操作）。</item>
    /// <item>断开连接时把挂上去的样式撤干净 —— 尤其 display 级样式表是全局的，
    /// 只加不摘会污染后来的一切浮层。</item>
    /// <item>
    /// <b>本平台的浮层本来就没有描边时，静默无效果，绝不抛异常。</b>
    /// 降级方式请写进实现的 XML 注释，让"这里做不到"是一句有据可查的结论，
    /// 而不是静默的黑洞。
    /// </item>
    /// </list>
    /// </para>
    /// </summary>
    /// <param name="visible">
    /// <c>true</c> = 保留宿主描边（即主题原样，也是<b>不调用本方法</b>时的状态）；
    /// <c>false</c> = 去掉宿主描边。注意本参数表达的是"宿主那圈线在不在"，
    /// 与内容根画的边框无关。
    /// </param>
    void SetPopupBorderVisible(bool visible);
}
