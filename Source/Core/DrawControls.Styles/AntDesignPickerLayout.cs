using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Replaceable date/time field chrome and slot geometry. All value operations stay in Core.</summary>
public sealed class AntDesignPickerLayout : DrawingPanel
{
    private DrawingPickerBase? _owner; private bool _updating, _unloaded;
    private readonly object _appearance = new();
    private readonly List<(DrawingElement Target, BindableProperty Property)> _values = new();
    private DrawingTextBox? _editor; private DrawingContentPresenter? _prefix, _suffix; private DrawingButton? _toggle, _clear; private AntDesignInteractionBorder? _chrome;
    private DrawingTextBox? _endEditor; private DrawingTextBlock? _separator;
    public AntDesignPickerLayout() { AntDesignEditorMetrics.Attach(this, false); InitializeTokens(); Loaded += (_, _) => { _unloaded = false; Connect(); }; Unloaded += (_, _) => { _unloaded = true; Disconnect(); }; }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingPickerBase;
        if (!ReferenceEquals(owner, _owner)) { Disconnect(); _owner = owner; if (owner is not null) { owner.PropertyChanged += Changed; owner.StyleChanged += StateChanged; } }
        Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) { if (!_updating) { Update(); InvalidateMeasure(); } }
    private void StateChanged(object? sender, EventArgs e) { if (!_updating) Update(); }
    private Brush? Token(string key) => key switch
    {
        "surface" => GetValue(SurfaceProperty), "disabled" => GetValue(DisabledProperty), "text" => GetValue(TextProperty), "text-disabled" => GetValue(TextDisabledProperty), "border" => GetValue(BorderProperty), "primary" => GetValue(PrimaryProperty), "hover" => GetValue(HoverProperty), "error" => GetValue(ErrorProperty), "warning" => GetValue(WarningProperty), "fill" => GetValue(FillProperty), "placeholder" => GetValue(PlaceholderProperty), _ => null
    };
    private void Set(DrawingElement target, BindableProperty property, object? value, bool part = false)
    {
        if (!_values.Any(v => ReferenceEquals(v.Target, target) && ReferenceEquals(v.Property, property))) _values.Add((target, property));
        target.SetValueFromProvider(property, value, part ? BindableValuePriority.StyleTrigger : BindableValuePriority.ThemeTrigger, _appearance);
    }
    private void Update()
    {
        if (_updating || _owner is not { IsDisposed: false } owner || owner.TemplateNameScope is not { } names) return;
        _editor = names.Find<DrawingTextBox>("PART_TextBox"); _prefix = names.Find<DrawingContentPresenter>("PART_Prefix"); _suffix = names.Find<DrawingContentPresenter>("PART_Suffix");
        _endEditor = names.Find<DrawingTextBox>("PART_EndTextBox"); _separator = names.Find<DrawingTextBlock>("PART_RangeSeparator");
        _toggle = names.Find<DrawingButton>("PART_DropDownButton"); _clear = names.Find<DrawingButton>("PART_ClearButton"); _chrome = names.Find<AntDesignInteractionBorder>("PART_PickerChrome");
        if (_editor is null || _prefix is null || _suffix is null || _toggle is null || _clear is null || _chrome is null) return;
        _updating = true;
        try
        {
            using var updates = DrawingUpdates.Begin(owner); using var styles = DrawingStyles.BeginUpdate();
            var size = PickerAssist.GetSize(owner); var variant = PickerAssist.GetVariant(owner); var status = owner.HasInvalidText || owner.HasValidationErrors ? InputStatus.Error : PickerAssist.GetStatus(owner);
            var enabled = owner.IsInputEnabled; var focused = DrawingFocus.IsFocusWithin(owner) || owner.IsDropDownOpen; var hover = enabled && (VisualRoot as IDrawingPointerPresence)?.IsMouseOver(owner) == true;
            var color = Token(status == InputStatus.Error ? "error" : status == InputStatus.Warning ? "warning" : "primary");
            var border = focused || status != InputStatus.None ? color : hover ? Token("hover") : Token("border");
            var background = variant is InputVariant.Borderless or InputVariant.Underlined ? Brushes.Transparent : variant == InputVariant.Filled && !focused ? Token("fill") : Token("surface");
            if (variant == InputVariant.Filled && !focused) border = Brushes.Transparent;
            if (!enabled) { background = variant == InputVariant.Borderless ? Brushes.Transparent : Token("disabled"); border = variant is InputVariant.Borderless or InputVariant.Filled ? Brushes.Transparent : Token("border"); }
            Set(owner, HeightProperty, GetValue(AntDesignEditorMetrics.Height) * AntDesignEditorMetrics.Scale(size));
            Set(owner, FontSizeProperty, AntDesignEditorMetrics.FontSize(this, size)); Set(owner, CornerRadiusProperty, AntDesignEditorMetrics.Corners(this, size, variant));
            Set(owner, BorderThicknessProperty, variant == InputVariant.Borderless ? Thickness.Zero : new Thickness(1d)); Set(owner, BorderBrushProperty, border); Set(owner, BackgroundProperty, background);
            Set(owner, DrawingPickerBase.ForegroundProperty, Token(enabled ? "text" : "text-disabled"));
            Set(_chrome, AntDesignInteractionBorder.HaloEnabledProperty, enabled && variant is InputVariant.Outlined or InputVariant.Filled, true); Set(_chrome, AntDesignInteractionBorder.HaloBrushProperty, color, true);
            Set(_chrome, AntDesignInteractionBorder.IsUnderlinedProperty, variant == InputVariant.Underlined, true);
            Set(_editor, FontSizeProperty, owner.FontSize, true); Set(_editor, DrawingTextBox.LineHeightProperty, owner.FontSize * (size == InputSize.Large ? 24d / 16 : 22d / 14), true); Set(_editor, DrawingTextBox.PlaceholderBrushProperty, owner.PlaceholderBrush ?? Token("placeholder"), true);
            if (_endEditor is not null)
            {
                Set(_endEditor, FontSizeProperty, owner.FontSize, true); Set(_endEditor, DrawingTextBox.LineHeightProperty, owner.FontSize * (size == InputSize.Large ? 24d / 16 : 22d / 14), true); Set(_endEditor, DrawingTextBox.PlaceholderBrushProperty, owner.PlaceholderBrush ?? Token("placeholder"), true);
            }
            var clear = PickerAssist.GetAllowClear(owner) && owner.CanClear && (hover || focused);
            Set(_clear, DrawingButton.CommandProperty, owner.ClearCommand, true); Set(_clear, IsVisibleProperty, clear, true); Set(_toggle, IsVisibleProperty, !clear && _suffix.Content is null, true);
        }
        finally { _updating = false; }
    }
    protected override Size MeasureOverride(Size constraint)
    {
        Connect();
        var padding = GetValue(AntDesignEditorMetrics.Padding);
        foreach (var child in Children.Where(c => c.IsVisible && !c.IsDisposed)) child.Measure(Math.Max(0, constraint.Width - padding.Horizontal), Math.Max(0, constraint.Height - padding.Vertical));
        return new Size(_owner?.MinWidth ?? 160, Math.Min(constraint.Height, _owner?.Height ?? 32));
    }
    protected override void ArrangeOverride(Size size)
    {
        Update(); _chrome?.Arrange(new Rect(0, 0, size.Width, size.Height));
        var padding = GetValue(AntDesignEditorMetrics.Padding);
        double left = padding.Left, right = Math.Max(left, size.Width - padding.Right), height = Math.Max(0, size.Height - padding.Vertical);
        if (_prefix?.Content is not null) { var w = _prefix.DesiredSize.Width; _prefix.Arrange(new Rect(left, padding.Top, w, height)); left += w + 4; }
        if (_suffix?.Content is not null) { var w = _suffix.DesiredSize.Width; right -= w; _suffix.Arrange(new Rect(right, padding.Top, w, height)); right -= 4; }
        var action = _clear is { IsVisible: true } ? _clear : _toggle is { IsVisible: true } ? _toggle : null;
        if (action is not null) { right -= 14; action.Arrange(new Rect(right, padding.Top + (height - 14) / 2, 14, 14)); right -= 4; }
        if (_endEditor is not null && _separator is not null)
        {
            var separatorWidth = Math.Min(24, Math.Max(0, right - left));
            var fieldWidth = Math.Max(0, right - left - separatorWidth) / 2;
            _editor?.Arrange(new Rect(left, padding.Top, fieldWidth, height));
            _separator.Arrange(new Rect(left + fieldWidth, padding.Top, separatorWidth, height));
            _endEditor.Arrange(new Rect(left + fieldWidth + separatorWidth, padding.Top, fieldWidth, height));
        }
        else _editor?.Arrange(new Rect(left, padding.Top, Math.Max(0, right - left), height));
    }
    private void Disconnect()
    {
        if (_owner is not null) { _owner.PropertyChanged -= Changed; _owner.StyleChanged -= StateChanged; } _owner = null;
        var previous = _updating; _updating = true;
        try { foreach (var value in _values) if (!value.Target.IsDisposed) value.Target.ClearValueFromProvider(value.Property, _appearance); _values.Clear(); }
        finally { _updating = previous; }
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> SurfaceProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenSurface", null);
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> DisabledProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenDisabled", null);
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> TextProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenText", null);
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> TextDisabledProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenTextDisabled", null);
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> BorderProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenBorder", null);
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> PrimaryProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenPrimary", null);
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> HoverProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenHover", null);
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> ErrorProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenError", null);
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> WarningProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenWarning", null);
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> FillProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenFill", null);
    private static readonly BindableProperty<AntDesignPickerLayout, Brush?> PlaceholderProperty = BindableProperty<AntDesignPickerLayout, Brush?>.Create("PickerTokenPlaceholder", null);
    private void InitializeTokens()
    {
        SetDynamicResource(SurfaceProperty, "antd.surface");
        SetDynamicResource(DisabledProperty, "antd.surface-disabled");
        SetDynamicResource(TextProperty, "antd.text");
        SetDynamicResource(TextDisabledProperty, "antd.text-disabled");
        SetDynamicResource(BorderProperty, "antd.border");
        SetDynamicResource(PrimaryProperty, "antd.primary");
        SetDynamicResource(HoverProperty, "antd.primary-hover");
        SetDynamicResource(ErrorProperty, "antd.error");
        SetDynamicResource(WarningProperty, "antd.warning");
        SetDynamicResource(FillProperty, "antd.fill-tertiary");
        SetDynamicResource(PlaceholderProperty, "antd.placeholder");
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue) { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (!_updating) Update(); }
}
