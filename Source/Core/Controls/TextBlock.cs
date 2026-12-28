using System;

using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui;

/// <summary>
/// 静态文本：native 映射路线的只读文字控件（意图接口见 <see cref="ITextBlock"/>）。
///
/// <para>
/// <b>尺寸语义</b>：显式设了 <c>Width</c>/<c>Height</c> 就按叶子控件的通用规则走
/// （显式值夹约束，见 <see cref="View.GetNaturalSize"/>）；<b>没设的那一维</b>经
/// <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c> 用平台文本引擎量出来 —— 这是本类对
/// <see cref="View.GetNaturalSize"/> 通道的首次使用。由此 StackPanel 里不再塌 0、
/// Grid 的 Auto 行列能吃到文字的真实宽高、ScrollViewer 的 ∞ 预测量也成立。
/// </para>
///
/// <para>
/// <b>测量与缓存</b>：测量的输入是一个 <see cref="TextLayoutRequest"/>
/// （文字 + 样式 + 约束宽 + 全部排版属性），它同时是缓存键 —— 请求没变就复用上次结果，
/// <b>任何</b>文本属性变了都会产生新的请求键，自动重测（属性的 <c>propertyChanged</c>
/// 只负责 <see cref="View.InvalidateMeasure"/> 把布局标脏，重测本身由键相等性驱动）。
/// 平台侧还可以在 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c> 实现里再缓存一层。
/// </para>
///
/// <para>
/// <b>降级</b>：应用没注册 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>（或测试环境还没 Build）时，
/// 固有尺寸按 0 处理，行为回到"文本阶段之前"——显式尺寸照常，缺省即 0。
/// </para>
///
/// <para>
/// <b>文字色/字体都是"不干预"语义</b>：<see cref="IForeground.Foreground"/> 默认 <c>null</c>、
/// <see cref="TextStyle"/> 默认使用应用字族，未配置时保留平台默认字体 —— 与 <see cref="Button"/> 同一立场，
/// 不写平台属性就保留原生主题观感。
/// </para>
/// </summary>
public class TextBlock : View, ITextBlock
{
    // —— 文本属性 ——

