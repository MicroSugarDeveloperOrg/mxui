using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-scoped number chrome and adornment layout. The owner retains all editing and spin behavior.</summary>
public sealed class AntDesignInputNumberLayout : DrawingPanel
{
    public static readonly BindableProperty<AntDesignInputNumberLayout, InputSize> SizeProperty = BindableProperty<AntDesignInputNumberLayout, InputSize>.Create(nameof(Size), InputSize.Medium);
    public static readonly BindableProperty<AntDesignInputNumberLayout, InputVariant> VariantProperty = BindableProperty<AntDesignInputNumberLayout, InputVariant>.Create(nameof(Variant), InputVariant.Outlined);
    public static readonly BindableProperty<AntDesignInputNumberLayout, InputStatus> StatusProperty = BindableProperty<AntDesignInputNumberLayout, InputStatus>.Create(nameof(Status), InputStatus.None);
    public static readonly BindableProperty<AntDesignInputNumberLayout, bool> ShowControlsProperty = BindableProperty<AntDesignInputNumberLayout, bool>.Create(nameof(ShowControls), true);
    public static readonly BindableProperty<AntDesignInputNumberLayout, bool> AlwaysShowControlsProperty = BindableProperty<AntDesignInputNumberLayout, bool>.Create(nameof(AlwaysShowControls), false);
    public static readonly BindableProperty<AntDesignInputNumberLayout, double> ControlsRevealProperty = BindableProperty<AntDesignInputNumberLayout, double>.Create(nameof(ControlsReveal), 0d,
        validateValue: static (_, value) => value >= 0 && value <= 1, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignInputNumberLayout, double> UpButtonFractionProperty = BindableProperty<AntDesignInputNumberLayout, double>.Create(nameof(UpButtonFraction), .5d,
        validateValue: static (_, value) => value >= .4 && value <= .6, options: BindablePropertyOptions.AffectsArrange | BindablePropertyOptions.AffectsRender);
    public InputSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public InputVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public InputStatus Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public bool ShowControls { get => GetValue(ShowControlsProperty); set => SetValue(ShowControlsProperty, value); }
    public bool AlwaysShowControls { get => GetValue(AlwaysShowControlsProperty); set => SetValue(AlwaysShowControlsProperty, value); }
    public double ControlsReveal { get => GetValue(ControlsRevealProperty); set => SetValue(ControlsRevealProperty, value); }
    public double UpButtonFraction { get => GetValue(UpButtonFractionProperty); set => SetValue(UpButtonFractionProperty, value); }
    public bool IsAnimating => _revealMotion is { IsDisposed: false, IsCompleted: false } || _heightMotion is { IsDisposed: false, IsCompleted: false };
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token0Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken0", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token1Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken1", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token2Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken2", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token3Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken3", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token4Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken4", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token5Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken5", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token6Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken6", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token7Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken7", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token8Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken8", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token9Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken9", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token10Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken10", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token11Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken11", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token12Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken12", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token13Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken13", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token14Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken14", null);
    private static readonly BindableProperty<AntDesignInputNumberLayout, Brush?> Token15Property = BindableProperty<AntDesignInputNumberLayout, Brush?>.Create("NumberToken15", null);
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
    private readonly List<(DrawingElement Target, BindableProperty Property)> _values = new();
    private readonly List<IDisposable> _input = new();
    private DrawingNumericUpDown? _owner;
    private DrawingTextBox? _editor;
    private AntDesignInteractionBorder? _chrome;
    private DrawingContentPresenter? _prefix, _suffix;
    private DrawingButton? _up, _down;
    private bool _updating, _unloaded, _dirty = true;
    private double _leading, _trailing;
    private DrawingValueAnimationHandle? _revealMotion, _heightMotion;
    private double _revealTarget = double.NaN, _heightTarget = double.NaN;

    public AntDesignInputNumberLayout()
    {
        AntDesignEditorMetrics.Attach(this, true);
        foreach (var entry in Tokens) SetDynamicResource(entry.Property, entry.Key);
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); StopMotion(); _dirty = true; Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    private void Connect()
    {
        var owner = !IsDisposed && !_unloaded ? DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingNumericUpDown : null;
        if (!ReferenceEquals(owner, _owner))
        {
            Disconnect(); _owner = owner;
            if (owner is not null)
            {
                owner.PropertyChanged += Changed; owner.StyleChanged += StateChanged;
                foreach (var routed in new[] { DrawingInputRoutedEvents.PointerEntered, DrawingInputRoutedEvents.PointerExited, DrawingInputRoutedEvents.PointerMoved,
                    DrawingInputRoutedEvents.PointerPressed, DrawingInputRoutedEvents.PointerReleased, DrawingInputRoutedEvents.PointerCancelled })
                    _input.Add(DrawingTree.AddHandler(owner, routed, (_, _) => StateChanged(null, EventArgs.Empty)));
            }
        }
        UpdateAppearance();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        // The functional editor invalidates its own text metrics. Numeric data alone
        // does not change theme appearance; validation and boundary states notify separately.
        if (e.PropertyName is nameof(DrawingNumericUpDown.Text) or nameof(DrawingNumericUpDown.Value)) return;
        if (!_updating) { _dirty = true; UpdateAppearance(); InvalidateMeasure(); }
    }
    private void StateChanged(object? sender, EventArgs e) { if (!_updating) { _dirty = true; UpdateAppearance(); } }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == ControlsRevealProperty) { if (!_updating) ApplyReveal(); return; }
        if (property == UpButtonFractionProperty) return;
        if ((property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty) && !IsMotionEnabled || property == IsVisibleProperty && !IsVisible)
            StopMotion();
        if (!_updating) { _dirty = true; UpdateAppearance(); InvalidateMeasure(); }
    }
    private void Set(DrawingElement target, BindableProperty property, object? value, bool part = false)
    {
        var found = false;
        for (var i = _values.Count - 1; i >= 0; i--)
        {
            var entry = _values[i];
            if (entry.Target.IsDisposed) { _values.RemoveAt(i); continue; }
            if (ReferenceEquals(entry.Target, target) && ReferenceEquals(entry.Property, property)) found = true;
        }
        if (!found) _values.Add((target, property));
        target.SetValueFromProvider(property, value, part ? BindableValuePriority.StyleTrigger : BindableValuePriority.ThemeTrigger, _appearance);
    }
    private Brush? Token(string name)
    {
        var key = "antd." + name;
        foreach (var entry in Tokens) if (entry.Key == key) return (Brush?)GetValue(entry.Property);
        return null;
    }
    private void Metric(BindableProperty property, object value, bool active)
    {
        if (active) Set(_owner!, property, value);
        else _owner!.ClearValueFromProvider(property, _appearance);
    }
    private void UpdateAppearance()
    {
        if (!_dirty || _updating || _owner is not { IsDisposed: false } owner || owner.TemplateNameScope is not { } names) return;
        _editor = names.Find<DrawingTextBox>("PART_TextBox"); _chrome = names.Find<AntDesignInteractionBorder>("PART_NumberChrome");
        _prefix = names.Find<DrawingContentPresenter>("PART_Prefix"); _suffix = names.Find<DrawingContentPresenter>("PART_Suffix");
        _up = names.Find<DrawingButton>("PART_IncreaseButton"); _down = names.Find<DrawingButton>("PART_DecreaseButton");
        if (_editor is null || _chrome is null || _prefix is null || _suffix is null || _up is null || _down is null) return;
        _updating = true;
        try
        {
            using var update = DrawingUpdates.Begin(owner); using var styles = DrawingStyles.BeginUpdate();
            var large = Size == InputSize.Large; var small = Size == InputSize.Small;
            Metric(HeightProperty, GetValue(AntDesignEditorMetrics.Height) * AntDesignEditorMetrics.Scale(Size), large || small);
            Metric(FontSizeProperty, AntDesignEditorMetrics.FontSize(this, Size), large);
            Metric(CornerRadiusProperty, AntDesignEditorMetrics.Corners(this, Size, Variant), large || small || Variant == InputVariant.Underlined);
            Metric(BorderThicknessProperty, Thickness.Zero, Variant == InputVariant.Borderless);
            var enabled = owner.IsInputEnabled; var focused = DrawingFocus.IsFocusWithin(owner);
            var hover = enabled && (VisualRoot as IDrawingPointerPresence)?.IsMouseOver(owner) == true;
            var status = owner.HasInvalidText || owner.HasValidationErrors ? InputStatus.Error : Status;
            var active = Token(status == InputStatus.Error ? "error" : status == InputStatus.Warning ? "warning" : "primary");
            var border = focused ? active : hover ? Token(status == InputStatus.Error ? "error-hover" : status == InputStatus.Warning ? "warning-hover" : "primary-hover") : status == InputStatus.None ? Token("border") : active;
            Brush? background = Variant is InputVariant.Borderless or InputVariant.Underlined ? Brushes.Transparent : Token("surface");
            if (Variant == InputVariant.Filled)
            {
                background = focused ? Token("surface") : status == InputStatus.Error ? Token("error-surface") : status == InputStatus.Warning ? Token("warning-surface") : Token(hover ? "input-filled-hover" : "fill-tertiary");
                if (!focused) border = Brushes.Transparent;
            }
            if (Variant == InputVariant.Borderless) border = Brushes.Transparent;
            if (!enabled) { background = Variant == InputVariant.Borderless ? Brushes.Transparent : Token("surface-disabled"); border = Variant is InputVariant.Borderless or InputVariant.Filled ? Brushes.Transparent : Token("border"); }
            Set(owner, BackgroundProperty, background); Set(owner, BorderBrushProperty, border);
            Set(owner, DrawingNumericUpDown.ForegroundProperty, Token(enabled ? "text" : "text-disabled"));
            Set(_editor, FontSizeProperty, owner.FontSize, true); Set(_editor, DrawingTextBox.TextAlignmentProperty, owner.TextAlignment, true);
            Set(_editor, DrawingTextBox.LineHeightProperty, owner.FontSize * (large ? 24d / 16 : 22d / 14), true);
            var padding = GetValue(AntDesignEditorMetrics.Padding);
            Metric(DrawingTemplatedControl.PaddingProperty, new Thickness(padding.Left * (small ? 7d/11 : 1), padding.Top * (small ? 0 : large ? 7d/4 : 1), padding.Right * (small ? 7d/11 : 1), padding.Bottom * (small ? 0 : large ? 7d/4 : 1)), large || small);
            Set(_editor, DrawingTextBox.PlaceholderBrushProperty, enabled && owner.PlaceholderBrush is { } placeholder ? placeholder : Token(enabled ? "placeholder" : "text-disabled"), true);
            Set(_chrome, AntDesignInteractionBorder.IsUnderlinedProperty, Variant == InputVariant.Underlined, true);
            Set(_chrome, AntDesignInteractionBorder.HaloEnabledProperty, enabled && Variant is InputVariant.Outlined or InputVariant.Filled, true);
            Set(_chrome, AntDesignInteractionBorder.HaloBrushProperty, active, true);
            var rtl = DrawingFlowLayout.IsRightToLeft(this);
            var corner = owner.CornerRadius;
            Set(_up, CornerRadiusProperty, AntDesignCornerGeometry.Keep(corner, rtl, !rtl, false, false), true);
            Set(_down, CornerRadiusProperty, AntDesignCornerGeometry.Keep(corner, false, false, !rtl, rtl), true);
            foreach (var button in new[] { _up, _down })
            {
                Set(button, IsVisibleProperty, ShowControls && enabled && !owner.IsReadOnly, true);
                Set(button, DrawingContentControl.ForegroundProperty, Token(!button.IsInputEnabled ? "text-disabled" : button.IsHovered ? "primary" : "placeholder"), true);
                Set(button, BackgroundProperty, button.IsInputEnabled && button.IsPressed ? Token("input-filled-hover") : button.IsHovered && button.IsInputEnabled ? Token("fill-tertiary") : Brushes.Transparent, true);
            }
            var available = ShowControls && enabled && !owner.IsReadOnly && owner.IsVisible;
            if (!available) StopMotion();
            var reveal = available && (AlwaysShowControls || focused || hover) ? 1d : 0d;
            var fraction = available && _up.IsInputEnabled && _up.IsHovered ? .6 : available && _down.IsInputEnabled && _down.IsHovered ? .4 : .5;
            Animate(ControlsRevealProperty, reveal, ref _revealTarget, ref _revealMotion, available, DrawingEasing.EaseInOut);
            Animate(UpButtonFractionProperty, fraction, ref _heightTarget, ref _heightMotion, available, DrawingEasing.Linear);
            ApplyReveal();
            foreach (var presenter in new[] { _prefix, _suffix })
                if (presenter.Content is string && presenter.PresentedContent is DrawingTextBlock text) Set(text, FontSizeProperty, owner.FontSize, true);
            _dirty = false;
        }
        finally { _updating = false; }
    }
    private void Animate(BindableProperty<AntDesignInputNumberLayout, double> property, double target, ref double previousTarget,
        ref DrawingValueAnimationHandle? motion, bool available, DrawingEasing easing)
    {
        if (target == previousTarget) return;
        var from = GetValue(property); var first = double.IsNaN(previousTarget); previousTarget = target;
        Stop(ref motion);
        Set(this, property, target, true);
        if (first || !available || !IsMotionEnabled || GetValue(AntDesignEditorMetrics.Duration) <= TimeSpan.Zero || !IsVisible || _unloaded || LayoutRect.Width <= 0 ||
            VisualRoot is not DrawingScene scene || from == target || GetValueSource(property) is ValueSource.Local or ValueSource.Binding) return;
        motion = scene.Animations.StartKeyframes(this, property,
            new DrawingKeyframeTimeline<double>(new[] { new DrawingKeyframe<double>(0, from), new DrawingKeyframe<double>(1, target) },
                GetValue(AntDesignEditorMetrics.Duration), DrawingInterpolators.Double, easing: easing));
        if (motion.IsCompleted || motion.IsDisposed) { Stop(ref motion); return; }
        motion.Completed += MotionCompleted;
    }
    private void MotionCompleted(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, _revealMotion)) Stop(ref _revealMotion);
        if (ReferenceEquals(sender, _heightMotion)) Stop(ref _heightMotion);
    }
    private void ApplyReveal()
    {
        if (_up is null || _down is null || IsDisposed) return;
        foreach (var button in new[] { _up, _down })
        {
            Set(button, OpacityProperty, ControlsReveal, true);
            Set(button, IsHitTestVisibleProperty, ControlsReveal > 0, true);
        }
    }
    private void Stop(ref DrawingValueAnimationHandle? motion)
    { var old = motion; motion = null; if (old is not null) { old.Completed -= MotionCompleted; old.Dispose(); } }
    private void StopMotion() { Stop(ref _revealMotion); Stop(ref _heightMotion); }
    private static bool HasContent(DrawingContentPresenter presenter) => presenter.Content is not null || presenter.ContentTemplate is not null;
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); if (_owner is not { } owner || _editor is null || _chrome is null || _prefix is null || _suffix is null || _up is null || _down is null) return global::MicroSugar.Mxui.Size.Zero;
        var height = owner.Height >= 0 && !double.IsPositiveInfinity(owner.Height) ? owner.Height : 32;
        _prefix.Measure(constraint.Width, height); _suffix.Measure(constraint.Width, height);
        _leading = HasContent(_prefix) ? _prefix.DesiredSize.Width + 4 : 0;
        _trailing = (HasContent(_suffix) ? _suffix.DesiredSize.Width + 4 : 0) + (_up.IsVisible ? 22 * ControlsReveal : 0);
        var rtl = DrawingFlowLayout.IsRightToLeft(this);
        Set(_editor, DrawingTextBox.TextViewportInsetsProperty, new Thickness(rtl ? _trailing : _leading, 0, rtl ? _leading : _trailing, 0), true);
        _editor.Measure(constraint.Width, height); _chrome.Measure(constraint.Width, height);
        _up.Measure(22, height / 2); _down.Measure(22, height / 2);
        return new Size(Math.Min(constraint.Width, Math.Max(90, _leading + _trailing + 40)), height);
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_owner is not { } owner || _editor is null || _chrome is null || _prefix is null || _suffix is null || _up is null || _down is null) return;
        _chrome.Arrange(new Rect(0, 0, size.Width, size.Height)); _editor.Arrange(new Rect(0, 0, size.Width, size.Height));
        var padding = _editor.Padding.Left + owner.BorderThickness.Left;
        _prefix.Arrange(HasContent(_prefix) ? new Rect(padding, (size.Height - _prefix.DesiredSize.Height) / 2, _prefix.DesiredSize.Width, _prefix.DesiredSize.Height) : new Rect());
        var handle = _up.IsVisible ? 22 * ControlsReveal : 0;
        _suffix.Arrange(HasContent(_suffix) ? new Rect(size.Width - handle - padding - _suffix.DesiredSize.Width, (size.Height - _suffix.DesiredSize.Height) / 2, _suffix.DesiredSize.Width, _suffix.DesiredSize.Height) : new Rect());
        var border = owner.BorderThickness; var height = Math.Max(0, size.Height - border.Vertical); var upHeight = height * UpButtonFraction;
        _up.Arrange(new Rect(Math.Max(0, size.Width - handle - border.Right), border.Top, handle, upHeight));
        _down.Arrange(new Rect(Math.Max(0, size.Width - handle - border.Right), border.Top + upHeight, handle, height - upHeight));
    }
    private void Disconnect()
    {
        if (_owner is not null) { _owner.PropertyChanged -= Changed; _owner.StyleChanged -= StateChanged; }
        foreach (var lease in _input) lease.Dispose(); _input.Clear();
        _updating = true;
        try { StopMotion(); foreach (var entry in _values) if (!entry.Target.IsDisposed) entry.Target.ClearValueFromProvider(entry.Property, _appearance); _values.Clear(); }
        finally { _updating = false; }
        _owner = null; _editor = null; _chrome = null; _dirty = true; _revealTarget = _heightTarget = double.NaN;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
