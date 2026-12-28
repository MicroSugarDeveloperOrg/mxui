using System.ComponentModel;
using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Trigger metrics and optional description belong to the skin, never to the selected color model.</summary>
public sealed class AntDesignColorPickerLayout : DrawingPanel
{
    private DrawingColorPicker? _owner;
    private readonly object _appearance = new();
    private readonly List<(DrawingElement Target, BindableProperty Property)> _values = new();
    private bool _updating, _unloaded;
    public AntDesignColorPickerLayout()
    {
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingColorPicker;
        if (!ReferenceEquals(owner, _owner)) { Disconnect(); _owner = owner; if (owner is not null) owner.PropertyChanged += Changed; }
        Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (_updating || _owner is null) return;
        var name = e.PropertyName;
        if (!string.IsNullOrEmpty(name) && name is not ("PickerSize" or "ColorPickerShowText" or "ColorPickerText") &&
            !(ColorPickerAssist.GetShowText(_owner) && name is nameof(DrawingPickerBase.Text) or nameof(DrawingColorPicker.IsCleared))) return;
        Update(); InvalidateMeasure();
    }
    private void Set(DrawingElement target, BindableProperty property, object? value, bool part = false)
    {
        if (!_values.Any(v => ReferenceEquals(v.Target, target) && ReferenceEquals(v.Property, property))) _values.Add((target, property));
        target.SetValueFromProvider(property, value, part ? BindableValuePriority.StyleTrigger : BindableValuePriority.ThemeTrigger, _appearance);
    }
    private void Update()
    {
        if (_updating || _owner is not { IsDisposed: false } owner || owner.TemplateNameScope is not { } names) return;
        _updating = true;
        try
        {
            var size = PickerAssist.GetSize(owner); var side = size == InputSize.Small ? 24d : size == InputSize.Large ? 40d : 32d;
            Set(owner, HeightProperty, side); Set(owner, MinWidthProperty, side); Set(owner, FontSizeProperty, size == InputSize.Large ? 16d : 14d);
            Set(owner, CornerRadiusProperty, new CornerRadius(size == InputSize.Small ? 4 : size == InputSize.Large ? 8 : 6));
            if (names.Find<DrawingControl>("PART_ColorSwatch") is { } swatch) { Set(swatch, WidthProperty, side - 10, true); Set(swatch, HeightProperty, side - 10, true); }
            if (names.Find<DrawingContentPresenter>("PART_Description") is { } description)
            {
                var show = ColorPickerAssist.GetShowText(owner); Set(description, IsVisibleProperty, show, true);
                Set(description, DrawingContentPresenter.ContentProperty, ColorPickerAssist.GetText(owner) ?? (owner.IsCleared ? "—" : owner.Text), true);
            }
        }
        finally { _updating = false; }
    }
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); var desired = Size.Zero;
        foreach (var child in Children) { child.Measure(constraint.Width, constraint.Height); desired = new Size(Math.Max(desired.Width, child.DesiredSize.Width), Math.Max(desired.Height, child.DesiredSize.Height)); }
        return desired;
    }
    protected override void ArrangeOverride(Size size) { foreach (var child in Children) child.Arrange(new Rect(0, 0, size.Width, size.Height)); }
    private void Disconnect()
    {
        if (_owner is not null) _owner.PropertyChanged -= Changed;
        foreach (var (target, property) in _values) if (!target.IsDisposed) target.ClearValueFromProvider(property, _appearance);
        _values.Clear(); _owner = null;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}

/// <summary>Format, value and optional alpha use one compact row, including RTL and alpha-free layouts.</summary>
public sealed class AntDesignColorFormatLayout : DrawingPanel
{
    protected override Size MeasureOverride(Size constraint)
    {
        if (Children.Count != 3) return Size.Zero;
        var width = double.IsInfinity(constraint.Width) ? 256 : constraint.Width;
        var alpha = Children[2].IsVisible ? 72d : 0;
        Children[0].Measure(Math.Min(64, width), constraint.Height);
        Children[1].Measure(Math.Max(0, width - 68 - (alpha > 0 ? alpha + 4 : 0)), constraint.Height);
        Children[2].Measure(alpha, constraint.Height);
        return new Size(width, Children.Max(child => child.DesiredSize.Height));
    }
    protected override void ArrangeOverride(Size size)
    {
        if (Children.Count != 3) return;
        var first = Math.Min(64, size.Width); var alpha = Children[2].IsVisible ? Math.Min(72, Math.Max(0, size.Width - first - 8)) : 0;
        var middle = Math.Max(0, size.Width - first - 4 - (alpha > 0 ? alpha + 4 : 0));
        void Place(int index, double x, double width) => Children[index].Arrange(new Rect(x, 0, width, size.Height));
        Place(0, 0, first); Place(1, first + 4, middle); Place(2, size.Width - alpha, alpha);
    }
}

/// <summary>A finite grid viewport avoids the list's zero-height initial realization in an auto-sized popup.</summary>
public sealed class AntDesignColorPaletteList : DrawingListBox
{
    public override Type StyleKey => typeof(DrawingListBox);
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == ItemsSourceProperty)
        {
            var count = (ItemsSource as MicroSugar.Mxui.Media.ColorPalette)?.Count ?? 0;
            SetValueFromProvider(HeightProperty, Math.Ceiling(count / 10d) * 24, BindableValuePriority.ThemeTrigger, this);
        }
    }
}
