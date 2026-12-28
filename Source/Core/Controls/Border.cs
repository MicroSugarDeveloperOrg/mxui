using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>
/// 带边框的容器：把子视图装在自己的内容区里，并在外框内侧画一圈描边。
///
/// <para>
/// <b>它首先是一个 <see cref="Panel"/></b>：子视图默认各自填满内容区（后加的盖在上面），
/// 与 <see cref="Panel"/> 完全同源。区别只在于它多了一根边框，并在测量与排布时
/// 把边框厚度从内容区里扣掉。
/// </para>
///
/// <para>
/// <b>不需要任何新的平台 handler</b>：八个平台的 <c>ViewHandlerProvider</c> 都按接口匹配
/// （<c>typeof(IPanel).IsAssignableFrom(type)</c>），所以 <c>Border</c> 会自动落到
/// 各平台现有的 <c>PanelHandler</c> 上 —— 容器增删、<c>SetFrame</c>、<see cref="IView.Background"/>
/// 全部继承，平台侧唯一的新增是"画这根线"。
/// </para>
///
/// <para>
/// <b>布局的三段式</b>（这是本类唯一需要仔细看的地方）：
/// <list type="number">
/// <item>外框（父容器分给本控件的槽位，已扣掉 Margin）。</item>
/// <item>去掉 <see cref="IBorder.BorderThickness"/> 与 <see cref="Panel.Padding"/>，得到内容区。</item>
/// <item>子视图在内容区里排布。</item>
/// </list>
/// 于是"边框占地方"这件事在 Core 一次算清，平台侧只收一位 <c>SetFrame</c>。
/// </para>
///
/// <para>
/// <b>为什么内缩必须在这里做、而不能交给平台</b>：平台的 <c>PanelHandler</c> 是
/// <see cref="Panel"/> / <see cref="StackPanel"/> / <see cref="Grid"/> / <see cref="Canvas"/>
/// 共用的一个实现，它只知道"把子视图摆到 SetFrame 说的位置"。
/// 若让平台去理解"这个容器有边框所以要内缩"，就等于把布局知识漏回平台侧 ——
/// 那正是本框架极力避免的（见 <see cref="Canvas"/> 注释里关于 GTK 例外的那段）。
/// </para>
///
/// <para>
/// <b>坐标系</b>：内容区原点在<b>边框内侧再进 Padding</b> 之后的位置。
/// 与 <see cref="Panel.Padding"/> 的既有约定一致，所以嵌套 Border / Panel 时
/// 每一层各自负责自己的内缩，不需要上层换算。
/// </para>
///
/// <para>
/// <b>继承它要注意</b>：本类靠"是 <see cref="Panel"/> 的子类"来复用八个平台的
/// <c>PanelHandler</c>。若把 <see cref="IBorder"/> 也加到 <c>Canvas</c> 上，
/// GTK / GTK4 会因为 Canvas 走的是另一个宿主而静默不画边框 ——
/// 详见 <see cref="IBorder"/> 的"能力边界"一段。
/// </para>
/// </summary>
public class Border : Panel, IBorder
{
    public Border()
    {
    }

    /// <summary>
    /// 边框厚度（逻辑像素）。<b>参与布局</b> —— 厚度变了要重测重排。
    ///
    /// <para>
    /// <b>这里只需要挂 <c>InvalidateMeasure</c>，不需要通知 Handler</b>：
    /// <see cref="MxObject.OnBindablePropertyValueChanged"/> 已经在每次值变更后
    /// 自动调了 <c>Handler?.UpdateValue(property.Name)</c>（见 <c>.MxObject.cs</c>）。
    /// 在这里再写一遍 <c>UpdateValue</c> 会让平台收到两次同样的通知 ——
    /// 这正是 <c>Grid.RowSpacing</c> 那类属性只在回调里写 <c>InvalidateMeasure</c>
    /// 的原因，本类遵循同一写法。
    /// </para>
    ///
    /// <para>
    /// 走 <see cref="BindableProperty"/> 而不是普通字段属性，是为了与
    /// <c>Grid.RowSpacing</c> 这类"改了要重排"的属性保持一致，
    /// 也让将来能从 XAML / 绑定赋值时自动触发失效。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<Border, Thickness> BorderThicknessProperty =
        BindableProperty<Border, Thickness>.Create(
            nameof(BorderThickness),
            defaultValue: Thickness.Zero,
            propertyChanged: (b, _, _) => b.InvalidateMeasure());

    /// <inheritdoc cref="IBorder.BorderThickness" />
    public Thickness BorderThickness
    {
        get => GetValue(BorderThicknessProperty);
        set => SetValue(BorderThicknessProperty, value);
    }

    /// <summary>
    /// 边框描边画笔。默认 <c>null</c> = 不画边框。
    ///
    /// <para>
    /// <b>没有 <c>propertyChanged</c> 回调是有意的</b>：颜色不改变任何尺寸，
    /// 所以不需要 <c>InvalidateMeasure</c>；而通知 Handler 重绘那一步由
    /// <see cref="MxObject.OnBindablePropertyValueChanged"/> 自动完成。
    /// 换句话说，这个属性的"平台侧生效"是零代码的 —— 前提是
    /// <c>BorderMapper</c> 里注册了同名的键（见本类的映射注册说明）。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<Border, Brush?> BorderBrushProperty =
        BindableProperty<Border, Brush?>.Create(
            nameof(BorderBrush),
            defaultValue: null);

