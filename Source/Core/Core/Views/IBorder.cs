using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>
/// 「带边框的容器」的意图声明。
///
/// <para>
/// <b>为什么单独一个接口，而不是往 <see cref="IView"/> 上加三个属性</b>：
/// <see cref="ViewHandler.ViewMapper"/> 是八个平台所有 handler 共享的全局上游，
/// 往那里注册的键会无条件作用于每一个视图（窗口、按钮、将来的文本都算），
/// 而"边框"并不是所有视图都真该有的东西 —— 窗口边框属于窗口装饰（见
/// <c>IWindow</c> 的 <c>WindowStyle</c>），按钮则有自己的原生外观。
/// 契约测试把 <c>ViewMapper</c> 的键空间锁成恰好 <c>{ Background }</c> 正是为了拦这类冲动。
/// </para>
///
/// <para>
/// 于是边框的键注册在 <c>Border</c> 自己的 mapper 上（经由 <c>IPanel</c> 这条通道），
/// 按接口匹配即可命中 —— 与 <see cref="IStackPanel"/> / <see cref="IGrid"/> / <see cref="ICanvas"/>
/// 的做法完全一致：<b>把"能装"与"怎么装"在类型层分成两件事</b>。
/// 本接口的角色是把"这个容器还有边框"这件事暴露给上层（可以按 <c>is IBorder</c> 精确匹配），
/// 而不用把 <c>Border</c> 这个具体类型写进用户的判断里。
/// </para>
///
/// <para>
/// <b>边框与背景的分工</b>（这一点决定了平台侧怎么落地）：
/// <list type="bullet">
/// <item><see cref="IView.Background"/> 是<b>填充</b> —— 填满整个外框，画在最底。</item>
/// <item><see cref="BorderBrush"/> 是<b>描边</b> —— 沿着外框内侧画一圈，叠在填充之上。</item>
/// <item>子视图内容永远在最上，且被 <see cref="BorderThickness"/> 内缩（见下）。</item>
/// </list>
/// 这与 <see cref="IWindow.Backdrop"/> 定下的"材质在最底、填充覆盖其上、内容永远在最上"
/// 是同一条 z 序规则在不同层次上的重复。
/// </para>
///
/// <para>
/// <b><see cref="BorderThickness"/> 参与布局，<see cref="BorderBrush"/> 不参与</b>：
/// 这看起来不对称，但正是 WPF 的语义，也是唯一能自洽的选择。
/// 边框<b>占地方</b>（"我这个框有 2px 宽，内容别压到线上"）所以必须内缩内容区；
/// 而"画什么颜色"与"占多宽"无关 —— 把颜色也做成布局输入会让
/// "改个边框颜色触发整棵子树重排"，那是没有意义的开销。
/// 于是分界线是：<b>厚度进布局，颜色与圆角只在绘制时用</b>
///（圆角也不进布局 —— 它裁剪的是外观，不是内容区形状；
/// 这一点与 WPF 一致：圆角不会让内容避让，内容是矩形排布的）。
/// </para>
///
/// <para>
/// <b>内缩在 Core 算，平台只画</b>：这是本框架"布局 100% 在 Core"的直接推论。
/// <c>Border</c> 的 <c>MeasureOverride</c> / <c>ArrangeOverride</c> 把
/// Padding 与 BorderThickness 一起扣掉；平台侧拿到的仍只是一位
/// <c>SetFrame</c>，外加"画一根多宽的线、什么颜色、圆角多少"这个纯绘制指令。
/// 八个平台里没有一个需要知道"边框占布局"这件事。
/// </para>
///
/// <para>
/// <b>能力边界：本接口只被 <c>Border</c> 实现，<c>Canvas</c> 不受支持</b>。
/// 平台侧按容器类型选择 handler，而 <c>Canvas</c> 在 GTK / GTK4 上走的是
/// <b>另一个</b> handler（原生 <c>Gtk.Fixed</c> 宿主，见 <c>CanvasHost</c>）——
/// 那个宿主没实现 <c>IBorderSetter</c>，因为 <c>Gtk.Fixed</c> 是 GTK 原生类型，
/// 既不自己调 <c>gtk_render_background()</c> 也没有可供挂样式的自研绘制钩子，
/// 要用它画边框得把 GTK 那套"自绘背景"的机制整套复刻一遍。
/// </para>
///
/// <para>
/// 所以若将来有人让 <c>Canvas</c> 也实现 <see cref="IBorder"/>，
/// 在 GTK / GTK4 上会<b>静默不画边框</b>（缺键 → <c>Invoke</c> 返回 false，不抛异常）。
/// 这是"平台确实不支持"而<b>不是</b>"该注册而漏了"—— 与
/// <c>LayoutCommands.Insert</c> 在 <c>Gtk.Fixed</c> 上的降级属于同一类。
/// 真要支持，先给这两个 Canvas 宿主补上自绘背景的能力。
/// </para>
/// </summary>
public interface IBorder : IPanel
{
    /// <summary>
    /// 边框厚度（逻辑像素），四边可不同。默认 <see cref="Thickness.Zero"/>（无边框）。
    ///
    /// <para>
    /// <b>参与布局</b>：它像容器内边距（<c>Panel.Padding</c>）一样吃掉容器的内侧空间，
    /// 子视图被摆在内缩后的内容区里。所以厚度改变会导致重测重排
    /// （<c>InvalidateMeasure</c>），这与 <see cref="BorderBrush"/> 只重绘是不同的。
    /// </para>
    ///
    /// <para>
    /// 允许负值（与 <see cref="Thickness"/> 一致，用于做内嵌/重叠这类特殊效果）；
    /// 越界值在布局计算里被钳制，不会把内容区算成负数。
    /// </para>
    ///
    /// <para>
    /// <b>与容器内边距的叠加顺序</b>：两者都向内收缩，最终内容区是
    /// <c>外框 − Padding − BorderThickness</c>。也就是说 Padding 是在边框<b>内侧</b>再留一圈空，
    /// 这与 WPF 的 <c>Border.Padding</c> 语义一致（先边框、再内边距、最后内容）。
    /// </para>
    /// </summary>
    Thickness BorderThickness { get; set; }

