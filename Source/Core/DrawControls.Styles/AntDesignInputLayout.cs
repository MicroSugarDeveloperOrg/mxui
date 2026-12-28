using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Optional Input appearance and affix arrangement. Editing and shared text geometry remain in DrawingTextBox.</summary>
public sealed class AntDesignInputLayout : DrawingPanel, IDrawingInputPolicyTracking
{
    public Type InputPolicyStateOwner => typeof(AntDesignInputLayout);
    protected override Type? LayoutInkBoundsOwner => typeof(AntDesignInputLayout);
    public static readonly BindableProperty<AntDesignInputLayout, InputSize> SizeProperty = BindableProperty<AntDesignInputLayout, InputSize>.Create(nameof(Size), InputSize.Medium);
    public InputSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public static readonly BindableProperty<AntDesignInputLayout, InputVariant> VariantProperty = BindableProperty<AntDesignInputLayout, InputVariant>.Create(nameof(Variant), InputVariant.Outlined);
    public InputVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public static readonly BindableProperty<AntDesignInputLayout, InputStatus> StatusProperty = BindableProperty<AntDesignInputLayout, InputStatus>.Create(nameof(Status), InputStatus.None);
    public InputStatus Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public static readonly BindableProperty<AntDesignInputLayout, bool> AllowClearProperty = BindableProperty<AntDesignInputLayout, bool>.Create(nameof(AllowClear), false);
    public bool AllowClear { get => GetValue(AllowClearProperty); set => SetValue(AllowClearProperty, value); }
    public static readonly BindableProperty<AntDesignInputLayout, bool> ShowCountProperty = BindableProperty<AntDesignInputLayout, bool>.Create(nameof(ShowCount), false);
    public bool ShowCount { get => GetValue(ShowCountProperty); set => SetValue(ShowCountProperty, value); }
    public static readonly BindableProperty<AntDesignInputLayout, int?> CountLimitProperty = BindableProperty<AntDesignInputLayout, int?>.Create(nameof(CountLimit), null);
    public int? CountLimit { get => GetValue(CountLimitProperty); set => SetValue(CountLimitProperty, value); }
    public static readonly BindableProperty<AntDesignInputLayout, bool> ShowPasswordToggleProperty = BindableProperty<AntDesignInputLayout, bool>.Create(nameof(ShowPasswordToggle), true);
    public bool ShowPasswordToggle { get => GetValue(ShowPasswordToggleProperty); set => SetValue(ShowPasswordToggleProperty, value); }
    // Fixed typed resource subscriptions follow local overrides and theme changes without polling resources during paint.
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token0Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken0", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token1Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken1", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token2Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken2", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token3Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken3", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token4Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken4", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token5Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken5", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token6Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken6", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token7Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken7", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token8Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken8", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token9Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken9", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token10Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken10", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token11Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken11", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token12Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken12", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token13Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken13", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token14Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken14", null);
    private static readonly BindableProperty<AntDesignInputLayout, Brush?> Token15Property = BindableProperty<AntDesignInputLayout, Brush?>.Create("InputToken15", null);
    private static readonly (BindableProperty Property, string Key)[] Tokens = {
        (Token0Property, "antd.surface"),
        (Token1Property, "antd.surface-disabled"),
        (Token2Property, "antd.fill-tertiary"),
        (Token3Property, "antd.input-filled-hover"),
        (Token4Property, "antd.error-surface"),
        (Token5Property, "antd.warning-surface"),
        (Token6Property, "antd.text"),
        (Token7Property, "antd.text-disabled"),
        (Token8Property, "antd.border"),
        (Token9Property, "antd.primary"),
        (Token10Property, "antd.primary-hover"),
        (Token11Property, "antd.error"),
        (Token12Property, "antd.error-hover"),
        (Token13Property, "antd.warning"),
        (Token14Property, "antd.warning-hover"),
        (Token15Property, "antd.placeholder"),
    };

