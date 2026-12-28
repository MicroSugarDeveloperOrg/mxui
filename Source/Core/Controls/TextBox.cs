using System;

using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui;

/// <summary>
/// 单行文本输入：native 映射路线的编辑控件（意图接口见 <see cref="ITextBox"/>）。
///
/// <para>
/// <b>Text 的两条写路径与防回环闸门</b>（本类的核心，契约见 <see cref="ITextBox"/>）：
/// <list type="number">
/// <item><b>用户程序化赋值</b> → 常规下发平台（值变了才转发，由基类闸门保证）；</item>
/// <item><b>平台输入回灌</b>（<see cref="OnTextChanged"/>）→ 置
/// <see cref="_applyingFromPlatform"/> 闸门后赋值，
/// <see cref="OnBindablePropertyValueChanged"/> 对该趟的 Text 变更<b>不调 base</b>
/// —— 不下发回平台，否则 Core → 平台 → Core 成死循环。</item>
/// </list>
/// 这与 <see cref="ScrollViewer"/> 的偏移通道逐行同构（它的契约测试是本类的模板）。
/// <see cref="TextChanged"/> 事件在<b>闸门退出之后</b>触发 —— 订阅方在回调里改
/// <see cref="Text"/> 走第 ① 条路，正常下发。
/// </para>
///
/// <para>
/// <b>尺寸语义</b>：显式设了 Width/Height 就按叶子通用规则；未设时高度 = 单行行高
///（用 <c>"Mg"</c> 兜底量出，与自绘 <c>DrawingTextBox</c> 同一先例）、
/// 宽度 = max(Text, Placeholder) 的自然宽 —— Text 变更会触发重测，
/// 于是 Auto 行/Auto 列能吃到输入框的真实大小。
/// </para>
///
/// <para>
/// <b>降级</b>：应用没注册 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c> 时固有尺寸按 0 处理
///（与 <see cref="TextBlock"/> 同一条）。
/// </para>
/// </summary>
public partial class TextBox : View, ITextBox, Input.ITextInputTarget, Input.ITextInputKeyboardOptions, Input.ITextInputActionTarget, Input.ITextInputReturnCommandSource
{
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (Handler is Input.IKeyboardCompositionSource { IsComposing: true }) e.IsComposing = true;
        ProcessPreeditKey(e, true); if (e.Handled) return;
        e.IsComposing |= _softwarePreedit.Length != 0;
        e.IsTextInputReserved |= Input.KeyboardCommandPolicy.IsEditorKey(e);
        base.OnKeyDown(e);
        if (!e.Handled && !e.IsComposing && e.Key == Input.Key.Return && e.Modifiers == Input.ModifierKeys.None && EffectiveReturnKey != Input.TextInputReturnKey.Default)
        { e.Handled = true; if (!e.IsRepeat) PerformTextInputAction(EffectiveReturnKey); }
        if (IsUnboundPlatformEditingKey(e)) e.Handled = true;
    }
    public override void OnKeyUp(KeyEventArgs e)
    { ProcessPreeditKey(e, false); if (!e.Handled) base.OnKeyUp(e); }
    public TextBox()
    {
        // 文字输入是焦点控件：Tab 能走到、点击能聚焦（Button 构造器同一条注释）。
        Focusable = true;
        GotFocus += (_, _) => Handler?.UpdateValue(nameof(UseSystemSoftKeyboard));
    }

    // —— 文本属性 ——

    /// <summary>输入框的文本。默认 <c>null</c>（空）。双向属性（见类型注释的防回环闸门）。</summary>
    public static readonly BindableProperty<TextBox, string?> TextProperty =
        BindableProperty<TextBox, string?>.Create(
            nameof(Text),
            defaultValue: null,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="TextProperty" />
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>内容为空时显示的占位提示。默认 <c>null</c>。
    /// 影响自然宽（宽度要包住占位提示），所以 AffectsMeasure。</summary>
    public static readonly BindableProperty<TextBox, string?> PlaceholderProperty =
        BindableProperty<TextBox, string?>.Create(
            nameof(Placeholder),
            defaultValue: null,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="PlaceholderProperty" />
    public string? Placeholder
    {
        get => GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <summary>只读态。默认 <c>false</c>（语义见 <see cref="ITextBox.IsReadOnly"/>）。不改布局。</summary>
    public static readonly BindableProperty<TextBox, bool> IsReadOnlyProperty =
        BindableProperty<TextBox, bool>.Create(
            nameof(IsReadOnly),
            defaultValue: false);

    /// <inheritdoc cref="IsReadOnlyProperty" />
    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>密码模式。默认 <c>false</c>（语义见 <see cref="ITextBox.IsPassword"/>）。不改布局。</summary>
    public static readonly BindableProperty<TextBox, bool> IsPasswordProperty =
        BindableProperty<TextBox, bool>.Create(
            nameof(IsPassword),
            defaultValue: false);

    /// <inheritdoc cref="IsPasswordProperty" />
    public bool IsPassword
    {
        get => GetValue(IsPasswordProperty);
        set => SetValue(IsPasswordProperty, value);
    }

    /// <summary>可输入的最大字符数。默认 0 = 不限（语义见 <see cref="ITextBox.MaxLength"/>）。不改布局。</summary>
    public static readonly BindableProperty<TextBox, int> MaxLengthProperty =
        BindableProperty<TextBox, int>.Create(
            nameof(MaxLength),
            defaultValue: 0);

    /// <inheritdoc cref="MaxLengthProperty" />
    public int MaxLength
    {
        get => GetValue(MaxLengthProperty);
        set => SetValue(MaxLengthProperty, value);
    }

    /// <summary>约束宽度内的水平对齐。默认 <see cref="TextLayoutAlignment.Start"/>。不改布局。</summary>
    public static readonly BindableProperty<TextBox, TextLayoutAlignment> TextAlignmentProperty =
        BindableProperty<TextBox, TextLayoutAlignment>.Create(
            nameof(TextAlignment),
            defaultValue: TextLayoutAlignment.Start);

    /// <inheritdoc cref="TextAlignmentProperty" />
    public TextLayoutAlignment TextAlignment
    {
        get => GetValue(TextAlignmentProperty);
        set => SetValue(TextAlignmentProperty, value);
    }

    /// <summary>
    /// 输入文字的排版样式。默认 <c>new FontDescriptor()</c>（应用默认字族；未配置时保留平台字体）。
    /// 置 <c>null</c> 会抛 <see cref="ArgumentNullException"/>（与 <see cref="TextBlock.TextStyle"/> 同一条）。
    /// </summary>
    public static readonly BindableProperty<TextBox, FontDescriptor> TextStyleProperty =
        BindableProperty<TextBox, FontDescriptor>.Create(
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

    // —— 前景色 ——

    /// <summary>
    /// 输入文字颜色。默认 <c>null</c> = <b>不干预</b>（保留平台主题前景色），
    /// 语义与 <see cref="Button.Foreground"/> / <see cref="TextBlock.Foreground"/> 完全一致。
    /// </summary>
    public static readonly BindableProperty<TextBox, Media.Color?> ForegroundProperty =
        BindableProperty<TextBox, Media.Color?>.Create(
            nameof(Foreground),
            defaultValue: null);

    /// <inheritdoc cref="ForegroundProperty" />
    public Media.Color? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    // —— 防回环闸门 ——

    /// <summary>
    /// true = 当前这次 Text 赋值是平台回灌进来的，<b>不要再下发给平台</b>。
    /// 没有它就形成 Core → 平台 → Core 死循环（<see cref="ScrollViewer"/> 的
    /// 同名字段是本闸门的出处，注释也在这里留一份出处指引）。
    /// </summary>
    bool _applyingFromPlatform;

    /// <summary>
    /// 平台回灌入口：接受平台的最终值（原样接受，见 <see cref="TextChangedEventArgs"/>），
    /// 闸门内赋值（不回发），事件在闸门外触发。
    /// </summary>
    public void OnTextChanged(TextChangedEventArgs? e)
    {
        // null 容错（与 Button.OnClick 同一条立场）：用当前文本补一份完整参数，
        // 让订阅方永远拿到非 null 的 e。
        if (e is null) e = new TextChangedEventArgs(Text ?? string.Empty);
        if (_restoringPreeditText is { } restoring && e.Text == restoring) return;
        if (!Input.TextCompositionKeys.IsOutput(this))
        {
            if (ContinueNativePreedit(e.Text)) return;
            var hadPreedit = Input.TextCompositionKeys.IsActive(this);
            Input.TextCompositionKeys.CancelExternal(this);
            if (hadPreedit && e.Text == (Text ?? string.Empty)) return;
        }

        try
        {
            _applyingFromPlatform = true;
            Text = e.Text;
        }
        finally
        {
            _applyingFromPlatform = false;
        }

        TextChanged?.Invoke(this, e);
    }

    /// <inheritdoc cref="ITextBox.TextChanged" />
    public event EventHandler<TextChangedEventArgs>? TextChanged;

    /// <summary>
    /// 变更闸门（ScrollViewer 同款）：回灌路径下的 Text 变更<b>不调 base</b> ——
    /// 平台自己刚刚才是源头，再写回去是无谓的往返（也防死循环）。
    /// 其余属性（或非回灌路径）照常由基类逐键转发。
    /// </summary>
    protected override void OnBindablePropertyValueChanged(
        BindableProperty property, object? oldValue, object? newValue)
    {
        if (property == TextProperty && !_applyingFromPlatform && !Input.TextCompositionKeys.IsOutput(this)) Input.TextCompositionKeys.CancelExternal(this);
        if (_applyingFromPlatform && property == TextProperty) return;

        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
    }

    // —— 测量 ——

    /// <summary>
    /// 内容固有尺寸：显式尺寸优先；缺哪一维才量哪一维。
    /// 高度 = 单行行高（用 <c>"Mg"</c> 兜底量出 —— 行高只由字体决定，空输入框也有有效行高）；
    /// 宽度 = max(Text, Placeholder) 的自然宽（输入框要容得下已有内容与占位提示）。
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

        // 行高：只由 TextStyle 决定 —— "Mg" 是带升部/降部的稳定兜底（空串行高为 0）。
        var heightSize = MeasureCached(ref _lastHeightRequest, ref _lastHeightMeasured,
            measurer, "Mg", TextStyle);

        // 宽度：已有内容与占位提示里较宽的那份（两者互斥出现时就是它自己）。
        double width = 0;
        if (Text is { } text && text.Length > 0)
            width = MeasureCached(ref _lastTextRequest, ref _lastTextMeasured,
                measurer, text, TextStyle).Width;
        if (Placeholder is { } placeholder && placeholder.Length > 0)
            width = Math.Max(width, MeasureCached(ref _lastPlaceholderRequest, ref _lastPlaceholderMeasured,
                measurer, placeholder, TextStyle).Width);

        double w = Width > 0 ? Math.Min(Width, constraint.Width) : width;
        double h = Height > 0 ? Math.Min(Height, constraint.Height) : heightSize.Height;
        return new Size(w, h);
    }

    // 三个单槽缓存（TextBlock 同款模式，键 = TextLayoutRequest 相等性）：
    // 行高一项、Text 宽一项、Placeholder 宽一项 —— 三者键互不相干，分槽才不互相踢。
    TextLayoutRequest? _lastHeightRequest;
    Size _lastHeightMeasured;
    TextLayoutRequest? _lastTextRequest;
    Size _lastTextMeasured;
    TextLayoutRequest? _lastPlaceholderRequest;
    Size _lastPlaceholderMeasured;

    /// <summary>单槽缓存测量：请求键相等就复用上次结果。NoWrap、无宽约束 —— 单行自然尺寸
    ///（行高/省略/对齐不属于输入框的自然尺寸语义）；返回的尺寸不含 Margin。</summary>
    static Size MeasureCached(ref TextLayoutRequest? lastRequest, ref Size lastMeasured,
        IMeasureCapability<TextLayoutRequest> measurer, string text, FontDescriptor style)
    {
        var request = new TextLayoutRequest(
            text,
            style,
            Size.Infinite,
            TextLayoutWrapping.NoWrap);

        if (lastRequest is not null && lastRequest.Equals(request))
            return lastMeasured;

        var size = measurer.Measure(request);
        lastRequest = request;
        lastMeasured = size;
        return size;
    }
}
