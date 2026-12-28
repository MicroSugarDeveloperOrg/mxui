using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui;

/// <summary>
/// 线性堆叠容器：子视图沿 <see cref="Orientation"/> 方向依次排列。
///
/// 布局逻辑全部在这里，平台侧不需要知道"堆叠"这件事 —— 它们只接到
/// 一串 <see cref="LayoutCommands.SetFrame"/>，把子视图摆到指定位置即可。
/// 这是整个视觉树设计里最关键的分工：换布局不用碰平台代码。
///
/// <para>对上层暴露 <see cref="IStackPanel"/>，让「能装」(<see cref="IPanel"/>) 与「怎么装」
/// (<see cref="IStackPanel"/>) 在类型层就是两件事 —— 即使现在只由这一个类同时实现，
/// 后续引入 <c>Wrap</c> / <c>Dock</c> / <c>Grid</c> 时各自分接口，
/// 上层就能按 <c>is IStackPanel</c> / <c>is IGrid</c> 精确匹配意图。</para>
/// </summary>
public class StackPanel : Panel, IStackPanel
{
    public static readonly BindableProperty<StackPanel, Orientation> OrientationProperty =
        BindableProperty<StackPanel, Orientation>.Create(nameof(Orientation), defaultValue: Orientation.Vertical);
    public Orientation Orientation
    {
        get => GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    public static readonly BindableProperty<StackPanel, double> SpacingProperty =
        BindableProperty<StackPanel, double>.Create(nameof(Spacing), defaultValue: 0d);
    /// <summary>相邻子视图之间的间距（逻辑像素）。不计入首尾两端。</summary>
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    protected override void OnBindablePropertyValueChanged(
        BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);

        // 方向或间距变了，测量结果就要作废重算。
        // 基类只负责把新值推给 Handler，不会知道这会影响布局。
        if (property == OrientationProperty || property == SpacingProperty)
            InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        bool isVertical = Orientation == Orientation.Vertical;
        var inner = constraint.Deflate(Padding);

        // 主轴上每个子视图都能拿到"剩余"空间（这里不做均分，直接把整段约束传下去）；
        // 交叉轴上受容器约束（已先扣掉 Padding）。
        double mainUsed = 0d;
        double crossMax = 0d;
        int count = 0;

        foreach (var child in Children)
        {
            if (child is not IView view) continue;

            double remaining = isVertical ? inner.Height : inner.Width;
            remaining = Math.Max(0d, remaining - mainUsed - Spacing * count);
            if (isVertical) view.Measure(inner.Width, remaining);
            else view.Measure(remaining, inner.Height);

            var desired = view.DesiredSize;
            mainUsed += isVertical ? desired.Height : desired.Width;
            crossMax = Math.Max(crossMax, isVertical ? desired.Width : desired.Height);
            count++;
        }

        if (count > 1) mainUsed += Spacing * (count - 1);
        if (mainUsed < 0d) mainUsed = 0d;

        // 自己显式设了尺寸就用设定的；没设则按内容（已含子视图 margin）+ Padding 收缩。
        if (isVertical)
        {
            double w = Width > 0d ? Width : crossMax + Padding.Horizontal;
            double h = Height > 0d ? Height : mainUsed + Padding.Vertical;
            if (w > constraint.Width) w = constraint.Width;
            if (h > constraint.Height) h = constraint.Height;
            return new Size(w, h);
        }
        else
        {
            double w = Width > 0d ? Width : mainUsed + Padding.Horizontal;
            double h = Height > 0d ? Height : crossMax + Padding.Vertical;
            if (w > constraint.Width) w = constraint.Width;
            if (h > constraint.Height) h = constraint.Height;
            return new Size(w, h);
        }
    }

    protected override void ArrangeOverride(Size finalSize)
    {
        bool isVertical = Orientation == Orientation.Vertical;
        // 主轴起点含 Padding：整个堆叠从容器内侧开始排。
        double offset = isVertical ? Padding.Top : Padding.Left;

        // StackPanel 的约定：尊重子视图的 DesiredSize，不把它撑成父容器的宽度。
        //
        // 这里 finalSize 是父容器给 StackPanel 自己留的槽 —— 它常常等于全屏 client 宽，
        // 但 StackPanel 的子视图（特别是显式设了 Width/Height 的 Button）报上来的是
        // 自己的期望尺寸。两套尺寸混用，是"按钮变成全宽"的根本原因。
        // 父想拉满某个子视图，去设该子视图的 Width=Auto 或给 StackPanel 一个 Stretch 模式，
        // 不应该在这里偷偷塞。Padding 只把整段堆叠往内侧推（起点 = Padding.*），
        // 不改变"子视图槽位 = 其 DesiredSize"这条约定，因此交叉轴对齐在这里依旧是 no-op，
        // 与对齐设计里的既定决策一致。
        foreach (var child in Children)
        {
            if (child is not IView view) continue;

            var desired = view.DesiredSize;

            if (isVertical)
            {
                // 交叉轴起点 = Padding.Left（整列右移），主轴按 offset 排。
                view.Arrange(new Rect(Padding.Left, offset, desired.Width, desired.Height));
                offset += desired.Height;
            }
            else
            {
                // 交叉轴起点 = Padding.Top（整行下移），主轴按 offset 排。
                view.Arrange(new Rect(offset, Padding.Top, desired.Width, desired.Height));
                offset += desired.Width;
            }

            offset += Spacing;
        }
    }
}
