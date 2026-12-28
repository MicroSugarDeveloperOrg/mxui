namespace MicroSugar.Mxui;

/// <summary>
/// 「能自报原生控件固有尺寸」的能力声明。
///
/// <para>
/// <b>为什么需要它</b>：<see cref="View.GetNaturalSize"/> 是"内容固有尺寸通道"，
/// 文本 / 图片两类控件分别靠 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c> /
/// <c>IMeasureCapability&lt;ImageSource&gt;</c> 拿到尺寸 —— 它们的共同点是
/// <b>Core 手里就拿着内容本身</b>，平台只需要"量一下这个请求"。
/// 按钮不是这样：<c>IButton</c> 只有 <c>Content</c>，<b>没有任何字体 / 内边距属性</b>，
/// "这个按钮看起来多大"由<b>平台主题</b>决定（按钮字体、内边距、最小触摸目标
/// 全在原生控件里）。于是答案只能来自<b>那个原生控件自己</b>。
/// </para>
///
/// <para>
/// <b>为什么是 handler 上的能力标记接口，而不是又一个 capability 契约</b>：
/// capability 的键必须是<b>内容类型</b>。本能力若写成
/// <c>ButtonMeasureRequest</c>，键就是<b>控件类型</b>、会随控件数增长 ——
/// 那正是该设计要消灭的形态。而这里"谁知道答案"是明确的：
/// <b>平台手里就是那个原生控件</b>，所以它属于 handler 侧，形状与
/// <see cref="IBackgroundSetter"/> / <see cref="IForegroundSetter"/> 同族
/// （同一个立场：<b>把"能不能"做成一次能力查询，而不是把"是哪种"做成一次类型枚举</b>）——
/// 框架侧 <c>if (handler is IIntrinsicSizeReporter reporter)</c> 一判即可。
/// </para>
///
/// <para>
/// <b>可降级，不是错误</b>：没实现本接口的 handler ⇒ 框架取不到尺寸 ⇒
/// 控件退回"缺省尺寸按 0"的既有行为。这与
/// <see cref="LayoutCommands"/> 里"没注册的命令 <c>Invoke</c> 返回 <c>false</c>"、
/// 以及 <see cref="IBackgroundSetter"/> "没实现就静默不画"是同一种态度。
/// 反过来，这条降级语义也是<b>各桥可以逐个接入</b>的原因：
/// 未接入的桥行为逐位不变，不存在"半路上尺寸忽大忽小"的中间态。
/// </para>
///
/// <para>
/// <b>实现要求</b>：
/// <list type="bullet">
/// <item><b>必须同步返回、不抛</b> —— 它在 <c>Measure</c> 这条同步链上被调用
/// （与 <c>IMeasureCapability&lt;T&gt;.Measure</c> 是同一条约束，
/// 理由见 <see cref="View.GetNaturalSize"/> 的注释）。</item>
/// <item>控件未就绪、或本平台没有"固有尺寸"这个概念时，<b>返回 <c>false</c></b>，
/// 不要返回一个猜的尺寸 —— 猜出来的值会让 Core 把原生控件塞进一个它容不下的框里，
/// 表现为文字被裁；而"答不出"退回 0 是诚实的。</item>
/// <item>返回<b>逻辑像素（DIP）</b>，不是设备像素 —— 换算归各桥自己的
/// <c>Dpi</c> 层（例如 GTK 的应用像素、WinForms 的物理像素），
/// 与 <see cref="IView.Width"/> / <see cref="IView.Height"/> 同一个口径。</item>
/// </list>
/// </para>
/// </summary>
public interface IIntrinsicSizeReporter
{
    /// <summary>
    /// 量出原生控件的固有尺寸（逻辑像素）。
    ///
    /// <para>
    /// <paramref name="size"/> 只在返回 <c>true</c> 时有意义。返回 <c>false</c>
    /// 表示"本平台 / 本时刻答不出来"，框架会退回"缺省 0"——<b>不是错误</b>。
    /// </para>
    /// </summary>
    bool TryGetIntrinsicSize(out Size size);
}
