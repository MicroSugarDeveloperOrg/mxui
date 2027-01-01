using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Multi-select input chrome and scoped dropdown appearance, withdrawn with the template.</summary>
public sealed class AntDesignMultiSelectLayout : DrawingPanel
{
    private DrawingMultiSelect? _owner;
    private DrawingResourceDictionary? _popupResources;
    private readonly object _appearance = new();
    private readonly List<(DrawingElement Target, BindableProperty Property)> _values = new();
    private readonly List<IDisposable> _input = new();
    private AntDesignInteractionBorder? _chrome;
    private AntDesignMultiSelectPresenter? _selection;
    private DrawingTextBox? _editor;
    private DrawingButton? _clear, _toggle;
    private DrawingTextBlock? _placeholder, _overflowText;
    private DrawingBorder? _overflow;
    private bool _dirty = true, _updating, _unloaded;
    private bool _lastFocused, _lastEnabled, _lastHover;
    private static readonly string[] TokenNames = { "surface", "surface-disabled", "text", "text-disabled", "border", "primary", "primary-hover", "error", "warning", "placeholder", "fill-tertiary" };
    private static readonly BindableProperty<AntDesignMultiSelectLayout, Brush?>[] Tokens = TokenNames.Select((_, index) => BindableProperty<AntDesignMultiSelectLayout, Brush?>.Create("MultiSelectToken" + index, null)).ToArray();
    private static readonly BindableProperty<AntDesignMultiSelectLayout, double> PlatformMinimumProperty =
        BindableProperty<AntDesignMultiSelectLayout, double>.Create("MultiSelectPlatformMinimum", 0d, options: BindablePropertyOptions.AffectsMeasure);
    private static readonly AdaptiveValue<double> PlatformMinimum = new(() => 0d,
        new AdaptiveCase<double>(new AdaptiveCondition(platform: AdaptivePlatform.Android), DrawingStyleValueFactory.DynamicResource("antd.touch-target.android")),
        new AdaptiveCase<double>(new AdaptiveCondition(platform: AdaptivePlatform.IOS), DrawingStyleValueFactory.DynamicResource("antd.touch-target.ios")));
    public AntDesignMultiSelectLayout()
    {
        AntDesignSelectMetrics.Attach(this);
        for (var i = 0; i < Tokens.Length; i++) SetDynamicResource(Tokens[i], "antd." + TokenNames[i]);
        BindableValueSubscription.ApplyLocal(this, PlatformMinimumProperty, PlatformMinimum);
        Loaded += (_, _) => { _unloaded = false; Connect(); }; Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    private Brush? Token(string name) => GetValue(Tokens[Array.IndexOf(TokenNames, name)]);
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingMultiSelect;
        if (owner is not null && (owner.IsDisposed || !ReferenceEquals(owner.TemplateRoot, this))) owner = null;
        if (!ReferenceEquals(owner, _owner))
        {
            Disconnect(); _owner = owner;
            if (owner is not null)
            {
                _popupResources = DrawingSelectPopupResources.Create(); owner.DropDownPopup.Resources.MergedDictionaries.Add(_popupResources);
                owner.PropertyChanged += Changed; owner.StyleChanged += StateChanged;
                foreach (var routed in new[] { DrawingInputRoutedEvents.PointerEntered, DrawingInputRoutedEvents.PointerExited, DrawingInputRoutedEvents.PointerMoved })
                    _input.Add(DrawingTree.AddHandler(owner, routed, (_, _) => StateChanged(owner, EventArgs.Empty), handledEventsToo: true));
            }
        }
        Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DrawingMultiSelect.Selection) or nameof(DrawingMultiSelect.SelectedItems) or nameof(DrawingMultiSelect.Candidates) or nameof(DrawingMultiSelect.SelectedValues) or nameof(DrawingMultiSelect.SelectionCount)) return;
        if (_updating) return; _dirty = true; Update();
        if (e.PropertyName is nameof(FontSize)) _selection?.Synchronize();
        if (e.PropertyName is "MultiSelectSize" or nameof(DrawingMultiSelect.Padding) or nameof(FontSize) or nameof(Height)) InvalidateMeasure();
    }
    private void StateChanged(object? sender, EventArgs e)
    {
        if (_updating || _owner is not { } owner) return;
        var focused = DrawingFocus.IsFocusWithin(owner) || owner.IsDropDownOpen;
        var enabled = owner.IsInputEnabled; var hover = enabled && (VisualRoot as IDrawingPointerPresence)?.IsMouseOver(owner) == true;
        if (_lastFocused == focused && _lastEnabled == enabled && _lastHover == hover) return;
        _dirty = true; Update();
    }
    private void Set(DrawingElement target, BindableProperty property, object? value, bool part = false)
    {
        if (!_values.Any(entry => ReferenceEquals(entry.Target, target) && ReferenceEquals(entry.Property, property))) _values.Add((target, property));
        target.SetValueFromProvider(property, value, part ? BindableValuePriority.StyleTrigger : BindableValuePriority.ThemeTrigger, _appearance);
    }
    private void Clear(DrawingElement target, BindableProperty property)
    {
        if (!target.IsDisposed) target.ClearValueFromProvider(property, _appearance);
    }
    private void Update()
    {
        if (!_dirty || _updating || _owner is not { IsDisposed: false } owner || owner.TemplateNameScope is not { } names) return;
        _chrome = names.Find<AntDesignInteractionBorder>("PART_Chrome"); _selection = names.Find<AntDesignMultiSelectPresenter>("PART_SelectionPresenter");
        _editor = names.Find<DrawingTextBox>("PART_EditableTextBox"); _clear = names.Find<DrawingButton>("PART_ClearButton"); _toggle = names.Find<DrawingButton>("PART_DropDownButton");
        _placeholder = names.Find<DrawingTextBlock>("PART_Placeholder");
        _overflow = names.Find<DrawingBorder>("PART_Overflow");
        _overflowText = names.Find<DrawingTextBlock>("PART_OverflowText");
        if (_chrome is null || _selection is null || _editor is null || _clear is null || _toggle is null || _placeholder is null) return;
        _updating = true;
        try
        {
            using var update = DrawingUpdates.Begin(owner); using var styles = DrawingStyles.BeginUpdate();
            var size = MultiSelectAssist.GetSize(owner); var variant = MultiSelectAssist.GetVariant(owner);
            var status = owner.HasValidationErrors ? InputStatus.Error : MultiSelectAssist.GetStatus(owner);
            var platformMinimum = GetValue(PlatformMinimumProperty);
            var isTouchPlatform = platformMinimum > 0;
            var h = GetValue(AntDesignSelectMetrics.Height) * AntDesignSelectMetrics.SizeScale(size);
            var tokenHeight = isTouchPlatform ? Math.Max(h - 8, 24d) : h - 8;
            var compact = tokenHeight <= 16d;
            var explicitHeight = owner.Height >= 0 && !double.IsInfinity(owner.Height);
            Set(owner, MinHeightProperty, explicitHeight ? h : Math.Max(platformMinimum, h));
            Set(owner, FontSizeProperty, AntDesignSelectMetrics.FontSize(this, size));
            Set(owner, DrawingMultiSelect.PaddingProperty, GetValue(AntDesignSelectMetrics.MultiplePadding));
            Set(owner, CornerRadiusProperty, AntDesignSelectMetrics.Corners(this, size, variant));
            Set(owner, BorderThicknessProperty, variant == InputVariant.Borderless ? Thickness.Zero : new Thickness(1d));
            var focused = DrawingFocus.IsFocusWithin(owner) || owner.IsDropDownOpen;
            var enabled = owner.IsInputEnabled; var hover = enabled && (VisualRoot as IDrawingPointerPresence)?.IsMouseOver(owner) == true;
            _lastFocused = focused; _lastEnabled = enabled; _lastHover = hover;
            var accent = Token(status == InputStatus.Error ? "error" : status == InputStatus.Warning ? "warning" : "primary");
            var border = !enabled ? Token("border") : focused ? accent : hover ? Token("primary-hover") : status == InputStatus.None ? Token("border") : accent;
            var background = variant is InputVariant.Borderless or InputVariant.Underlined ? Brushes.Transparent : Token("surface");
            if (variant == InputVariant.Filled) { background = focused ? Token("surface") : Token("fill-tertiary"); if (!focused) border = Brushes.Transparent; }
            if (!enabled) background = variant == InputVariant.Borderless ? Brushes.Transparent : Token("surface-disabled");
            Set(owner, BackgroundProperty, background); Set(owner, BorderBrushProperty, variant == InputVariant.Borderless ? Brushes.Transparent : border);
            Set(owner, DrawingMultiSelect.ForegroundProperty, Token(enabled ? "text" : "text-disabled"));
            Set(_chrome, AntDesignInteractionBorder.IsUnderlinedProperty, variant == InputVariant.Underlined, true);
            Set(_chrome, AntDesignInteractionBorder.HaloEnabledProperty, enabled && variant is InputVariant.Outlined or InputVariant.Filled, true);
            Set(_chrome, AntDesignInteractionBorder.HaloBrushProperty, accent, true);
            Set(_selection, AntDesignMultiSelectPresenter.TokenHeightProperty, tokenHeight, true);
            Set(_editor, FontSizeProperty, owner.FontSize, true);
            Set(_placeholder, DrawingTextBlock.ForegroundProperty, Token("placeholder"), true);
            if (compact)
            {
                var editorHeight = Math.Max(tokenHeight, h - 2);
                var bleed = Math.Max(0d, (editorHeight - tokenHeight) / 2d);
                var bleedMargin = bleed > 0 ? new Thickness(0, -bleed, 0, -bleed) : Thickness.Zero;
                var compactTagFontSize = !HasExplicitFontSize(owner) ? 12d : owner.FontSize;
                Set(_editor, HeightProperty, editorHeight, true);
                Set(_editor, MarginProperty, bleedMargin, true);
                Set(_editor, DrawingTextBox.LineHeightProperty, (double?)null, true);
                Set(_placeholder, ClipToBoundsProperty, false, true);
                Set(_placeholder, FontSizeProperty, owner.FontSize, true);
                Set(_placeholder, MarginProperty, bleedMargin, true);
                Set(_placeholder, DrawingTextBlock.LineHeightProperty, (double?)null, true);
                if (_overflow is not null)
                {
                    Set(_overflow, ClipToBoundsProperty, false, true);
                    Set(_overflow, HeightProperty, tokenHeight, true);
                }
                if (_overflowText is not null)
                {
                    Set(_overflowText, ClipToBoundsProperty, false, true);
                    Set(_overflowText, FontSizeProperty, compactTagFontSize, true);
                    Set(_overflowText, MarginProperty, bleedMargin, true);
                    Set(_overflowText, DrawingTextBlock.LineHeightProperty, (double?)null, true);
                }
            }
            else
            {
                Set(_editor, HeightProperty, tokenHeight, true);
                Clear(_editor, MarginProperty);
                Set(_editor, DrawingTextBox.LineHeightProperty, (double?)22d, true);
                Clear(_placeholder, ClipToBoundsProperty);
                Clear(_placeholder, FontSizeProperty);
                Clear(_placeholder, MarginProperty);
                Clear(_placeholder, DrawingTextBlock.LineHeightProperty);
                if (_overflow is not null)
                {
                    Clear(_overflow, ClipToBoundsProperty);
                    Set(_overflow, HeightProperty, tokenHeight, true);
                }
                if (_overflowText is not null)
                {
                    Clear(_overflowText, ClipToBoundsProperty);
                    Clear(_overflowText, FontSizeProperty);
                    Clear(_overflowText, MarginProperty);
                    Clear(_overflowText, DrawingTextBlock.LineHeightProperty);
                }
            }
            Set(_clear, DrawingContentControl.ForegroundProperty, Token("placeholder"), true);
            Set(_toggle, DrawingContentControl.ForegroundProperty, Token(enabled ? "placeholder" : "text-disabled"), true);
            Set(_clear, IsVisibleProperty, MultiSelectAssist.GetAllowClear(owner) && owner.CanClear && (hover || focused), true);
            Set(_clear, IsEnabledProperty, owner.CanClear, true);
            _dirty = false;
        }
        finally { _updating = false; }
    }
    internal static bool HasExplicitFontSize(DrawingElement element)
        => element.GetValueSource(FontSizeProperty) is ValueSource.Local or ValueSource.Binding or ValueSource.Style or ValueSource.StyleTrigger or ValueSource.Template or ValueSource.Animation;
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == PlatformMinimumProperty || Tokens.Contains(property) || AntDesignSelectMetrics.Contains(property)) { _dirty = true; Update(); InvalidateMeasure(); } }
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); Update();
        if (_owner is not { } owner || _selection is null) return Size.Zero;
        var inset = owner.Padding; var border = owner.BorderThickness;
        var isTouch = GetValue(PlatformMinimumProperty) > 0;
        var toggleW = isTouch ? 32d : 20d;
        var clearW = isTouch ? 32d : 14d;
        var right = MultiSelectAssist.GetAllowClear(owner) && owner.HasSelection
            ? (isTouch ? clearW + toggleW : 44d)
            : (isTouch ? toggleW : 24d);
        _selection.Measure(Math.Max(0, constraint.Width - inset.Left - inset.Right - border.Horizontal - right), Math.Max(0, constraint.Height - inset.Top - inset.Bottom - border.Vertical));
        _clear?.Measure(clearW, isTouch ? owner.MinHeight : 14);
        _toggle?.Measure(toggleW, isTouch ? owner.MinHeight : 20);
        return new Size(_selection.DesiredSize.Width + inset.Left + inset.Right + border.Horizontal + right, Math.Max(owner.MinHeight, _selection.DesiredSize.Height + inset.Top + inset.Bottom + border.Vertical));
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_owner is not { } owner || _selection is null) return;
        var inset = owner.Padding; var border = owner.BorderThickness;
        var isTouch = GetValue(PlatformMinimumProperty) > 0;
        var toggleW = isTouch ? 32d : 20d;
        var clearW = isTouch ? 32d : 14d;
        var right = MultiSelectAssist.GetAllowClear(owner) && owner.HasSelection
            ? (isTouch ? clearW + toggleW : 44d)
            : (isTouch ? toggleW : 24d);
        var innerWidth = Math.Max(0, size.Width - inset.Left - inset.Right - border.Horizontal - right);
        var innerHeight = Math.Max(0, size.Height - inset.Top - inset.Bottom - border.Vertical);
        var selectionHeight = Math.Min(innerHeight, _selection.DesiredSize.Height);
        var selectionTop = inset.Top + border.Top + Math.Max(0, (innerHeight - selectionHeight) / 2d);
        _chrome?.Arrange(new Rect(0, 0, size.Width, size.Height));
        _selection.Arrange(new Rect(inset.Left + border.Left, selectionTop, innerWidth, selectionHeight));
        if (isTouch)
        {
            _toggle?.Arrange(new Rect(Math.Max(0, size.Width - toggleW), 0, toggleW, size.Height));
            _clear?.Arrange(new Rect(Math.Max(0, size.Width - toggleW - clearW), 0, clearW, size.Height));
        }
        else
        {
            _toggle?.Arrange(new Rect(Math.Max(0, size.Width - 24), (size.Height - 20) / 2, 20, 20));
            _clear?.Arrange(new Rect(Math.Max(0, size.Width - 42), (size.Height - 14) / 2, 14, 14));
        }
    }
    private void Disconnect()
    {
        if (_owner is { } owner) { owner.PropertyChanged -= Changed; owner.StyleChanged -= StateChanged; if (_popupResources is not null) owner.DropDownPopup.Resources.MergedDictionaries.Remove(_popupResources); }
        _popupResources = null; foreach (var lease in _input) lease.Dispose(); _input.Clear();
        _updating = true;
        try { foreach (var (target, property) in _values) if (!target.IsDisposed) target.ClearValueFromProvider(property, _appearance); _values.Clear(); }
        finally { _updating = false; }
        _owner = null; _dirty = true;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
