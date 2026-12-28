using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>
/// 画布容器：子视图按绝对坐标摆放，互不影响、互相不推挤。
///
/// <para>
/// 布局逻辑全部在这里，平台侧不需要知道"画布"这件事 —— 它们只接到
/// 一串 <see cref="LayoutCommands.SetFrame"/>，把子视图摆到指定位置即可。
/// 与 <see cref="StackPanel"/> / <see cref="Grid"/> 同一条分工原则：换布局不用碰平台代码。
/// 8 个平台的容器宿主本来就支持绝对定位（WinUI Canvas 的 Canvas.SetLeft/SetTop、
/// WinForms Panel 的 Location、Android FrameLayout 的 LeftMargin/TopMargin、
/// iOS/macOS 的 Frame、Wasm 的 absolute div），所以其中 6 个直接复用 <c>PanelHandler</c>。
/// </para>
///
/// <para>
/// <b>GTK / GTK4 是例外</b>：它们共用的容器宿主是自研 <c>Layout</c>（父容器统一记账、
/// 在分配阶段落地子元素位置），不适合承载"用户指定的绝对坐标"。这两个平台改为
/// <c>CanvasPanelHandler</c> 直接包原生容器 <c>Gtk.Fixed</c>（<c>Put</c> / <c>Move</c>，
/// 语义与 Canvas 完全对等），不改动 <c>Panel</c> / <c>StackPanel</c> / <c>Grid</c> 的既有路径。
/// 若 <c>Gtk.Fixed</c> 不可用，最后手段是在 <c>Layout.SetFrame</c> 里直接落地位置，而不是塞进 <c>_frames</c> 等父容器分配 ——
/// 那样位置会在父容器下一次分配时被覆盖，表现为"以窗口而非画布为参考系"或控件互相覆盖到看不见。
/// </para>
///
/// <para>
/// 这处例外的根因是 GTK 工具箱本身：它的定位模型是「<b>父容器决定子元素位置</b>」，
/// 两版都没有 <c>child.SetPosition(x, y)</c> 这样的 API。上面那些平台之所以一行就够，
/// 是因为位置都写在<b>子控件自己身上</b>（<c>Location</c> / <c>Canvas.SetLeft</c> /
/// <c>Frame</c> / CSS <c>left</c>）。GTK 桥接侧因此把"接纳一个子元素帧"抽成
/// <c>IGtkFrameHost</c> 能力接口（<c>Layout</c> 与 <c>Gtk.Fixed</c> 适配器都实现它），
/// 控件 handler 只做能力查询、不列举容器类型 —— 第三方新容器只需实现该接口并登记，
/// 现有 handler 无需改动。
/// </para>
///
/// <para>
/// 对上层暴露 <see cref="ICanvas"/>，让「能装」(<see cref="IPanel"/>) 与「怎么装」
/// (<see cref="ICanvas"/>) 在类型层就是两件事 —— 与 <see cref="IStackPanel"/> / <see cref="IGrid"/>
/// 的设计保持一致，上层可以按 <c>is ICanvas</c> 精确匹配布局意图。
/// </para>
///
/// <para>
/// <b>坐标系</b>：原点在画布内容区左上角（即 <see cref="Panel.Padding"/> 内侧），
/// X 向右、Y 向下，单位是逻辑像素。<see cref="SetLeft"/> / <see cref="SetTop"/> 定位的是
/// 子视图<b>含 Margin 的外框</b>左上角（与 WPF 的 Canvas 一致）。
/// </para>
/// </summary>
public class Canvas : Panel, ICanvas, IAttachedPropertyWatcher
{
    // —— 附加属性 ——
    // 和 Grid 的 Row/Column 一样，坐标也存在子视图自己的 BindableObject 字典里。
    // 子视图的 Left/Top 改了，Canvas 没法直接知道，所以走 IAttachedPropertyWatcher：
    // ViewChildrenCollection 在挂子视图时订阅它的 PropertyChanged，
    // 本类看到 LeftProperty/TopProperty 变更就 InvalidateMeasure。
    // 详见 ViewChildrenCollection.Attach 与 IAttachedPropertyWatcher。

    public static readonly BindableProperty<BindableObject, double> LeftProperty =
        BindableProperty.CreateAttached<BindableObject, double>(
            "Left", 0d);