    /// <summary>
    /// 显示的文字。默认 <c>null</c>。
    /// <see cref="TextLayoutRequest"/> 不收 null，测量时会按空串处理。
    /// </summary>
    public static readonly BindableProperty<TextBlock, string?> TextProperty =
        BindableProperty<TextBlock, string?>.Create(
            nameof(Text),
            defaultValue: null,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="TextProperty" />
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>
    /// 文字的排版样式。默认 <c>new FontDescriptor()</c>（应用默认字族；未配置时保留平台字体）。
    /// 置 <c>null</c> 会抛 <see cref="ArgumentNullException"/> —— "无字体"不是合法请求，
    /// 显式 FontFamily.System 可退出应用默认字族。
    /// </summary>
    public static readonly BindableProperty<TextBlock, FontDescriptor> TextStyleProperty =
        BindableProperty<TextBlock, FontDescriptor>.Create(
            nameof(TextStyle),
            defaultValue: new FontDescriptor(),
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="TextStyleProperty" />
    public FontDescriptor TextStyle
    {
        get => GetValue(TextStyleProperty);
        set => SetValue(TextStyleProperty,
            value ?? throw new ArgumentNullException(nameof(value)));
    }

    // —— 排版属性（全部 AffectsMeasure：变更只标脏布局，重测由请求键相等性驱动）——

    /// <summary>换行策略。默认 <see cref="TextLayoutWrapping.NoWrap"/>。</summary>
    public static readonly BindableProperty<TextBlock, TextLayoutWrapping> WrappingProperty =
        BindableProperty<TextBlock, TextLayoutWrapping>.Create(
            nameof(Wrapping),
            defaultValue: TextLayoutWrapping.NoWrap,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="WrappingProperty" />
    public TextLayoutWrapping Wrapping
    {
        get => GetValue(WrappingProperty);
        set => SetValue(WrappingProperty, value);
    }

    /// <summary>约束宽度内的水平对齐。默认 <see cref="TextLayoutAlignment.Start"/>。</summary>
    public static readonly BindableProperty<TextBlock, TextLayoutAlignment> TextAlignmentProperty =
        BindableProperty<TextBlock, TextLayoutAlignment>.Create(
            nameof(TextAlignment),
            defaultValue: TextLayoutAlignment.Start,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="TextAlignmentProperty" />
    public TextLayoutAlignment TextAlignment
    {
        get => GetValue(TextAlignmentProperty);
        set => SetValue(TextAlignmentProperty, value);
    }

    /// <summary>内容超宽（或超行数）时的省略方式。默认 <see cref="TextLayoutTrimming.None"/>。</summary>
    public static readonly BindableProperty<TextBlock, TextLayoutTrimming> TrimmingProperty =
        BindableProperty<TextBlock, TextLayoutTrimming>.Create(
            nameof(Trimming),
            defaultValue: TextLayoutTrimming.None,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="TrimmingProperty" />
    public TextLayoutTrimming Trimming
    {
        get => GetValue(TrimmingProperty);
        set => SetValue(TrimmingProperty, value);
    }

    /// <summary>段落方向。默认 <see cref="TextLayoutDirection.Auto"/>。</summary>
    public static readonly BindableProperty<TextBlock, TextLayoutDirection> DirectionProperty =
        BindableProperty<TextBlock, TextLayoutDirection>.Create(
            nameof(Direction),
            defaultValue: TextLayoutDirection.Auto,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="DirectionProperty" />
    public TextLayoutDirection Direction
    {
        get => GetValue(DirectionProperty);
        set => SetValue(DirectionProperty, value);
    }

    /// <summary>最大可见行数，<c>null</c> 表示不限。默认 <c>null</c>。</summary>
    public static readonly BindableProperty<TextBlock, int?> MaxLinesProperty =
        BindableProperty<TextBlock, int?>.Create(
            nameof(MaxLines),
            defaultValue: null,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="MaxLinesProperty" />
    public int? MaxLines
    {
        get => GetValue(MaxLinesProperty);
        set => SetValue(MaxLinesProperty, value);
    }

    /// <summary>显式行盒高度（逻辑像素），<c>null</c> 表示用字体原生行高。默认 <c>null</c>。</summary>
    public static readonly BindableProperty<TextBlock, double?> LineHeightProperty =
        BindableProperty<TextBlock, double?>.Create(
            nameof(LineHeight),
            defaultValue: null,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="LineHeightProperty" />
    public double? LineHeight
    {
        get => GetValue(LineHeightProperty);
        set => SetValue(LineHeightProperty, value);
    }

    /// <summary>BCP-47 语言偏好，<c>null</c> 表示交给平台。默认 <c>null</c>。</summary>
    public static readonly BindableProperty<TextBlock, string?> LanguageProperty =
        BindableProperty<TextBlock, string?>.Create(
            nameof(Language),
            defaultValue: null,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="LanguageProperty" />
    public string? Language
    {
        get => GetValue(LanguageProperty);
        set => SetValue(LanguageProperty, value);
    }

    // —— 前景色 ——

    /// <summary>
    /// 文字颜色。默认 <c>null</c> = <b>不干预</b>（保留平台主题前景色），
    /// 语义与 <see cref="Button.Foreground"/> 完全一致 —— 两条完整的理由
    /// （为什么是 <see cref="Media.Color"/> 不是 Brush、为什么不在 <see cref="IView"/> 上）
    /// 都写在 <see cref="IForegroundSetter"/> 与 <see cref="IButton.Foreground"/> 的注释里。
    ///
    /// <para>
    /// <b>不需要 <c>propertyChanged</c> 回调</b>：颜色不改变布局尺寸，
    /// 通知 Handler 由 <see cref="MxObject.OnBindablePropertyValueChanged"/> 自动完成。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<TextBlock, Media.Color?> ForegroundProperty =
        BindableProperty<TextBlock, Media.Color?>.Create(
            nameof(Foreground),
            defaultValue: null);

    /// <inheritdoc cref="ForegroundProperty" />
    public Media.Color? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    // —— 测量 ——

    /// <summary>上次测量的请求（缓存键）。</summary>
    TextLayoutRequest? _lastRequest;

    /// <summary>上次测量的结果。仅当 <see cref="_lastRequest"/> 匹配时有效。</summary>
    Size _lastMeasured;

    /// <summary>
    /// 内容固有尺寸：<b>显式尺寸优先</b>，缺哪一维才用平台文本引擎量哪一维。
    ///
    /// <para>
    /// 测量的约束宽这样取：<see cref="Wrapping"/> 为 <see cref="TextLayoutWrapping.NoWrap"/>
    /// 时给 <see cref="Size.Infinite"/>（自然宽 = 一整行排开的宽度，横向自动撑开）；
    /// 为 <see cref="TextLayoutWrapping.Wrap"/> 时给约束宽（无约束时退化为自然宽，
    /// 与 Grid ∞ 预测量下的 star-as-auto 同一姿态）。显式设了 <see cref="View.Width"/>
    /// 则一律以它为准（换行按显式宽走）。
    /// </para>
    /// </summary>
    protected override Size GetNaturalSize(Size constraint)
    {
        // 显式尺寸都在时不需要平台测量 —— 与叶子默认语义完全一致
        if (Width > 0 && Height > 0)
            return base.GetNaturalSize(constraint);

        var measurer = MxuiApplication.IsInitialized
            ? MxuiApplication.SharedApplication.Capabilities.Get<IMeasureCapability<TextLayoutRequest>>()
            : null;
        if (measurer is null || !measurer.IsSupported)
            return base.GetNaturalSize(constraint);

        var measured = MeasureText(constraint, measurer);

        double w = Width > 0 ? Math.Min(Width, constraint.Width) : measured.Width;
        double h = Height > 0 ? Math.Min(Height, constraint.Height) : measured.Height;
        return new Size(w, h);
    }

    /// <summary>
    /// 组装测量请求并调平台测量（带单槽缓存，见类注释）。
    /// 返回的尺寸<b>不含 Margin</b> —— 本类是叶子，Margin 由 <see cref="View.Measure"/> 统一加回。
    /// </summary>
    Size MeasureText(Size constraint, IMeasureCapability<TextLayoutRequest> measurer)
    {
        double widthConstraint =
            Width > 0 ? Width
            : Wrapping == TextLayoutWrapping.Wrap ? constraint.Width
            : Size.Infinite.Width;

        var request = new TextLayoutRequest(
            Text ?? string.Empty,
            TextStyle,
            new Size(widthConstraint, Size.Infinite.Height),
            Wrapping,
            TextAlignment,
            Trimming,
            Direction,
            MaxLines,
            LineHeight,
            Language);

        if (_lastRequest is not null && _lastRequest.Equals(request))
            return _lastMeasured;

        // 测量契约：同步、不抛（见 IMeasureCapability<TextLayoutRequest>.Measure）。
        // 这里不 try —— 契约破了的实现应当响亮地暴露，而不是被吞掉。
        var size = measurer.Measure(request);
        _lastRequest = request;
        _lastMeasured = size;
        return size;
    }
}