    private readonly object _appearance = new();
    private readonly List<(DrawingElement Target, BindableProperty Property)> _contributions = new();
    private readonly List<IDisposable> _input = new();
    private DrawingTextBox? _owner;
    private DrawingNameScope? _partNames;
    private bool _partsNeedMeasure;
    private AntDesignInteractionBorder? _chrome;
    private DrawingContentPresenter? _prefix, _suffix;
    private DrawingButton? _clear, _reveal;
    private DrawingButton? _observedClear, _observedReveal;
    private DrawingTextBlock? _count;
    private bool _dirty = true, _updating, _unloaded;
    private DrawingStylePresentationUpdate? _refreshAppearance;
    private double _prefixWidth, _trailingWidth, _countHeight;
    public AntDesignInputLayout()
    {
        foreach (var entry in Tokens) SetDynamicResource(entry.Property, entry.Key);
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    private Brush? Token(int index) => (Brush?)GetValue(Tokens[index].Property);
    private void Connect()
    {
        var owner = !IsDisposed && !_unloaded ? DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingTextBox : null;
        if (!ReferenceEquals(owner, _owner))
        {
            Disconnect(); _owner = owner; _dirty = true;
            if (owner is not null)
            {
                owner.PropertyChanged += OwnerChanged;
                owner.StyleChanged += StateChanged;
                // The presenter can connect before the owner publishes its template name scope.
                owner.TemplateApplied += StateChanged;
                foreach (var routed in new[] { DrawingInputRoutedEvents.PointerEntered, DrawingInputRoutedEvents.PointerExited, DrawingInputRoutedEvents.PointerMoved })
                    _input.Add(DrawingTree.AddHandler(owner, routed, (_, _) => StateChanged(null, EventArgs.Empty)));
            }
        }
        UpdateAppearance();
    }
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e) { if (!_updating) { _dirty = true; UpdateAppearance(); InvalidateMeasure(); } }
    private void StateChanged(object? sender, EventArgs e) { if (!_updating) { _dirty = true; UpdateAppearance(); } }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == SizeProperty || property == VariantProperty || property == StatusProperty || property == AllowClearProperty ||
            property == ShowCountProperty || property == CountLimitProperty || property == ShowPasswordToggleProperty ||
            Tokens.Any(entry => ReferenceEquals(entry.Property, property)))
        { _dirty = true; UpdateAppearance(); InvalidateMeasure(); }
    }
    private void Set(DrawingElement target, BindableProperty property, object? value, bool part = false)
    {
        var found = false;
        for (var i = _contributions.Count - 1; i >= 0; i--)
        {
            var entry = _contributions[i];
            if (entry.Target.IsDisposed) { _contributions.RemoveAt(i); continue; }
            if (ReferenceEquals(entry.Target, target) && ReferenceEquals(entry.Property, property)) found = true;
        }
        if (!found) _contributions.Add((target, property));
        target.SetValueFromProvider(property, value, part ? BindableValuePriority.StyleTrigger : BindableValuePriority.ThemeTrigger, _appearance);
    }
    private bool IsMultiline => _owner is { } owner && (owner.AcceptsReturn || owner.Wrapping == Rendering.TextLayoutWrapping.Wrap || owner.Text.IndexOfAny(new[] { '\r', '\n' }) >= 0);
    private void Metric(BindableProperty property, object value, bool active)
    {
        if (active) Set(_owner!, property, value);
        else _owner!.ClearValueFromProvider(property, _appearance);
    }
    private void UpdateAppearance()
    {
        if (!_dirty || _updating || _owner is not { IsDisposed: false } owner || owner.TemplateNameScope is not { } names) return;
        // Measure and arrange can run before the style transaction publishes its colors and metrics.
        var needsParts = !ReferenceEquals(_partNames, names);
        if (needsParts) ResolveParts(names);
        // Publish one complete appearance after the palette and owner setters settle.
        var refresh = _refreshAppearance ??= new(UpdateAppearance);
        if (refresh.Defer()) return;
        if (!needsParts) ResolveParts(names);
        if (_chrome is null || _prefix is null || _suffix is null || _clear is null || _reveal is null || _count is null) return;
        ObserveActionTemplate(ref _observedClear, _clear);
        ObserveActionTemplate(ref _observedReveal, _reveal);
        var previousMetrics = LayoutMetrics(owner);
        _updating = true;
        try
        {
            using var update = DrawingUpdates.Begin(owner); using var styles = DrawingStyles.BeginUpdate();
            var large = Size == InputSize.Large; var small = Size == InputSize.Small;
            // Normal metrics belong to the ControlTheme. Only a variant that
            // changes a metric contributes a trigger, then withdraws it again.
            Metric(HeightProperty, IsMultiline ? 100d : large ? 40d : 24d, IsMultiline || large || small);
            Metric(FontSizeProperty, 16d, large);
            Metric(DrawingTextBox.LineHeightProperty, 24d, large);
            Metric(DrawingTextBox.PaddingProperty, new Thickness(small ? 7 : 11, large ? 7 : 0), large || small);
            Metric(CornerRadiusProperty, new CornerRadius(Variant == InputVariant.Underlined ? 0 : large ? 8 : 4), large || small || Variant == InputVariant.Underlined);
            Metric(BorderThicknessProperty, Thickness.Zero, Variant == InputVariant.Borderless);
            var enabled = owner.IsInputEnabled; var focused = owner.IsFocused;
            var hover = enabled && (VisualRoot as IDrawingPointerPresence)?.IsMouseOver(owner) == true;
            var status = owner.HasValidationErrors ? InputStatus.Error : Status;
            var active = status == InputStatus.Error ? Token(11) : status == InputStatus.Warning ? Token(13) : Token(9);
            var over = status == InputStatus.Error ? Token(12) : status == InputStatus.Warning ? Token(14) : Token(10);
            var color = focused ? active : hover ? over : status == InputStatus.None ? Token(8) : active;
            Brush? background = Variant == InputVariant.Borderless || Variant == InputVariant.Underlined ? Brushes.Transparent : Token(0);
            if (Variant == InputVariant.Filled)
            {
                background = focused ? Token(0) : status == InputStatus.Error ? Token(4) : status == InputStatus.Warning ? Token(5) : hover ? Token(3) : Token(2);
                if (!focused) color = Brushes.Transparent;
            }
            if (Variant == InputVariant.Borderless) color = Brushes.Transparent;
            if (!enabled)
            {
                background = Variant == InputVariant.Borderless ? Brushes.Transparent : Token(1);
                color = Variant == InputVariant.Borderless || Variant == InputVariant.Filled ? Brushes.Transparent : Token(8);
            }
            Set(owner, BackgroundProperty, background); Set(owner, BorderBrushProperty, color);
            Set(owner, DrawingTextBox.ForegroundProperty, Token(enabled ? 6 : 7));
            Set(owner, DrawingTextBox.PlaceholderBrushProperty, Token(enabled ? 15 : 7));
            Set(_chrome, AntDesignInteractionBorder.IsUnderlinedProperty, Variant == InputVariant.Underlined, true);
            Set(_chrome, AntDesignInteractionBorder.HaloEnabledProperty, enabled && Variant is InputVariant.Outlined or InputVariant.Filled, true);
            Set(_chrome, AntDesignInteractionBorder.HaloBrushProperty, active, true);
            Set(_clear, IsVisibleProperty, AllowClear && owner.CanClear, true);
            Set(_reveal, IsVisibleProperty, owner.IsPassword && ShowPasswordToggle, true);
            _clear.Command = owner.ClearCommand; _reveal.Command = owner.TogglePasswordVisibilityCommand;
            _count.Text = ShowCount ? CountText(owner.Text) : null;
            Set(_count, IsVisibleProperty, ShowCount, true);
            var exceeded = CountLimit is int limit && StringInfo.ParseCombiningCharacters(owner.Text).Length > limit;
            Set(_count, DrawingTextBlock.ForegroundProperty, exceeded ? Token(11) : Token(enabled ? 15 : 7), true);
            foreach (var button in new[] { _clear, _reveal })
                if (button.TemplateRoot is AntDesignInputGlyph glyph)
                {
                    var overAction = enabled && (VisualRoot as IDrawingPointerPresence)?.IsMouseOver(button) == true;
                    Set(glyph, AntDesignInputGlyph.ForegroundProperty, Token(overAction ? 15 : 7), true);
                    if (glyph.Kind == InputActionGlyph.Reveal) Set(glyph, AntDesignInputGlyph.IsRevealedProperty, owner.IsPasswordRevealed, true);
                }
            _dirty = false;
        }
        finally { _updating = false; }
        // OwnerChanged is suppressed while the appearance is applied. The
        // presenter must remeasure when its effective layout inputs change.
        if (ReferenceEquals(_owner, owner) && (_partsNeedMeasure || !previousMetrics.Equals(LayoutMetrics(owner))))
        {
            _partsNeedMeasure = false;
            InvalidateMeasure();
        }
    }
    private void ResolveParts(DrawingNameScope names)
    {
        var previous = (_chrome, _prefix, _suffix, _clear, _reveal, _count);
        _chrome = names.Find<AntDesignInteractionBorder>("PART_FocusHalo");
        _prefix = names.Find<DrawingContentPresenter>("PART_Prefix");
        _suffix = names.Find<DrawingContentPresenter>("PART_Suffix");
        _clear = names.Find<DrawingButton>("PART_ClearButton");
        _reveal = names.Find<DrawingButton>("PART_RevealButton");
        _count = names.Find<DrawingTextBlock>("PART_Count");
        if (_chrome is null || _prefix is null || _suffix is null || _clear is null || _reveal is null || _count is null)
        {
            _partNames = null;
            return;
        }
        _partsNeedMeasure |= !ReferenceEquals(_partNames, names) || !previous.Equals((_chrome, _prefix, _suffix, _clear, _reveal, _count));
        _partNames = names;
    }
    private static (double Height, double FontSize, double? LineHeight, Thickness Padding, Thickness Border)
        LayoutMetrics(DrawingTextBox owner) => (owner.Height, owner.FontSize, owner.LineHeight, owner.Padding, owner.BorderThickness);

    private string CountText(string text)
    {
        var count = StringInfo.ParseCombiningCharacters(text).Length.ToString(CultureInfo.InvariantCulture);
        return CountLimit is int limit ? count + " / " + limit.ToString(CultureInfo.InvariantCulture) : count;
    }
    private static bool HasContent(DrawingContentPresenter presenter) => presenter.Content is not null || presenter.ContentTemplate is not null;
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); if (_owner is not { } owner || _chrome is null || _prefix is null || _suffix is null || _clear is null || _reveal is null || _count is null) return global::MicroSugar.Mxui.Size.Zero;
        var height = owner.Height >= 0 && !double.IsPositiveInfinity(owner.Height) ? owner.Height : 32; var available = Math.Max(0, height - owner.Padding.Vertical - owner.BorderThickness.Vertical);
        _prefix.Measure(constraint.Width, available); _suffix.Measure(constraint.Width, available);
        _clear.Measure(16, 16); _reveal.Measure(16, 16); _count.Measure(constraint.Width, double.PositiveInfinity);
        foreach (var presenter in new[] { _prefix, _suffix })
            if (presenter.Content is string && presenter.PresentedContent is DrawingTextBlock text)
                Set(text, FontSizeProperty, owner.FontSize, true);
        _prefixWidth = HasContent(_prefix) ? _prefix.DesiredSize.Width + 4 : 0;
        _trailingWidth = 0;
        foreach (var child in new DrawingElement[] { _clear, _reveal, _suffix, _count })
        {
            if (!child.IsVisible || child == _suffix && !HasContent(_suffix) || child == _count && IsMultiline) continue;
            _trailingWidth += child.DesiredSize.Width + 4;
        }
        _countHeight = ShowCount && IsMultiline ? _count.DesiredSize.Height + 4 : 0;
        var rtl = DrawingFlowLayout.IsRightToLeft(this);
        Set(owner, DrawingTextBox.TextViewportInsetsProperty, new Thickness(rtl ? _trailingWidth : _prefixWidth, 0, rtl ? _prefixWidth : _trailingWidth, _countHeight));
        _chrome.Measure(constraint.Width, Math.Max(0, height - _countHeight));
        return new Size(Math.Min(constraint.Width, Math.Max(160, _prefixWidth + _trailingWidth + owner.Padding.Horizontal + 24)), Math.Min(constraint.Height, height));
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_owner is not { } owner || _chrome is null || _prefix is null || _suffix is null || _clear is null || _reveal is null || _count is null) return;
        var height = Math.Max(0, size.Height - _countHeight); _chrome.Arrange(new Rect(0, 0, size.Width, height));
        // Child Arrange accepts logical slots and mirrors them for RTL itself.
        var left = owner.Padding.Left + owner.BorderThickness.Left; var right = size.Width - owner.Padding.Right - owner.BorderThickness.Right;
        double CenterY(DrawingElement child) => owner.Padding.Top + owner.BorderThickness.Top + Math.Max(0, height - owner.Padding.Vertical - owner.BorderThickness.Vertical - child.DesiredSize.Height) / 2;
        if (HasContent(_prefix)) _prefix.Arrange(new Rect(left, CenterY(_prefix), _prefix.DesiredSize.Width, _prefix.DesiredSize.Height));
        else _prefix.Arrange(new Rect(0, 0, 0, 0));
        var x = right - _trailingWidth + 4;
        foreach (var child in new DrawingElement[] { _clear, _reveal, _suffix, _count })
        {
            if (!child.IsVisible || child == _suffix && !HasContent(_suffix)) { child.Arrange(new Rect(0, 0, 0, 0)); continue; }
            if (child == _count && IsMultiline) { child.Arrange(new Rect(Math.Max(0, size.Width - child.DesiredSize.Width), height + 4, child.DesiredSize.Width, child.DesiredSize.Height)); continue; }
            child.Arrange(new Rect(x, CenterY(child), child.DesiredSize.Width, child.DesiredSize.Height));
            x += child.DesiredSize.Width + 4;
        }
    }
    private void ObserveActionTemplate(ref DrawingButton? observed, DrawingButton? next)
    {
        if (ReferenceEquals(observed, next)) return;
        if (observed is not null) observed.TemplateApplied -= StateChanged;
        observed = next;
        if (observed is not null) observed.TemplateApplied += StateChanged;
    }
    private void Disconnect()
    {
        _refreshAppearance?.Cancel();
        ObserveActionTemplate(ref _observedClear, null);
        ObserveActionTemplate(ref _observedReveal, null);
        if (_owner is { } owner)
        {
            owner.PropertyChanged -= OwnerChanged;
            owner.StyleChanged -= StateChanged;
            owner.TemplateApplied -= StateChanged;
        }
        foreach (var lease in _input) lease.Dispose(); _input.Clear();
        _updating = true;
        try
        {
            using var styles = DrawingStyles.BeginUpdate();
            foreach (var entry in _contributions) if (!entry.Target.IsDisposed) entry.Target.ClearValueFromProvider(entry.Property, _appearance);
            _contributions.Clear();
        }
        finally { _updating = false; }
        _owner = null;
        _partNames = null;
        _partsNeedMeasure = false;
        _chrome = null;
        _prefix = _suffix = null;
        _clear = _reveal = null;
        _count = null;
        _dirty = true;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