    public static readonly BindableProperty<BindableObject, double> TopProperty =
        BindableProperty.CreateAttached<BindableObject, double>(
            "Top", 0d);

    public static double GetLeft(BindableObject view) => view.GetValue<double>(LeftProperty);

    /// <summary>
    /// 设置子视图左上角的横向坐标，相对画布内容区（Padding 内侧）。原点在左。
    ///
    /// 允许负值（子视图可以有一部分落在画布外的左侧），越界部分<b>按画布的
    /// <see cref="IView.ClipToBounds"/> 处理</b> —— 默认 <c>true</c> 即"越界看不见"。
    /// 这一点和 Margin 允许负值是同一个思路，不做入口拦截。
    ///
    /// <para>
    /// <b>以前这里写的是"越界部分由平台按各自的裁剪行为处理"</b>（2026-09 修正）：
    /// 那句话在当时是如实的 —— 八个平台的默认行为本来就分裂（WinForms / Android / Wasm / GTK3
    /// 裁，GTK4 / WinUI / iOS / macOS 让溢出可见，GTK3 甚至连"裁不裁"都不确定）。
    /// 现在 Core 有明确的裁剪契约了，就<b>不该再让调用者去猜平台</b>：
    /// 越界的可见性由画布自己的 <see cref="IView.ClipToBounds"/> 决定，
    /// 与"画布尺寸怎么算"一样是平台无关的。
    /// </para>
    /// </summary>
    public static void SetLeft(BindableObject view, double left)
    {
        view.SetValue(LeftProperty, left);
    }

    public static double GetTop(BindableObject view) => view.GetValue<double>(TopProperty);

    /// <summary>
    /// 设置子视图左上角的纵向坐标，相对画布内容区（Padding 内侧）。原点在上。
    /// 允许负值，理由同 <see cref="SetLeft"/>。
    /// </summary>
    public static void SetTop(BindableObject view, double top)
    {
        view.SetValue(TopProperty, top);
    }

    // —— 内部 helper：从子视图（任意 IVirtualView）取坐标 ——
    // 与 Grid.ChildRow 等同一套兜底策略：IVirtualView 本身不继承 BindableObject，
    // 但所有控件实现都通过 MxObject → BindableObject。取不到就退回默认值 0。
    private static double ChildLeft(IVirtualView child) =>
        child is BindableObject bo ? GetLeft(bo) : 0d;

    private static double ChildTop(IVirtualView child) =>
        child is BindableObject bo ? GetTop(bo) : 0d;