    /// <inheritdoc cref="IBorder.BorderBrush" />
    public Brush? BorderBrush
    {
        get => GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    /// <summary>
    /// 圆角半径。同时作用于描边与填充。<b>不参与布局</b> —— 只重绘，理由同 <see cref="BorderBrush"/>。
    /// </summary>
    public static readonly BindableProperty<Border, CornerRadius> CornerRadiusProperty =
        BindableProperty<Border, CornerRadius>.Create(
            nameof(CornerRadius),
            defaultValue: CornerRadius.Zero);

    /// <inheritdoc cref="IBorder.CornerRadius" />
    public CornerRadius CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    /// <summary>
    /// 内容区相对外框的总内缩量 = 边框厚度 + <see cref="Panel.Padding"/>。
    ///
    /// <para>
    /// 抽出来是因为测量与排布两处都要用，而且<b>两处必须用同一个值</b> ——
    /// 一旦这两处算法不一致，症状是"内容区比边框窄一点/宽一点"这种
    /// 肉眼可见但极难归因的错位。集中成一个属性之后，不一致在代码层面就不可能发生。
    /// </para>
    ///
    /// <para>
    /// 负值在 <see cref="Rect.Deflate"/> / <c>Size.Deflate</c> 里被钳到 0，
    /// 所以这里不做拦截 —— 与 <see cref="Panel.Padding"/> 允许负值的既有做法一致。
    /// </para>
    /// </summary>
    private Thickness ContentInset => new(
        BorderThickness.Left + Padding.Left,
        BorderThickness.Top + Padding.Top,
        BorderThickness.Right + Padding.Right,
        BorderThickness.Bottom + Padding.Bottom);

    /// <summary>
    /// 测量：把约束先扣掉边框与内边距，量子视图，再把内缩加回自己的期望尺寸。
    ///
    /// <para>
    /// 与 <see cref="Panel.MeasureOverride"/> 的唯一区别就是那个 <see cref="ContentInset"/> ——
    /// 它同时包含了 <c>Padding</c> 与 <c>BorderThickness</c>。
    /// 除内缩量之外，其余逻辑（显式尺寸优先、取子的最大期望、受父约束裁剪）与基类逐条相同；
    /// 之所以没用"改一个字段复用基类实现"的办法，是因为基类把内缩量写死在
    /// <c>Padding</c> 上了，而边框厚度不该改用户的 <c>Padding</c> 值
    ///（那会让"我设的 Padding 是多少"这件事变得不可信）。
    /// </para>
    ///
    /// <para>
    /// <b>即使 <see cref="BorderBrush"/> 是 <c>null</c> 也照样内缩</b>：
    /// 占位与描边是两件事 —— 用户设了厚度就是"这块地方归边框"，
    /// 至于现在画不画是 <see cref="IBorder.BorderBrush"/> 的事。
    /// 若按"没画笔就不占位"处理，给边框做淡入动画时内容会跳一下。
    /// </para>
    /// </summary>
    protected override Size MeasureOverride(Size constraint)
    {
        var inner = constraint.Deflate(ContentInset);
        double maxWidth = 0d;
        double maxHeight = 0d;

        foreach (var child in Children)
        {
            if (child is not IView view) continue;

            view.Measure(inner.Width, inner.Height);
            maxWidth = Math.Max(maxWidth, view.DesiredSize.Width);
            maxHeight = Math.Max(maxHeight, view.DesiredSize.Height);
        }

        // 自己显式设了尺寸就用设定的（外层宽 = 设定值，已含边框与内边距）；没设就按子的最大期望 + 内缩。
        double w = Width > 0d ? Width : maxWidth + ContentInset.Horizontal;
        double h = Height > 0d ? Height : maxHeight + ContentInset.Vertical;
        if (w > constraint.Width) w = constraint.Width;
        if (h > constraint.Height) h = constraint.Height;

        return new Size(w, h);
    }

    /// <summary>
    /// 排布：子视图摆在<b>边框内侧、再进 Padding</b> 的内容区里。
    ///
    /// <para>
    /// 与 <see cref="Panel.ArrangeOverride"/> 同样只差那个 <see cref="ContentInset"/>。
    /// 内容区的宽高用 <c>Math.Max(0, …)</c> 收敛 —— 外框比内缩量还小时，
    /// 负的内容区尺寸传到平台会让 WinForms 直接抛异常。
    /// </para>
    /// </summary>
    protected override void ArrangeOverride(Size finalSize)
    {
        var content = new Rect(
            ContentInset.Left,
            ContentInset.Top,
            Math.Max(0d, finalSize.Width - ContentInset.Horizontal),
            Math.Max(0d, finalSize.Height - ContentInset.Vertical));

        foreach (var child in Children)
        {
            if (child is not IView view) continue;
            view.Arrange(content);
        }
    }
}
