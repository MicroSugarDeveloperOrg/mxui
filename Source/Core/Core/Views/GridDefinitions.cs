using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui;

/// <summary>
/// 网格的一行定义：包含一个 <see cref="GridLength"/> 决定行高。
///
/// 用户用法：
/// <code>
/// grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1)));
/// grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
/// </code>
///
/// <para>
/// <b>行高的下限 / 上限</b>（<see cref="MinHeight"/> / <see cref="MaxHeight"/>，默认 <c>0</c> = 该侧不设）
/// 是"空间不够时谁说了算"的出口。没有下限时，可用高度不足会让 <b>Star 行整体归零</b>
/// （结算里 <c>usable &lt; 0 → 0</c>），而这一行的所有子视图都会踩在同一个 y 上、
/// 尺寸被夹成 0 —— 界面上表现为"控件塌掉 / 互相压住"，且不会有任何报错。
/// 设了 <see cref="MinHeight"/> 之后该行至少占这么高，代价是网格的<b>总高会超出可用空间</b>
/// （内容越界，越界部分看不看得见由父容器的 <c>ClipToBounds</c> 决定）。
/// </para>
///
/// <para>
/// <b>结算顺序</b>：像素行与 Auto 行先取值再钳制；Star 行按权重分完剩余空间后再钳制，
/// 且<b>上限先收、下限后放</b>（同时越界时下限赢，与 <c>IView.MinWidth</c> 同侧）。
/// </para>
///
/// <para>
/// <b>一个已知的简化（有意保留）</b>：Star 的分配只做一趟，钳制发生在分配之后 ——
/// 所以被 <see cref="MaxHeight"/> 压小的行让出来的空间<b>不会</b>再分给别的 Star 行，
/// 那部分会留白。下限侧没有这个问题（它只有"撑大、越界"一种结果）。
/// </para>
/// </summary>
public partial class RowDefinition : BindableObject
{
    public static readonly BindableProperty<RowDefinition, GridLength> HeightProperty =
        BindableProperty<RowDefinition, GridLength>.Create(
            nameof(Height),
            defaultValue: GridLength.Star(1d),
            propertyChanged: (d, _, _) => d.OnMutated?.Invoke());

    /// <summary>行高。</summary>
    public GridLength Height
    {
        get => GetValue(HeightProperty);
        set => SetValue(HeightProperty, value);
    }

    /// <summary>行高下限（逻辑像素）。默认 <c>0</c> = 不设下限。语义与取舍见本类的类型注释。</summary>
    public static readonly BindableProperty<RowDefinition, double> MinHeightProperty =
        BindableProperty<RowDefinition, double>.Create(
            nameof(MinHeight),
            defaultValue: 0d,
            propertyChanged: (d, _, _) => d.OnMutated?.Invoke());

    /// <inheritdoc cref="MinHeightProperty" />
    public double MinHeight
    {
        get => GetValue(MinHeightProperty);
        set => SetValue(MinHeightProperty, value);
    }

    /// <summary>行高上限（逻辑像素）。默认 <c>0</c> = 不设上限。</summary>
    [Data.XamlKeywords(Unlimited = Data.XamlKeywordValue.Zero)]
    public static readonly BindableProperty<RowDefinition, double> MaxHeightProperty =
        BindableProperty<RowDefinition, double>.Create(
            nameof(MaxHeight),
            defaultValue: 0d,
            propertyChanged: (d, _, _) => d.OnMutated?.Invoke());

    /// <inheritdoc cref="MaxHeightProperty" />
    public double MaxHeight
    {
        get => GetValue(MaxHeightProperty);
        set => SetValue(MaxHeightProperty, value);
    }

    /// <summary>由所属 Grid 注入：Height 变了用它触发 Grid 的 InvalidateMeasure。</summary>
    internal Action? OnMutated { get; set; }

    public RowDefinition() { }
    public RowDefinition(GridLength height) => Height = height;
    public RowDefinition(double pixels) : this(GridLength.Pixels(pixels)) { }
}

/// <summary>
/// 网格的一列定义：包含一个 <see cref="GridLength"/> 决定列宽。
/// 下限 / 上限（<see cref="MinWidth"/> / <see cref="MaxWidth"/>）的语义与
/// <see cref="RowDefinition"/> 完全对称，见那里的说明。
/// </summary>
public partial class ColumnDefinition : BindableObject
{
    public static readonly BindableProperty<ColumnDefinition, GridLength> WidthProperty =
        BindableProperty<ColumnDefinition, GridLength>.Create(
            nameof(Width),
            defaultValue: GridLength.Star(1d),
            propertyChanged: (d, _, _) => d.OnMutated?.Invoke());

    /// <summary>列宽。</summary>
    public GridLength Width
    {
        get => GetValue(WidthProperty);
        set => SetValue(WidthProperty, value);
    }

    /// <summary>列宽下限（逻辑像素）。默认 <c>0</c> = 不设下限。</summary>
    public static readonly BindableProperty<ColumnDefinition, double> MinWidthProperty =
        BindableProperty<ColumnDefinition, double>.Create(
            nameof(MinWidth),
            defaultValue: 0d,
            propertyChanged: (d, _, _) => d.OnMutated?.Invoke());

    /// <inheritdoc cref="MinWidthProperty" />
    public double MinWidth
    {
        get => GetValue(MinWidthProperty);
        set => SetValue(MinWidthProperty, value);
    }

    /// <summary>列宽上限（逻辑像素）。默认 <c>0</c> = 不设上限。</summary>
    [Data.XamlKeywords(Unlimited = Data.XamlKeywordValue.Zero)]
    public static readonly BindableProperty<ColumnDefinition, double> MaxWidthProperty =
        BindableProperty<ColumnDefinition, double>.Create(
            nameof(MaxWidth),
            defaultValue: 0d,
            propertyChanged: (d, _, _) => d.OnMutated?.Invoke());

    /// <inheritdoc cref="MaxWidthProperty" />
    public double MaxWidth
    {
        get => GetValue(MaxWidthProperty);
        set => SetValue(MaxWidthProperty, value);
    }

    internal Action? OnMutated { get; set; }

    public ColumnDefinition() { }
    public ColumnDefinition(GridLength width) => Width = width;
    public ColumnDefinition(double pixels) : this(GridLength.Pixels(pixels)) { }
}