    /// <summary>
    /// 子视图上 Left/Top 改变时由 INPC 回调到这里。
    /// 两个属性的名字都匹配一次，避免不必要的 InvalidateMeasure。
    /// </summary>
    private void OnChildAttachedPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        var name = e.PropertyName;
        if (name == nameof(LeftProperty).Replace("Property", "")
            || name == nameof(TopProperty).Replace("Property", ""))
        {
            InvalidateMeasure();
        }
    }

    void IAttachedPropertyWatcher.WatchChild(IVirtualView child)
    {
        if (child is BindableObject bo)
            bo.PropertyChanged += OnChildAttachedPropertyChanged;
    }

    void IAttachedPropertyWatcher.UnwatchChild(IVirtualView child)
    {
        if (child is BindableObject bo)
            bo.PropertyChanged -= OnChildAttachedPropertyChanged;
    }

    // ====================================================================
    //  布局算法
    // ====================================================================

    /// <summary>
    /// 测量：<b>画布自身的尺寸不由子视图决定</b> —— 与 WPF / WinUI 的 Canvas 同源。
    ///
    /// <para>
    /// 没显式设 <c>Width</c> / <c>Height</c> 时上报 <see cref="Size.Zero"/>；
    /// 设了就上报设定值（并受父给的约束裁剪）。想让画布有尺寸有两种正经做法：
    /// 显式设尺寸，或让父容器拉伸它（Stretch + 父给的槽位）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不按子视图的包围盒收缩？</b> 坐标是绝对的，一旦让画布尺寸跟着子视图
    /// 坐标走，就会形成「子视图挪一下 → 画布尺寸变 → 触发父容器重排 → 画布拿到新槽位
    /// → 子视图被重新测量」这条回路，而回路里每一步都会再触发一次。
    /// 而且这与 WPF 行为不一致，用户从别处迁过来会踩坑。
    /// </para>
    ///
    /// <para>
    /// 注意这里<b>仍然要测量子视图</b>：子视图自己要知道能占多大（比如文字按钮的自然宽度），
    /// 而 Canvas 的 Arrange 需要它的 <see cref="IView.DesiredSize"/> 来决定槽位尺寸 ——
    /// Measure 不测，DesiredSize 就是上一次的陈旧值。
    /// 测量时给 ∞ 约束，理由同 Grid 的无约束预测量：画布不限制子视图的自然尺寸。
    /// </para>
    /// </summary>
    protected override Size MeasureOverride(Size constraint)
    {
        foreach (var child in Children)
        {
            if (child is not IView view) continue;

            // 给 ∞ 约束测量，与 WPF 的 Canvas 一致 —— 画布不限制子视图的自然尺寸。
            //
            // 这里不能改成"传画布的可用空间"：画布常是 Stretch 的，可用空间就是整屏；
            // 一个没设 Width 的 Button 拿到整屏约束后 DesiredSize 变成整屏宽，
            // 摆到坐标上就成了一条横贯全屏的按钮。∞ 才是"我不限制你"的正确表达。
            //
            // ∞ 本身不会漏出去：Arrange 用的是 DesiredSize，取用前还会经 Safe() 收敛，
            // 而那些能报出 ∞ 的只有内部没有停止条件的自定义视图。
            view.Measure(double.PositiveInfinity, double.PositiveInfinity);
        }

        // 自己显式设了尺寸就用设定的（外层宽，已含 Padding）；没设就是 0。
        // 画布尺寸不由子视图决定，理由见方法注释。
        double w = Width > 0d ? Width : 0d;
        double h = Height > 0d ? Height : 0d;
        if (w > constraint.Width) w = constraint.Width;
        if (h > constraint.Height) h = constraint.Height;

        return new Size(Safe(w), Safe(h));
    }

    /// <summary>
    /// 排布：每个子视图摆到自己 <see cref="LeftProperty"/> / <see cref="TopProperty"/> 指的坐标上。
    ///
    /// <para>
    /// 槽位尺寸取子视图自己的 <see cref="IView.DesiredSize"/>（已含 Margin），
    /// 而不是整块画布 —— 这是本类最关键的一处设计。
    /// 因为 <c>View.ApplyAlignment</c> 的优先级是「显式尺寸 &gt; Stretch 填满槽位 &gt; 取期望值」，
    /// 子视图默认又是 <see cref="HorizontalAlignment.Stretch"/>；如果把整块画布当槽位传下去，
    /// 每个没设尺寸的子视图都会被撑满画布，坐标摆放就完全失去意义了。
    /// 槽位 = DesiredSize 之后，Stretch 撑满的结果恰好等于它自己的期望尺寸，语义正确。
    /// </para>
    ///
    /// <para>
    /// 子视图的位置是 <c>Padding + Left/Top</c>：Padding 把整个坐标系推往内侧，
    /// Left/Top 是相对内容区的偏移。于是 <c>Canvas.SetLeft(btn, 0)</c> 落在
    /// 「Padding 之后」的左上角 —— 画布有内边距时坐标不会被 Padding 吃掉。
    /// </para>
    ///
    /// <para>
    /// 子视图的宽高最终由它自己在 <c>ApplyAlignment</c> 里结算：显式 Dimensions 优先，
    /// 其余按 DesiredSize。本类不重复计算尺寸，只负责给位置。
    /// </para>
    /// </summary>
    protected override void ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            if (child is not IView view) continue;

            var desired = view.DesiredSize;

            view.Arrange(new Rect(
                Padding.Left + ChildLeft(child),
                Padding.Top + ChildTop(child),
                Safe(Math.Max(0d, desired.Width)),
                Safe(Math.Max(0d, desired.Height))));
        }
    }

    /// <summary>
    /// 把 NaN / ∞ 收敛成 0。布局尺寸必须是有限数 —— 一个 ∞ 会顺着 DesiredSize
    /// 传到 Rect 再到平台 SetFrame，而平台侧的 Size 多半不接受它（WinForms 直接抛）。
    /// 与 <c>Grid.Safe</c> 同一策略。
    /// </summary>
    private static double Safe(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0d : v;
}
