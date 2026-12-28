using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Template-owned Select chrome, slot layout and scoped popup appearance.</summary>
public sealed class AntDesignSelectLayout : DrawingPanel
{
    private readonly object _appearance = new();
    private readonly List<(DrawingElement Target, BindableProperty Property)> _values = new();
    private readonly List<IDisposable> _input = new();
    private DrawingComboBox? _owner;
    private DrawingResourceDictionary? _popupResources;
    private DrawingTextBox? _editor;
    private DrawingDataContentPresenter? _selection;
    private DrawingContentPresenter? _prefix, _suffix;
    private DrawingTextBlock? _placeholder;
    private DrawingButton? _clear;
    private DrawingButton? _dropDown;
    private AntDesignInputGlyph? _arrow;
    private AntDesignButtonLoading? _loading;
    private AntDesignInteractionBorder? _chrome;
    private bool _updating, _dirty = true, _unloaded;
    private double _leading, _trailing;
    // Typed subscriptions retain local resource overrides and live theme changes.
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token0Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken0", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token1Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken1", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token2Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken2", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token3Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken3", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token4Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken4", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token5Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken5", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token6Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken6", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token7Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken7", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token8Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken8", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token9Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken9", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token10Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken10", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token11Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken11", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token12Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken12", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token13Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken13", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token14Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken14", null);
    private static readonly BindableProperty<AntDesignSelectLayout, Brush?> Token15Property = BindableProperty<AntDesignSelectLayout, Brush?>.Create("SelectToken15", null);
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


