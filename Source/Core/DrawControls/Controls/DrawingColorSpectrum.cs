using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Independent, lookless two-component HSV input. <see cref="Components"/> chooses the plotted pair (first on X or
/// around the ring, second on Y or along the radius); the third stays fixed. Ranges limit each component. Hue is
/// retained at gray/black. Values use physical left-to-right color coordinates, independent of text direction.</summary>
[DrawingTemplateContract]
[DrawingPseudoClasses("pressed", "large-selector", "dark-selector", "light-selector")]
[DrawingTemplatePart("PART_Spectrum", typeof(DrawingColorSpectrumPresenter), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingColorSpectrum : DrawingTemplatedControl, IDrawingDragCaptureElement, IDrawingPointerInputOwner
{
    private static readonly IReadOnlyList<DrawingTemplatePart> Parts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingColorSpectrumPresenter>("PART_Spectrum", DrawingTemplatePartRequirement.Optional),
    });
    public override IReadOnlyList<DrawingTemplatePart> TemplateParts => Parts;

    public bool OwnsPointerInput => true;
    public bool IsPointerDragging => _pointer is not null;
    private bool _largeSelector;
    /// <summary>Standard ColorSpectrum :pressed, :large-selector (touch or pen press) and :dark-selector / :light-selector
    /// (the selector contrasting with the selected colour).</summary>
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (_pointer is not null) yield return "pressed";
        if (_pointer is not null && _largeSelector) yield return "large-selector";
        yield return DrawingColorSelectorContrast.NeedsDarkSelector(SelectedColor) ? "dark-selector" : "light-selector";
    }
    public static readonly BindableProperty<DrawingColorSpectrum, Color> SelectedColorProperty =
        BindableProperty<DrawingColorSpectrum, Color>.Create(nameof(SelectedColor), Colors.Black,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (s, _, _) => s.FromColor());
    public static readonly BindableProperty<DrawingColorSpectrum, double> HueProperty =
        BindableProperty<DrawingColorSpectrum, double>.Create(nameof(Hue), 0d, validateValue: static (_, v) => DrawingRangeBase.Finite(v) && v >= 0 && v <= 360,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (s, _, _) => s.FromComponents(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorSpectrum, double> SaturationProperty =
        BindableProperty<DrawingColorSpectrum, double>.Create(nameof(Saturation), 0d, validateValue: static (_, v) => Unit(v),
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (s, _, _) => s.FromComponents(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorSpectrum, double> ValueProperty =
        BindableProperty<DrawingColorSpectrum, double>.Create(nameof(Value), 0d, validateValue: static (_, v) => Unit(v),
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (s, _, _) => s.FromComponents(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorSpectrum, double> AlphaProperty =
        BindableProperty<DrawingColorSpectrum, double>.Create(nameof(Alpha), 1d, validateValue: static (_, v) => Unit(v),
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (s, _, _) => s.FromComponents(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorSpectrum, HsvColor> HsvColorProperty =
        BindableProperty<DrawingColorSpectrum, HsvColor>.Create(nameof(HsvColor), new HsvColor(0, 0, 0),
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (s, _, v) => s.FromHsvColor(v));
    public static readonly BindableProperty<DrawingColorSpectrum, bool> IsReadOnlyProperty =
        BindableProperty<DrawingColorSpectrum, bool>.Create(nameof(IsReadOnly), false, propertyChanged: static (s, _, v) => { if (v) s._pointer = null; });
    /// <summary>The plotted pair; default SaturationValue (hue is the fixed third component).</summary>
    public static readonly BindableProperty<DrawingColorSpectrum, ColorSpectrumComponents> ComponentsProperty =
        BindableProperty<DrawingColorSpectrum, ColorSpectrumComponents>.Create(nameof(Components), ColorSpectrumComponents.SaturationValue,
            validateValue: static (_, v) => v is >= ColorSpectrumComponents.HueSaturation and <= ColorSpectrumComponents.ValueSaturation,
            propertyChanged: static (s, _, _) => s.ComponentsChanged(), options: BindablePropertyOptions.AffectsRender);
    /// <summary>Box, or Ring (hue around the ring for HueSaturation / HueValue; other pairs keep the box).</summary>
    public static readonly BindableProperty<DrawingColorSpectrum, ColorSpectrumShape> ShapeProperty =
        BindableProperty<DrawingColorSpectrum, ColorSpectrumShape>.Create(nameof(Shape), ColorSpectrumShape.Box,
            validateValue: static (_, v) => v is ColorSpectrumShape.Box or ColorSpectrumShape.Ring, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorSpectrum, int> MinHueProperty = Limit(nameof(MinHue), 0, 359);
    public static readonly BindableProperty<DrawingColorSpectrum, int> MaxHueProperty = Limit(nameof(MaxHue), 359, 359);
    public static readonly BindableProperty<DrawingColorSpectrum, int> MinSaturationProperty = Limit(nameof(MinSaturation), 0, 100);
    public static readonly BindableProperty<DrawingColorSpectrum, int> MaxSaturationProperty = Limit(nameof(MaxSaturation), 100, 100);
    public static readonly BindableProperty<DrawingColorSpectrum, int> MinValueProperty = Limit(nameof(MinValue), 0, 100);
    public static readonly BindableProperty<DrawingColorSpectrum, int> MaxValueProperty = Limit(nameof(MaxValue), 100, 100);
    private static readonly BindablePropertyKey<DrawingColorSpectrum, HsvComponent> ThirdComponentKey =
        BindableProperty<DrawingColorSpectrum, HsvComponent>.CreateReadOnly(nameof(ThirdComponent), HsvComponent.Hue);
    public static readonly BindableProperty<DrawingColorSpectrum, HsvComponent> ThirdComponentProperty = ThirdComponentKey.BindableProperty;
    private static BindableProperty<DrawingColorSpectrum, int> Limit(string name, int initial, int maximum) =>
        BindableProperty<DrawingColorSpectrum, int>.Create(name, initial, validateValue: (_, v) => v >= 0 && v <= maximum,
            propertyChanged: static (s, _, _) => s.LimitsChanged(), options: BindablePropertyOptions.AffectsRender);

    public Color SelectedColor { get => GetValue(SelectedColorProperty); set => SetValue(SelectedColorProperty, value); }
    public double Hue { get => GetValue(HueProperty); set => SetValue(HueProperty, value); }
    public double Saturation { get => GetValue(SaturationProperty); set => SetValue(SaturationProperty, value); }
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Alpha { get => GetValue(AlphaProperty); set => SetValue(AlphaProperty, value); }
    public HsvColor HsvColor { get => GetValue(HsvColorProperty); set => SetValue(HsvColorProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public ColorSpectrumComponents Components { get => GetValue(ComponentsProperty); set => SetValue(ComponentsProperty, value); }
    public ColorSpectrumShape Shape { get => GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }
    public int MinHue { get => GetValue(MinHueProperty); set => SetValue(MinHueProperty, value); }
    public int MaxHue { get => GetValue(MaxHueProperty); set => SetValue(MaxHueProperty, value); }
    public int MinSaturation { get => GetValue(MinSaturationProperty); set => SetValue(MinSaturationProperty, value); }
    public int MaxSaturation { get => GetValue(MaxSaturationProperty); set => SetValue(MaxSaturationProperty, value); }
    public int MinValue { get => GetValue(MinValueProperty); set => SetValue(MinValueProperty, value); }
    public int MaxValue { get => GetValue(MaxValueProperty); set => SetValue(MaxValueProperty, value); }
    /// <summary>The component that stays fixed for the current <see cref="Components"/>.</summary>
    public HsvComponent ThirdComponent => GetValue(ThirdComponentProperty);
    public event EventHandler<ColorChangedEventArgs>? ColorChanged;
    private bool _synchronizing;
    private int? _pointer;
    private Color _reported = Colors.Black;
    private DrawingColorSpectrumPresenter? _surface;
    private static bool Unit(double v) => DrawingRangeBase.Finite(v) && v >= 0 && v <= 1;
    private DrawingControlDrag? _dragGesture;
    public DrawingColorSpectrum()
    {
        Focusable = true;
        PointerPressed += (_, e) =>
        {
            if (!IsInputEnabled || IsReadOnly || _pointer is not null || (_dragGesture = DrawingControlDrag.Begin(this, e)) is null) return;
            Focus(); _pointer = e.PointerId ?? 0; _largeSelector = e.Device is PointerDeviceType.Touch or PointerDeviceType.Pen; Move(e); InvalidateVisual();
        };
        PointerMoved += (_, e) => { if (_pointer == (e.PointerId ?? 0)) Move(e); };
        PointerReleased += (_, e) => { if (_pointer == (e.PointerId ?? 0) && _dragGesture?.End(e) == true) { Move(e); _pointer = null; _largeSelector = false; InvalidateVisual(); } };
        PointerCancelled += (_, e) => { if (e.PointerId is null || _pointer == e.PointerId) EndDrag(); };
        LostFocus += (_, _) => EndDrag();
        Interactions.Changed += (_, _) => EndDrag();
    }

    /// <summary>The (first, second) components plotted for <paramref name="components"/>.</summary>
    public static (HsvComponent First, HsvComponent Second) Axes(ColorSpectrumComponents components) => components switch
    {
        ColorSpectrumComponents.HueSaturation => (HsvComponent.Hue, HsvComponent.Saturation),
        ColorSpectrumComponents.HueValue => (HsvComponent.Hue, HsvComponent.Value),
        ColorSpectrumComponents.SaturationHue => (HsvComponent.Saturation, HsvComponent.Hue),
        ColorSpectrumComponents.ValueHue => (HsvComponent.Value, HsvComponent.Hue),
        ColorSpectrumComponents.ValueSaturation => (HsvComponent.Value, HsvComponent.Saturation),
        _ => (HsvComponent.Saturation, HsvComponent.Value)
    };
    /// <summary>The allowed range of a component in its own units (hue degrees, saturation and value 0..1).</summary>
    public (double Minimum, double Maximum) Range(HsvComponent component) => component switch
    {
        HsvComponent.Hue => (Math.Min(MinHue, MaxHue), Math.Max(MinHue, MaxHue)),
        HsvComponent.Saturation => (Math.Min(MinSaturation, MaxSaturation) / 100d, Math.Max(MinSaturation, MaxSaturation) / 100d),
        HsvComponent.Value => (Math.Min(MinValue, MaxValue) / 100d, Math.Max(MinValue, MaxValue) / 100d),
        _ => (0, 1)
    };
    /// <summary>True when the ring outline applies (hue is the angular component).</summary>
    public bool IsRing => Shape == ColorSpectrumShape.Ring && Axes(Components).First == HsvComponent.Hue;
    public double Get(HsvComponent component) => component switch
    { HsvComponent.Hue => Hue, HsvComponent.Saturation => Saturation, HsvComponent.Value => Value, _ => Alpha };

    public void SetHsv(double hue, double saturation, double value, double alpha = 1)
    {
        if (!DrawingRangeBase.Finite(hue) || !Unit(saturation) || !Unit(value) || !Unit(alpha)) throw new ArgumentOutOfRangeException(nameof(hue));
        if (IsDisposed) return;
        var normalized = (hue % 360 + 360) % 360;
        if (Hue == normalized && Saturation == saturation && Value == value && Alpha == alpha) return;
        using var update = DrawingUpdates.Begin(this);
        _synchronizing = true;
        try { Hue = normalized; Saturation = saturation; Value = value; Alpha = alpha; SelectedColor = Color.FromHsv(normalized, saturation, value, (byte)Math.Round(alpha * 255)); PublishHsv(); }
        finally { _synchronizing = false; }
        Changed();
    }
    private void FromComponents()
    {
        if (_synchronizing) return;
        _synchronizing = true;
        try { SelectedColor = Color.FromHsv(Hue, Saturation, Value, (byte)Math.Round(Alpha * 255)); PublishHsv(); }
        finally { _synchronizing = false; }
        Changed();
    }
    private void FromColor()
    {
        if (_synchronizing) return;
        var hsv = SelectedColor.ToHsv();
        _synchronizing = true;
        try { if (hsv.S > 0) Hue = hsv.H; Saturation = hsv.S; Value = hsv.V; Alpha = SelectedColor.A / 255d; PublishHsv(); }
        finally { _synchronizing = false; }
        Changed();
    }
    private void FromHsvColor(HsvColor hsv) { if (!_synchronizing) SetHsv(hsv.H, hsv.S, hsv.V, hsv.A); }
    private void PublishHsv() => HsvColor = new HsvColor(Hue % 360, Saturation, Value, Alpha);
    private void Changed()
    {
        var previous = _reported; _reported = SelectedColor;
        InvalidateVisual(); ColorChanged?.Invoke(this, new ColorChangedEventArgs(previous, _reported));
    }
    private void ComponentsChanged() { SetValue(ThirdComponentKey, Third(Components)); InvalidateVisual(); }
    private static HsvComponent Third(ColorSpectrumComponents components)
    {
        var (first, second) = Axes(components);
        return first != HsvComponent.Hue && second != HsvComponent.Hue ? HsvComponent.Hue :
            first != HsvComponent.Saturation && second != HsvComponent.Saturation ? HsvComponent.Saturation : HsvComponent.Value;
    }
    private void LimitsChanged()
    {
        if (IsDisposed || _synchronizing) return;
        // Keep the current color inside the limits of the plotted components.
        var (first, second) = Axes(Components);
        var hue = Clamp(HsvComponent.Hue, Hue, first, second); var saturation = Clamp(HsvComponent.Saturation, Saturation, first, second);
        var value = Clamp(HsvComponent.Value, Value, first, second);
        if (hue != Hue || saturation != Saturation || value != Value) SetHsv(hue, saturation, value, Alpha);
        else InvalidateVisual();
    }
    private double Clamp(HsvComponent component, double current, HsvComponent first, HsvComponent second)
    {
        if (component != first && component != second) return current;
        var (min, max) = Range(component); return Math.Max(min, Math.Min(max, current));
    }
    /// <summary>Sets the plotted components from normalized positions (0..1 within each range); the third is unchanged.</summary>
    public bool SetPosition(double first, double second)
    {
        if (IsDisposed || !IsInputEnabled || IsReadOnly || !DrawingRangeBase.Finite(first) || !DrawingRangeBase.Finite(second)) return false;
        var (a, b) = Axes(Components);
        double hue = Hue, saturation = Saturation, value = Value;
        void Assign(HsvComponent component, double t)
        {
            var (min, max) = Range(component); var v = min + Math.Max(0, Math.Min(1, t)) * (max - min);
            if (component == HsvComponent.Hue) hue = v; else if (component == HsvComponent.Saturation) saturation = v; else value = v;
        }
        Assign(a, first); Assign(b, second);
        SetHsv(hue, saturation, value, Alpha); return true;
    }
    /// <summary>Normalized position (0..1 within its range) of a component.</summary>
    public double Position(HsvComponent component)
    {
        var (min, max) = Range(component);
        return max > min ? Math.Max(0, Math.Min(1, (Get(component) - min) / (max - min))) : 0;
    }
    private void EndDrag()
    {
        if (_pointer is null) return;
        _pointer = null; _largeSelector = false; InvalidateVisual();
    }

    private void Move(PointerEventArgs e)
    {
        if (e.X is not double x || e.Y is not double y) return;
        for (IDrawingElement? part = _surface; part is not null && !ReferenceEquals(part, this); part = part.VisualParent)
        { x -= part.LayoutRect.X; y -= part.LayoutRect.Y; }
        var width = _surface?.LayoutRect.Width ?? LayoutRect.Width; var height = _surface?.LayoutRect.Height ?? LayoutRect.Height;
        if (width <= 0 || height <= 0) return;
        if (IsRing)
        {
            var radius = Math.Min(width, height) / 2; var dx = x - width / 2; var dy = height / 2 - y;
            var angle = (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360;
            SetPosition(angle / 360, radius > 0 ? Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / radius) : 0);
        }
        else SetPosition(Math.Max(0, Math.Min(1, x / width)), 1 - Math.Max(0, Math.Min(1, y / height)));
    }
    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingColorSpectrum));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingColorSpectrum));
    public static readonly RoutedCommand MoveUpCommand = new("MoveUp", typeof(DrawingColorSpectrum));
    public static readonly RoutedCommand MoveDownCommand = new("MoveDown", typeof(DrawingColorSpectrum));
    public static readonly RoutedCommand ToMinimumCommand = new("ToMinimum", typeof(DrawingColorSpectrum));
    public static readonly RoutedCommand ToMaximumCommand = new("ToMaximum", typeof(DrawingColorSpectrum));
    static DrawingColorSpectrum()
    {
        DrawingControlDrag.Register<DrawingColorSpectrum>();
        ControlKeyMap.Register<DrawingColorSpectrum>(
            static (owner, key, source, action) => { owner.HandleKey(key, action); },
            GestureModifiers.None,
            (Key.Left, MoveLeftCommand),
            (Key.Right, MoveRightCommand),
            (Key.Up, MoveUpCommand),
            (Key.Down, MoveDownCommand),
            (Key.Home, ToMinimumCommand),
            (Key.End, ToMaximumCommand));
    }

    private void HandleKey(KeyEventArgs e, Key action)
    {
        if (e.Handled || e.IsComposing || !IsFocused || !IsInputEnabled || IsReadOnly) return;
        var (a, b) = Axes(Components);
        var first = Position(a); var second = Position(b);
        switch (action)
        {
            case Key.Left: first -= .01; break; case Key.Right: first += .01; break;
            case Key.Up: second += .01; break; case Key.Down: second -= .01; break;
            case Key.Home: first = 0; break; case Key.End: first = 1; break; default: return;
        }
        SetPosition(Math.Max(0, Math.Min(1, first)), Math.Max(0, Math.Min(1, second))); e.Handled = true;
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    { base.OnApplyTemplate(e); _surface = e.NameScope.Find<DrawingColorSpectrumPresenter>("PART_Spectrum"); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { _pointer = null; _surface = null; base.OnTemplateRemoving(e); }
    protected override void OnEffectiveInputStateChanged()
    { if (!IsInputEnabled) _pointer = null; base.OnEffectiveInputStateChanged(); }
}
