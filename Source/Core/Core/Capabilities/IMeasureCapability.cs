using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui;

/// <summary>
/// "把一段内容量成尺寸"的能力契约。<typeparamref name="TSource"/> 是被量的东西
///（文本排版请求、图片源、将来的 SVG 文档……）。
///
/// <para>
/// <b>为什么需要它</b>：文本、图片这类控件的大小由内容决定 —— 父容器（StackPanel 求和、
/// Grid 的 Auto 行列、ScrollViewer 的 ∞ 预测量）都拿子视图的 <c>DesiredSize</c> 当输入，
/// 所以叶子控件必须能上报"内容固有尺寸"。这个尺寸只有平台自己测才准：字体回退链、
/// 字形度量、换行断点、解码器行为都是平台说了算，Core 猜出来的数和平台最终画出来的
/// 永远对不上。于是测量走<b>桥接层注册的同步能力</b>：各桥用自家 API 实现
///（WinForms <c>TextRenderer.MeasureText</c>、Pango、<c>TextView</c>、
/// <c>UILabel.sizeThatFits</c>……），Core 在 <c>GetNaturalSize</c> 里同步调用 ——
/// 平台参与测量，但时序仍归 Core（布局 100% 在 Core 完成、平台照旧只收一个
/// <c>SetFrame</c> 的架构不变）。
/// </para>
///
/// <para>
/// <b>为什么必须同步</b>：Wasm 的 DOM 测量靠 <c>JSImport</c>（同步互操作）也能落在
/// 同一条链上；一旦引入异步上报，八种宿主八种时序，Measure 这条同步链会全部破掉。
/// </para>
///
/// <para>
/// <b>与 handler 的关系</b>：测量能力和对应控件族的 Handler 各管一半 ——
/// handler 负责把属性<b>画</b>到原生控件上，本能力负责把同样的属性<b>量</b>出尺寸。
/// 两者必须消费同一份语义（同一个 <typeparamref name="TSource"/>），
/// 否则"量出来的"和"画出来的"会分家 —— 这是实现方最容易犯的错。
/// 图片一侧还多一条：测量应复用该桥渲染层的解码缓存（量与画同源）。
/// </para>
///
/// <para>
/// <b>可降级</b>：与其它能力同一条兜底规则 —— 宿主没注册时
/// <see cref="ICapability.IsSupported"/> 为 <c>false</c>、
/// <see cref="Measure"/> 返回 <see cref="Size.Zero"/>（不抛）。
/// 此时控件的固有尺寸按 0 处理，行为回到"内容测量阶段之前"：
/// 显式设了宽高就照常显示，没设就塌 0。
/// </para>
///
/// <para>
/// <b>参数为什么是 <c>in</c></b>：能力只<b>消费</b> <typeparamref name="TSource"/>、
/// 不产出它，数学上是逆变的，所以如实声明。
/// </para>
///
/// <para>
/// 平台侧实现类名统一为 <c>TextMeasurer</c> / <c>ImageMeasurer</c>，由命名空间区分平台，
/// 注册点通常写作
/// <c>.UseCapability&lt;IMeasureCapability&lt;TextLayoutRequest&gt;, TextMeasurer&gt;()</c>
///（配合该平台桥接的 using）。工厂在 <c>Build()</c> 内立即执行一次，全局只保留一个实例；
/// 不需要在 UI 线程上构造。
/// </para>
/// </summary>
public interface IMeasureCapability<in TSource> : ICapability
{
    /// <summary>
    /// 按 <paramref name="source"/> 的完整语义量出实际尺寸（逻辑像素，同步）。
    ///
    /// <para>
    /// <b>单位是逻辑像素</b>：实现内部用平台 API 量出设备像素后，必须用与该桥
    /// 密度换算严格互逆的方式转回来（GTK 桥当年 WidthRequest 漏乘 DPI
    /// 导致实测 210×44 vs 140×44 的教训）。
    /// </para>
    ///
    /// <para>
    /// <b>同步、不抛、可重入</b>：本方法在布局（Measure）链上被调用，必须同步返回；
    /// 任何失败（来源不存在、格式不支持、引擎不可用）都返回 <see cref="Size.Zero"/>，
    /// 不许把一次属性赋值变成崩溃。实现方可以按 <typeparamref name="TSource"/> 的
    /// 值相等性自行缓存，但不是必须 —— 调用方已有自己的一层缓存。
    /// </para>
    /// </summary>
    Size Measure(TSource source);
}
