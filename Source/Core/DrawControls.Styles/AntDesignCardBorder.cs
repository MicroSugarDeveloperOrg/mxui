using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Optional Card shadow and hover policy, scoped to its template. Does not intercept input.</summary>
public sealed class AntDesignCardBorder : DrawingBorder
{
    public static readonly BindableProperty<AntDesignCardBorder, CardSize> SizeProperty = BindableProperty<AntDesignCardBorder, CardSize>.Create(nameof(Size), CardSize.Medium, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignCardBorder, CardVariant> VariantProperty = BindableProperty<AntDesignCardBorder, CardVariant>.Create(nameof(Variant), CardVariant.Outlined, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignCardBorder, bool> IsInnerProperty = BindableProperty<AntDesignCardBorder, bool>.Create(nameof(IsInner), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignCardBorder, bool> IsLoadingProperty = BindableProperty<AntDesignCardBorder, bool>.Create(nameof(IsLoading), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignCardBorder, Brush?> InnerHeaderBrushProperty = BindableProperty<AntDesignCardBorder, Brush?>.Create(nameof(InnerHeaderBrush), null, options: BindablePropertyOptions.AffectsRender);
    public CardSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public CardVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public bool IsInner { get => GetValue(IsInnerProperty); set => SetValue(IsInnerProperty, value); }
    public bool IsLoading { get => GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    public Brush? InnerHeaderBrush { get => GetValue(InnerHeaderBrushProperty); set => SetValue(InnerHeaderBrushProperty, value); }
    public static readonly BindableProperty<AntDesignCardBorder, bool> IsHoverableProperty = BindableProperty<AntDesignCardBorder, bool>.Create(nameof(IsHoverable), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsHoverable { get => GetValue(IsHoverableProperty); set => SetValue(IsHoverableProperty, value); }
    public static readonly BindableProperty<AntDesignCardBorder, double> BaseShadowProperty = BindableProperty<AntDesignCardBorder, double>.Create(nameof(BaseShadow), 0d, options: BindablePropertyOptions.AffectsRender);
    public double BaseShadow { get => GetValue(BaseShadowProperty); set => SetValue(BaseShadowProperty, value); }
    public static readonly BindableProperty<AntDesignCardBorder, double> ShadowAmountProperty = BindableProperty<AntDesignCardBorder, double>.Create(nameof(ShadowAmount), 0d, options: BindablePropertyOptions.AffectsRender);
    public double ShadowAmount { get => GetValue(ShadowAmountProperty); set => SetValue(ShadowAmountProperty, value); }
    public static readonly BindableProperty<AntDesignCardBorder, Brush?> ShadowBrushProperty = BindableProperty<AntDesignCardBorder, Brush?>.Create(nameof(ShadowBrush), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? ShadowBrush { get => GetValue(ShadowBrushProperty); set => SetValue(ShadowBrushProperty, value); }
    private DrawingControl? _owner;
    private readonly List<IDisposable> _input = new();
    private bool _unloaded;
    private double _target = double.NaN;
    private readonly object _appearanceToken = new();
    private readonly List<(DrawingElement Target, BindableProperty Property)> _appearanceTargets = new();
    private bool _appearanceCurrent;
    public AntDesignCardBorder()
    { Loaded += (_, _) => { _unloaded = false; Connect(); }; Unloaded += (_, _) => { _unloaded = true; Disconnect(); }; }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = !IsDisposed && !_unloaded && VisualRoot is not null ? DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingControl : null;
        if (ReferenceEquals(owner, _owner)) return;
        Disconnect(); _owner = owner;
        if (owner is null) return;
        owner.PropertyChanged += OwnerChanged;
        foreach (var routed in new[] { DrawingInputRoutedEvents.PointerEntered, DrawingInputRoutedEvents.PointerExited, DrawingInputRoutedEvents.PointerMoved })
            _input.Add(DrawingTree.AddHandler(owner, routed, (_, _) => UpdateShadow()));
        UpdateAppearance(); UpdateShadow();
    }
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName is nameof(IsEnabled) or nameof(IsVisible)) UpdateShadow(); }
    private void UpdateShadow()
    {
        var over = _owner is { IsInputEnabled: true, IsVisible: true } owner && (VisualRoot as IDrawingPointerPresence)?.IsMouseOver(owner) == true;
        var target = IsHoverable && over ? 1 : BaseShadow;
        if (_target == target || IsDisposed) return;
        _target = target; ShadowAmount = target;
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        using var update = DrawingUpdates.Begin(_owner ?? (IDrawingElement)this); using var styles = DrawingStyles.BeginUpdate();
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == IsHoverableProperty || property == BaseShadowProperty) UpdateShadow();
        if (property == SizeProperty || property == VariantProperty || property == IsInnerProperty || property == IsLoadingProperty || property == InnerHeaderBrushProperty)
        { _appearanceCurrent = false; UpdateAppearance(); }
    }
    private void SetAppearance(DrawingElement? target, BindableProperty property, object? value, BindableValuePriority priority = BindableValuePriority.StyleTrigger)
    {
        if (target is null || target.IsDisposed) return;
        if (!_appearanceTargets.Any(entry => ReferenceEquals(entry.Target, target) && ReferenceEquals(entry.Property, property))) _appearanceTargets.Add((target, property));
        target.SetValueFromProvider(property, value, priority, _appearanceToken);
    }
    private void UpdateAppearance()
    {
        if (_appearanceCurrent || IsDisposed || _owner is not DrawingContentControl owner || owner.TemplateNameScope is not { } names) return;
        _appearanceCurrent = true;
        using var update = DrawingUpdates.Begin(owner); using var styles = DrawingStyles.BeginUpdate();
        var small = Size == CardSize.Small;
        SetAppearance(owner, DrawingContentControl.PaddingProperty, new Thickness(small ? 12 : 24), BindableValuePriority.ThemeTrigger);
        SetAppearance(owner, BorderThicknessProperty, new Thickness(Variant == CardVariant.Borderless ? 0d : 1d), BindableValuePriority.ThemeTrigger);
        var header = names.Find<DrawingBorder>("PART_Header");
        SetAppearance(header, MinHeightProperty, small || IsInner ? 38d : 56d);
        SetAppearance(header, DrawingContentPresenter.PaddingProperty, new Thickness(small ? 12 : 24, 0));
        SetAppearance(header, BackgroundProperty, IsInner ? InnerHeaderBrush : null);
        SetAppearance(names.Find<DrawingHeaderContentPresenter>("PART_HeaderPresenter"), FontSizeProperty, small || IsInner ? 14d : 16d);
        SetAppearance(names.Find<DrawingContentPresenter>("PART_ContentPresenter"), IsVisibleProperty, !IsLoading);
        SetAppearance(names.Find<AntDesignCardSkeleton>("PART_Loading"), IsVisibleProperty, IsLoading);
        BaseShadow = Variant == CardVariant.Borderless ? .35 : 0;
    }
    protected override Size MeasureOverride(Size constraint) { UpdateAppearance(); return base.MeasureOverride(constraint); }
    protected override void ArrangeOverride(Size size)
    { UpdateAppearance(); base.ArrangeOverride(size); LocalInkBounds = new Rect(-8, -6, size.Width + 16, size.Height + 18); }
    protected override void OnDraw(IDrawingContext context)
    {
        UpdateShadow();
        if (ShadowBrush is SolidColorBrush brush && ShadowAmount > 0 && LayoutRect.Width > 0 && LayoutRect.Height > 0)
            for (var spread = 6; spread >= 1; spread--)
            {
                var color = brush.Color; var alpha = Math.Min(1, ShadowAmount) * (7 - spread) * .006;
                var corners = CornerRadius.Deflate(-spread);
                context.StrokePath(DrawingRoundedRectangle.GetPath(new Rect(-spread, 1 - spread / 2d, LayoutRect.Width + spread * 2, LayoutRect.Height + spread * 2), corners),
                    Color.FromArgb((byte)Math.Round(color.A * alpha), color.R, color.G, color.B), 2);
            }
        base.OnDraw(context);
    }
    private void Disconnect()
    {
        foreach (var input in _input) input.Dispose(); _input.Clear();
        if (_owner is not null) _owner.PropertyChanged -= OwnerChanged;
        using var update = DrawingUpdates.Begin(this); using var styles = DrawingStyles.BeginUpdate();
        foreach (var entry in _appearanceTargets.ToArray()) if (!entry.Target.IsDisposed) entry.Target.ClearValueFromProvider(entry.Property, _appearanceToken);
        _appearanceTargets.Clear(); _appearanceCurrent = false; _owner = null; _target = double.NaN;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
