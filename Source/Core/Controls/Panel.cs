using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>
/// 最基础的容器：子视图默认各自填满整个可用区域（后加的盖在上面）。
///
/// 它同时是所有布局容器的基类 —— 布局规则放在 <c>MeasureOverride</c> /
/// <c>ArrangeOverride</c> 里由子类覆盖，<c>StackPanel</c> 就是第一个这样的子类。
/// 这样"装东西"和"怎么摆"是两件事，加新布局不用碰平台代码。
/// </summary>
public class Panel : PointerView, IPanel
{
    private readonly ViewChildrenCollection _children;

    public Panel()
    {
        _children = new ViewChildrenCollection(this);
    }

    public IList<IVirtualView> Children => _children;

    /// <summary>
    /// 容器内侧、围绕其子视图的间隙。默认 <see cref="Thickness.Zero"/>（无内边距）。
    ///
    /// 与 Margin 不同，Padding 是<b>容器本身</b>的属性，必须由容器在 MeasureOverride /
    /// ArrangeOverride 里施加（框架的 Measure / Arrange 入口不遍历子视图，无法像 Margin 那样
    /// 在 View 里自包含完成）。Measure 时把约束先扣掉 Padding 再量子视图，并把 Padding
    /// 加回自身 DesiredSize；Arrange 时把 finalSize 扣掉 Padding 得到 contentRect，子视图在其中布局。
    ///
    /// 允许负值（与 Margin 方案 A 一致，用于重叠布局）；越界的正边距在 Deflate 里被钳到 0。
    /// 同时影响测量与排布，所以失效走 <see cref="View.InvalidateMeasure"/>。
    ///
    /// <para>
    /// <b>为什么是依赖属性</b>：与 <see cref="View.WidthProperty"/> 一样，本框架统一把所有
    /// 可设属性做成依赖属性，于是绑定 / 值继承 / 元数据重写 / <c>PropertyChanged</c> 对每个属性
    /// 都成立。赋相同值不重复失效这一点由 <see cref="BindableObject"/> 的 <c>SetValue</c>
    /// 内建相等比较接管（以前是 setter 里手写 <c>if (field == value) return;</c>）。
    /// 本属性<b>不上映射通道</b>：Padding 在 Core 的 Measure / Arrange 里就已经被扣除，
    /// 平台侧只收一个已算好的 <c>SetFrame</c>，不需要知道 Padding 的存在。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<Panel, Thickness> PaddingProperty =
        BindableProperty<Panel, Thickness>.Create(
            nameof(Padding),
            defaultValue: Thickness.Zero,
            propertyChanged: (p, _, _) => p.InvalidateMeasure());

    /// <inheritdoc cref="PaddingProperty" />
    public Thickness Padding
    {
        get => GetValue(PaddingProperty);
        set => SetValue(PaddingProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var inner = constraint.Deflate(Padding);
        double maxWidth = 0d;
        double maxHeight = 0d;

        foreach (var child in _children)
        {
            if (child is not IView view) continue;

            view.Measure(inner.Width, inner.Height);
            maxWidth = Math.Max(maxWidth, view.DesiredSize.Width);
            maxHeight = Math.Max(maxHeight, view.DesiredSize.Height);
        }

        // 自己显式设了尺寸就用设定的（外层宽 = 设定值，已含 Padding）；没设就按子的最大期望尺寸 + Padding 收缩。
        double w = Width > 0d ? Width : maxWidth + Padding.Horizontal;
        double h = Height > 0d ? Height : maxHeight + Padding.Vertical;
        if (w > constraint.Width) w = constraint.Width;
        if (h > constraint.Height) h = constraint.Height;

        return new Size(w, h);
    }

    protected override void ArrangeOverride(Size finalSize)
    {
        var content = new Rect(
            Padding.Left,
            Padding.Top,
            Math.Max(0d, finalSize.Width - Padding.Horizontal),
            Math.Max(0d, finalSize.Height - Padding.Vertical));

        foreach (var child in _children)
        {
            if (child is not IView view) continue;
            view.Arrange(content);
        }
    }
}
