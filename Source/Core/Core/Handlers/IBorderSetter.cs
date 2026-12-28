using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>
/// 「能给自己画一圈边框」的能力声明。
///
/// <para>
/// <b>为什么需要它</b>：理由与 <see cref="IBackgroundSetter"/> 逐条相同 ——
/// <see cref="IBorder.BorderBrush"/> 等属性定义在 <see cref="IBorder"/> 上，
/// 而框架侧拿到的平台视图是无类型的（<see cref="IPlatformView.View"/> 是 <c>object?</c>），
/// <see cref="IViewHandler"/> 这一层无法知道平台视图是 <c>Panel</c>、<c>Canvas</c>
/// 还是 <c>FrameLayout</c>。
/// </para>
///
/// <para>
/// 于是同样采用<b>能力查询</b>而不是类型列举：handler 想支持边框就实现本接口，
/// 框架侧 <c>if (handler is IBorderSetter setter)</c> 一判即可。
/// 没实现就静默不画 —— 属于可降级能力，与 <see cref="IBackgroundSetter"/>、
/// 以及"没注册的 <see cref="LayoutCommands"/> 命令 <c>Invoke</c> 返回 false"是同一种态度。
/// </para>
///
/// <para>
/// <b>为什么不与 <see cref="IBackgroundSetter"/> 合成一个接口</b>：
/// 两者的能力边界在真实平台上并不同步 —— 例如某个 handler 能画背景却画不了圆角边框，
/// 或反过来（GTK 的 <c>Gtk.Fixed</c> 就走 CSS 之外的路）。
/// 合成一个接口会让"我只支持其中一半"无法表达，
/// 被迫实现一个空方法来假装支持。两个接口各自独立，能力矩阵才是诚实的。
/// </para>
///
/// <para>
/// <b>调用时机</b>：本方法会被<b>多个属性各自触发</b>（厚度、画笔、圆角），
/// 因为它们在框架侧是三个独立的映射键。所以实现方必须把三个值<b>一起</b>读出来重画，
/// 而不是各自记一个字段分别处理 —— 否则会出现"改了圆角，但边框用的是上一次的厚度"
/// 这种看起来不可能的状态。推荐做法是在 handler 上留一个
/// <c>ApplyBorder()</c> 私有方法，三个映射委托都调它。
/// </para>
///
/// <para>
/// <b>实现要求</b>：
/// <list type="number">
/// <item>平台视图类型不符时静默返回（本方法可能被非目标类型的 handler 调到）。</item>
/// <item>三个值都没变时不要写原生属性 —— 那会触发无谓的重绘。</item>
/// <item>允许被重复调用（同样的值重复传入应当是无操作）。</item>
/// <item>
/// <b>认不出的 Brush 形态一律降级为"不画边框"，绝不抛异常、也绝不硬画一个近似的东西。</b>
/// 用 <see cref="BrushExtensions.TryGetSolid"/> 可以一次性判定"能不能收敛成纯色"。
/// 本方法的 XML 注释里请写明<b>本平台支持哪些形态与哪些组合</b>
///（特别是"圆角 + 渐变"这类组合），让"这里不支持"是一句有据可查的结论。
/// </item>
/// <item>
/// <b>绝不能抛异常 —— 平台表达不了的值由平台自己降级。</b> 这不是"尽量不要"，
/// 而是本接口的硬约束：边框是纯外观属性，让它把一个属性赋值变成整个应用的崩溃
/// 是不可接受的。这与 <see cref="IBackgroundSetter"/> 的立场完全一致。
/// </item>
/// <item>
/// <b>负厚度与负圆角按 0 处理</b>：框架侧允许负值（用于内嵌等特殊效果，见
/// <see cref="IBorder.BorderThickness"/>），但"画一根负宽的线"在各平台都是未定义行为，
/// 平台侧收敛到"不画"。
/// </item>
/// </list>
/// </para>
/// </summary>
public interface IBorderSetter
{
    /// <summary>
    /// 应用边框。<paramref name="brush"/> 为 <c>null</c> 表示<b>不画边框</b>
    /// （撤下框架画过的边框，交还给平台自身外观）。
    ///
    /// <para>
    /// 三个参数一起传入（而不是各来一个方法）是有意的：平台侧画一根圆角边框
    /// 需要同时知道线宽、颜色、圆角，分三次设置会让中间态可见 ——
    /// 例如"先设了颜色但厚度还是上一次的 5"。
    /// 一次给全，平台就能一次画对。
    /// </para>
    ///
    /// <para>
    /// <paramref name="thickness"/> 与 <paramref name="cornerRadius"/> 是值类型，
    /// 所以这里能如实表达"零厚度"与"零圆角"，不需要可空包装。
    /// </para>
    /// </summary>
    /// <param name="thickness">边框厚度（逻辑像素），四边可不同。已保证非负。</param>
    /// <param name="brush">描边画笔；<c>null</c> = 不画边框。可能是本平台画不了的形态。</param>
    /// <param name="cornerRadius">圆角半径，四角可不同（顺时针）。已保证非负。</param>
    void SetBorder(Thickness thickness, Brush? brush, CornerRadius cornerRadius);
}