    public AntDesignSelectLayout()
    {
        AntDesignSelectMetrics.Attach(this);
        foreach (var token in Tokens) SetDynamicResource(token.Property, token.Key);
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    private void Connect()
    {
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingComboBox;
        if (!ReferenceEquals(owner, _owner))
        {
            Disconnect(); _owner = owner;
            if (owner is not null)
            {
                _popupResources = DrawingSelectPopupResources.Create(); owner.DropDownPopup.Resources.MergedDictionaries.Add(_popupResources);
                owner.PropertyChanged += Changed; owner.StyleChanged += StateChanged;
                foreach (var routed in new[] { DrawingInputRoutedEvents.PointerEntered, DrawingInputRoutedEvents.PointerExited, DrawingInputRoutedEvents.PointerMoved })
                    _input.Add(DrawingTree.AddHandler(owner, routed, (_, _) => StateChanged(null, EventArgs.Empty)));
            }
        }
        UpdateAppearance();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) { if (!_updating) { _dirty = true; UpdateAppearance(); InvalidateMeasure(); } }
    private void StateChanged(object? sender, EventArgs e) { if (!_updating) { _dirty = true; UpdateAppearance(); } }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (!_updating) { _dirty = true; UpdateAppearance(); } }
    private Brush? Token(string name)
    { foreach (var entry in Tokens) if (entry.Key == "antd." + name) return (Brush?)GetValue(entry.Property); return null; }
    private void Set(DrawingElement target, BindableProperty property, object? value, bool part = false)
    {
        if (!_values.Any(entry => ReferenceEquals(entry.Target, target) && ReferenceEquals(entry.Property, property))) _values.Add((target, property));
        target.SetValueFromProvider(property, value, part ? BindableValuePriority.StyleTrigger : BindableValuePriority.ThemeTrigger, _appearance);
    }
    private void UpdateAppearance()
    {
        if (!_dirty || _updating || _owner is not { IsDisposed: false } owner || owner.TemplateNameScope is not { } names) return;
        _editor = names.Find<DrawingTextBox>("PART_EditableTextBox"); _selection = names.Find<DrawingDataContentPresenter>("PART_SelectionBox");
        _prefix = names.Find<DrawingContentPresenter>("PART_Prefix"); _suffix = names.Find<DrawingContentPresenter>("PART_Suffix");
        _placeholder = names.Find<DrawingTextBlock>("PART_Placeholder"); _clear = names.Find<DrawingButton>("PART_ClearButton");
        _arrow = names.Find<AntDesignInputGlyph>("PART_Arrow"); _loading = names.Find<AntDesignButtonLoading>("PART_Loading"); _chrome = names.Find<AntDesignInteractionBorder>("PART_SelectChrome");
        _dropDown = names.Find<DrawingButton>("PART_DropDownButton"); // optional: AutoCompleteBox list-all button
        if (_editor is null || _selection is null || _prefix is null || _suffix is null || _placeholder is null || _clear is null || _arrow is null || _loading is null || _chrome is null) return;
        _updating = true;
        try
        {
            using var update = DrawingUpdates.Begin(owner); using var styles = DrawingStyles.BeginUpdate();
            var size = SelectAssist.GetSize(owner); var variant = SelectAssist.GetVariant(owner); var status = owner.HasValidationErrors ? InputStatus.Error : SelectAssist.GetStatus(owner);
            var small = size == InputSize.Small; var large = size == InputSize.Large;
            Set(owner, HeightProperty, GetValue(AntDesignSelectMetrics.Height) * AntDesignSelectMetrics.SizeScale(size)); Set(owner, FontSizeProperty, AntDesignSelectMetrics.FontSize(this, size));
            Set(owner, CornerRadiusProperty, AntDesignSelectMetrics.Corners(this, size, variant));
            Set(owner, BorderThicknessProperty, variant == InputVariant.Borderless ? Thickness.Zero : new Thickness(1d));
            Set(owner, DrawingComboBox.DropDownGapProperty, GetValue(AntDesignSelectMetrics.Gap));
            var enabled = owner.IsInputEnabled; var focused = DrawingFocus.IsFocusWithin(owner) || owner.IsDropDownOpen;
            var hover = enabled && (VisualRoot as IDrawingPointerPresence)?.IsMouseOver(owner) == true;
            var active = Token(status == InputStatus.Error ? "error" : status == InputStatus.Warning ? "warning" : "primary");
            var border = focused ? active : hover ? Token(status == InputStatus.Error ? "error-hover" : status == InputStatus.Warning ? "warning-hover" : "primary-hover") : status == InputStatus.None ? Token("border") : active;
            Brush? background = variant is InputVariant.Borderless or InputVariant.Underlined ? Brushes.Transparent : Token("surface");
            if (variant == InputVariant.Filled)
            {
                background = focused ? Token("surface") : status == InputStatus.Error ? Token("error-surface") : status == InputStatus.Warning ? Token("warning-surface") : Token(hover ? "input-filled-hover" : "fill-tertiary");
                if (!focused) border = Brushes.Transparent;
            }
            if (!enabled) { background = variant == InputVariant.Borderless ? Brushes.Transparent : Token("surface-disabled"); border = variant is InputVariant.Borderless or InputVariant.Filled ? Brushes.Transparent : Token("border"); }
            Set(owner, BackgroundProperty, background); Set(owner, BorderBrushProperty, variant == InputVariant.Borderless ? Brushes.Transparent : border);
            Set(owner, DrawingComboBox.ForegroundProperty, Token(enabled ? "text" : "text-disabled"));
            Set(_chrome, AntDesignInteractionBorder.IsUnderlinedProperty, variant == InputVariant.Underlined, true);
            Set(_chrome, AntDesignInteractionBorder.HaloEnabledProperty, enabled && variant is InputVariant.Outlined or InputVariant.Filled, true);
            Set(_chrome, AntDesignInteractionBorder.HaloBrushProperty, active, true);
            Set(_editor, FontSizeProperty, owner.FontSize, true); Set(_editor, DrawingTextBox.LineHeightProperty, large ? 24d : 22d, true);
            Set(_editor, DrawingTextBox.PlaceholderProperty, owner.IsSearchEnabled && owner.SelectedIndex >= 0 ? owner.Text : owner.PlaceholderText, true);
            Set(_editor, DrawingTextBox.PlaceholderBrushProperty, owner.PlaceholderBrush ?? Token("text-disabled"), true);
            Set(_editor, IsVisibleProperty, owner.IsEditable, true);
            Set(_selection, IsVisibleProperty, !owner.IsEditable && owner.SelectedIndex >= 0, true);
            var content = owner.SelectedIndex >= 0 ? owner.SelectionBoxItem : null;
            var template = owner.SelectedIndex >= 0 ? owner.SelectionBoxItemTemplate ?? owner.ItemTemplate : null;
            if (!ReferenceEquals(_selection.Content, content) || !ReferenceEquals(_selection.ContentTemplate, template))
            {
                Set(_selection, DrawingContentPresenter.ContentTemplateProperty, null, true);
                Set(_selection, DrawingContentPresenter.ContentProperty, content, true);
                Set(_selection, DrawingContentPresenter.ContentTemplateProperty, template, true);
            }
            Set(_placeholder, IsVisibleProperty, !owner.IsEditable && owner.SelectedIndex < 0, true);
            Set(_placeholder, DrawingTextBlock.ForegroundProperty, owner.PlaceholderBrush ?? Token("text-disabled"), true);
            var loading = SelectAssist.GetIsLoading(owner) || owner.IsSearching;
            var clear = SelectAssist.GetAllowClear(owner) && owner.CanClear && (hover || focused) && !loading;
            Set(_clear, DrawingButton.CommandProperty, owner.ClearCommand, true);
            Set(_clear, IsVisibleProperty, clear, true); Set(_clear, DrawingContentControl.ForegroundProperty, Token(_clear.IsHovered ? "text" : "placeholder"), true);
            Set(_arrow, IsVisibleProperty, !owner.IsSuggestionOnly && !loading && !clear && _suffix.Content is null, true);
            Set(_arrow, AntDesignInputGlyph.ForegroundProperty, Token(enabled ? "placeholder" : "text-disabled"), true);
            if (_dropDown is not null)
            {
                Set(_dropDown, IsVisibleProperty, owner is DrawingAutoCompleteBox { ShowDropDownButton: true } && !loading && !clear && _suffix.Content is null, true);
                Set(_dropDown, DrawingContentControl.ForegroundProperty, Token(enabled ? "placeholder" : "text-disabled"), true);
            }
            Set(_loading, IsVisibleProperty, loading, true); Set(_loading, AntDesignButtonLoading.ForegroundProperty, active, true);
            if (_selection.PresentedContent is DrawingTextBlock label && owner.ItemTemplate is null)
            { Set(label, DrawingTextBlock.TrimmingProperty, MicroSugar.Mxui.Rendering.TextLayoutTrimming.CharacterEllipsis, true); Set(label, FontSizeProperty, owner.FontSize, true); }
            _dirty = false;
        }
        finally { _updating = false; }
    }
    private static bool HasContent(DrawingContentPresenter p) => p.Content is not null || p.ContentTemplate is not null;
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); if (_owner is not { } owner || _prefix is null || _suffix is null || _editor is null || _selection is null || _placeholder is null || _chrome is null || _arrow is null || _clear is null || _loading is null) return Size.Zero;
        var h = owner.Height >= 0 && !double.IsPositiveInfinity(owner.Height) ? owner.Height : GetValue(AntDesignSelectMetrics.Height); var padding = AntDesignSelectMetrics.Insets(this, SelectAssist.GetSize(owner));
        _prefix.Measure(constraint.Width, h); _suffix.Measure(constraint.Width, h);
        _leading = HasContent(_prefix) ? _prefix.DesiredSize.Width + 8 : 0;
        _trailing = HasContent(_suffix) ? _suffix.DesiredSize.Width + 8 : 20;
        var contentWidth = Math.Max(0, constraint.Width - padding.Horizontal - _leading - _trailing);
        foreach (var item in new DrawingElement[] { _editor, _selection, _placeholder }) item.Measure(contentWidth, Math.Max(0, h - 2 - padding.Vertical));
        _chrome.Measure(constraint.Width, h); _clear.Measure(14, 14); _arrow.Measure(12, 12); _loading.Measure(14, 14); _dropDown?.Measure(16, 16);
        return new Size(Math.Min(constraint.Width, Math.Max(120, _leading + _trailing + padding.Horizontal + _selection.DesiredSize.Width)), h);
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_owner is not { } owner || _prefix is null || _suffix is null || _editor is null || _selection is null || _placeholder is null || _chrome is null || _arrow is null || _clear is null || _loading is null) return;
        var padding = AntDesignSelectMetrics.Insets(this, SelectAssist.GetSize(owner));
        _chrome.Arrange(new Rect(0, 0, size.Width, size.Height));
        // DrawingElement.Arrange converts logical slots for inherited RTL.
        static void Slot(DrawingElement child, Rect rect) => child.Arrange(rect);
        var bounds = new Rect(padding.Left + _leading, 1 + padding.Top, Math.Max(0, size.Width - padding.Horizontal - _leading - _trailing), Math.Max(0, size.Height - 2 - padding.Vertical));
        Slot(_editor, bounds); Slot(_selection, bounds); Slot(_placeholder, bounds);
        Slot(_prefix, new Rect(padding.Left, (size.Height - _prefix.DesiredSize.Height) / 2, _prefix.DesiredSize.Width, _prefix.DesiredSize.Height));
        Slot(_suffix, new Rect(size.Width - padding.Right - _suffix.DesiredSize.Width, (size.Height - _suffix.DesiredSize.Height) / 2, _suffix.DesiredSize.Width, _suffix.DesiredSize.Height));
        foreach (var item in new DrawingElement[] { _arrow, _clear, _loading }) { var extent = item == _arrow ? 12d : 14d; Slot(item, new Rect(size.Width - padding.Right - extent, (size.Height - extent) / 2, extent, extent)); }
        // Centred on the Select arrow, with a 16 DIP hit target.
        if (_dropDown is not null) Slot(_dropDown, new Rect(size.Width - padding.Right - 14, (size.Height - 16) / 2, 16, 16));
    }
    private void Disconnect()
    {
        if (_owner is { } owner) { owner.PropertyChanged -= Changed; owner.StyleChanged -= StateChanged; if (_popupResources is not null) owner.DropDownPopup.Resources.MergedDictionaries.Remove(_popupResources); }
        _popupResources = null; foreach (var lease in _input) lease.Dispose(); _input.Clear();
        _updating = true;
        try { foreach (var entry in _values) if (!entry.Target.IsDisposed) entry.Target.ClearValueFromProvider(entry.Property, _appearance); _values.Clear(); }
        finally { _updating = false; }
        _owner = null; _dirty = true;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