    /// <summary>
    /// 边框的描边画笔。默认 <c>null</c> = <b>不画边框</b>。
    ///
    /// <para>
    /// <b>默认值是 <c>null</c> 而不是"黑色"</b>：与 <see cref="IView.Background"/> 同一个理由 ——
    /// 框架只在用户显式设了值时才去写平台。若默认成某个具体颜色，
    /// 一个不做任何设置的 <c>Border</c> 会凭空多出一圈黑边，
    /// 而那显然不是用户要的（他可能只是想要一个能设圆角的容器）。
    /// </para>
    ///
    /// <para>
    /// <b>"设了 <see cref="BorderThickness"/> 却没设 <see cref="BorderBrush"/>"是合法的组合</b>，
    /// 含义是"这块地方留给边框，但先不画"—— 用于占位与动画过渡，框架不擅自补一个默认颜色。
    /// 反过来"设了颜色但厚度是 0"也不画 —— 零宽的线画不出来。
    /// </para>
    ///
    /// <para>
    /// <b>不参与布局</b>：改颜色只触发重绘，不触发重测（理由见接口注释）。
    /// </para>
    /// </summary>
    Brush? BorderBrush { get; set; }

    /// <summary>
    /// 边框与背景的圆角半径，四角可不同（顺时针：左上 / 右上 / 右下 / 左下）。
    /// 默认 <see cref="CornerRadius.Zero"/>（直角）。
    ///
    /// <para>
    /// <b>同时作用于描边与填充</b>：圆角若只作用于边框而背景仍是方的，
    /// 就会在四个角露出方块（"圆角边框 + 直角背景"是视觉上明显错误的组合）。
    /// 所以平台侧落地时必须让两者用同一个圆角 —— 这也是为什么圆角归本接口管，
    /// 而不是归 <see cref="IView.Background"/> 管：它约束的是这两者之间的关系。
    /// </para>
    ///
    /// <para>
    /// <b>不参与布局</b>：圆角裁剪的是外观而非内容区形状 —— 内容仍是按矩形排布的
    /// （与 WPF 一致，WPF 的 <c>CornerRadius</c> 也不会让子元素避让圆角）。
    /// 所以改圆角只重绘、不重测。
    /// </para>
    ///
    /// <para>
    /// <b>能力缺口（有意保留）</b>：圆角非 0 时很多平台无法再用"原生填充色"那条路 ——
    /// WinForms 的 <c>BackColor</c> 画不出圆角，必须切到自绘。
    /// 各平台 handler 的注释里写明了本平台在"圆角 + 渐变"这类组合上的实际能力边界。
    /// 平台表达不了的组合降级为方角，<b>绝不抛异常</b>（与
    /// <see cref="IBackgroundSetter"/> 的硬约束一致）。
    /// </para>
    /// </summary>
    CornerRadius CornerRadius { get; set; }
}
