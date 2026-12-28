using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using System.Windows.Input;
namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless multi-stop input. The immutable gradient is suitable for ordinary two-way bindings.</summary>
public class DrawingColorGradientBar : DrawingTemplatedControl, IDrawingDragCaptureElement, IDrawingPointerInputOwner, IDrawingSemanticRangeElement
{
    public static readonly BindableProperty<DrawingColorGradientBar, string?> AutomationNameProperty = BindableProperty<DrawingColorGradientBar, string?>.Create(nameof(AutomationName), null);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Slider;
    public string? SemanticName => AutomationName;
    public bool IsSemanticEnabled => IsInputEnabled;
    public DrawingSemanticRangeState SemanticRangeState => new(0, 100, Gradient.GradientStops[Math.Min(SelectedIndex, Gradient.GradientStops.Count - 1)].Offset * 100, 1, 10, IsReadOnly);
    public bool SetSemanticRangeValue(double value) => DrawingRangeBase.Finite(value) && MoveSelectedStop(Math.Max(0, Math.Min(1, value / 100)));
    public bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled && Focus();
    public static readonly BindableProperty<DrawingColorGradientBar, LinearGradientBrush> GradientProperty = BindableProperty<DrawingColorGradientBar, LinearGradientBrush>.Create(nameof(Gradient), new LinearGradientBrush(Colors.Black, Colors.White),
        validateValue: static (_, v) => v is not null, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.Changed(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorGradientBar, int> SelectedIndexProperty = BindableProperty<DrawingColorGradientBar, int>.Create(nameof(SelectedIndex), 0,
        validateValue: static (_, v) => v >= 0, coerceValue: static (p, v) => Math.Min(v, p.Gradient.GradientStops.Count - 1), defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.Changed(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorGradientBar, bool> IsReadOnlyProperty = BindableProperty<DrawingColorGradientBar, bool>.Create(nameof(IsReadOnly), false, propertyChanged: static (p, _, value) => { if (value) p._pointer = null; p.RefreshCommands(); });
    public static readonly BindableProperty<DrawingColorGradientBar, double> TrackInsetProperty = BindableProperty<DrawingColorGradientBar, double>.Create(nameof(TrackInset), 8d,
        validateValue: static (_, v) => DrawingRangeBase.Finite(v) && v >= 0, options: BindablePropertyOptions.AffectsRender);
    public LinearGradientBrush Gradient { get => GetValue(GradientProperty); set => SetValue(GradientProperty, value); }
    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public double TrackInset { get => GetValue(TrackInsetProperty); set => SetValue(TrackInsetProperty, value); }
    public bool OwnsPointerInput => true;
    public bool IsPointerDragging => _pointer is not null;
    public event EventHandler? ValueChanged;
    private int? _pointer;
    private bool _changing;
    private Command<double>? _addStop;
    private Command? _removeStop;
    public ICommand AddStopCommand => _addStop ??= new Command<double>(offset => AddStop(offset), offset => CanEdit && DrawingRangeBase.Finite(offset) && offset >= 0 && offset <= 1);
    public ICommand RemoveStopCommand => _removeStop ??= new Command(() => RemoveSelectedStop(), () => CanEdit && Gradient.GradientStops.Count > 2);
    private void RefreshCommands() { _addStop?.RaiseCanExecuteChanged(); _removeStop?.RaiseCanExecuteChanged(); }
    private DrawingControlDrag? _dragGesture;
    public DrawingColorGradientBar()
    {
        Focusable = true;
        PointerPressed += (_, e) =>
        {
            if (!CanEdit || _pointer is not null || e.X is not double x || (_dragGesture = DrawingControlDrag.Begin(this, e)) is null) return;
            Focus(); var offset = OffsetAt(x);
            var index = 0; var distance = double.MaxValue;
            for (var i = 0; i < Gradient.GradientStops.Count; i++)
            { var d = Math.Abs(PositionOf(Gradient.GradientStops[i].Offset) - x); if (d < distance) { distance = d; index = i; } }
            if (distance <= 9) SelectedIndex = index; else AddStop(offset);
            _pointer = e.PointerId ?? 0;
        };
        PointerMoved += (_, e) => { if (_pointer == (e.PointerId ?? 0) && e.X is double x) MoveSelectedStop(OffsetAt(x)); };
        PointerReleased += (_, e) => { if (_pointer == (e.PointerId ?? 0) && _dragGesture?.End(e) == true) _pointer = null; };
        PointerCancelled += (_, e) => { if (e.PointerId is null || _pointer == e.PointerId) _pointer = null; };
        LostFocus += (_, _) => _pointer = null;
        Interactions.Changed += (_, _) => _pointer = null;
    }
    private bool CanEdit => !IsDisposed && IsInputEnabled && !IsReadOnly;
    public double PositionOf(double offset) => Math.Min(TrackInset, LayoutRect.Width / 2) + Math.Max(0, LayoutRect.Width - TrackInset * 2) * offset;
    private double OffsetAt(double x) => Math.Max(0, Math.Min(1, (x - TrackInset) / Math.Max(1, LayoutRect.Width - TrackInset * 2)));
    private void Changed()
    {
        if (_changing) return;
        _changing = true;
        try { if (SelectedIndex >= Gradient.GradientStops.Count) SelectedIndex = Gradient.GradientStops.Count - 1; }
        finally { _changing = false; }
        RefreshCommands(); ValueChanged?.Invoke(this, EventArgs.Empty);
    }
    private void Publish(IEnumerable<(GradientStop Stop, bool Selected)> entries)
    {
        var sorted = entries.OrderBy(e => e.Stop.Offset).ToArray();
        _changing = true;
        try { Gradient = new LinearGradientBrush(Gradient.StartPoint, Gradient.EndPoint, sorted.Select(e => e.Stop).ToArray()); SelectedIndex = Array.FindIndex(sorted, e => e.Selected); }
        finally { _changing = false; }
        RefreshCommands(); ValueChanged?.Invoke(this, EventArgs.Empty);
    }
    public bool AddStop(double offset)
    {
        if (!CanEdit) return false;
        if (!DrawingRangeBase.Finite(offset) || offset < 0 || offset > 1) throw new ArgumentOutOfRangeException(nameof(offset));
        var stops = Gradient.GradientStops; var left = stops[0]; var right = stops[stops.Count - 1];
        for (var i = 0; i < stops.Count; i++) { if (stops[i].Offset <= offset) left = stops[i]; if (stops[i].Offset >= offset) { right = stops[i]; break; } }
        var fraction = right.Offset > left.Offset ? (offset - left.Offset) / (right.Offset - left.Offset) : 0;
        byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * fraction);
        var color = Color.FromArgb(Mix(left.Color.A, right.Color.A), Mix(left.Color.R, right.Color.R), Mix(left.Color.G, right.Color.G), Mix(left.Color.B, right.Color.B));
        Publish(stops.Select(s => (s, false)).Concat(new[] { (new GradientStop(offset, color), true) })); return true;
    }
    public bool MoveSelectedStop(double offset)
    {
        if (!CanEdit) return false;
        if (!DrawingRangeBase.Finite(offset) || offset < 0 || offset > 1) throw new ArgumentOutOfRangeException(nameof(offset));
        var index = Math.Min(SelectedIndex, Gradient.GradientStops.Count - 1);
        if (Gradient.GradientStops[index].Offset == offset) return true;
        Publish(Gradient.GradientStops.Select((s, i) => (i == index ? new GradientStop(offset, s.Color) : s, i == index))); return true;
    }
    public bool RemoveSelectedStop()
    {
        if (!CanEdit || Gradient.GradientStops.Count <= 2) return false;
        var index = Math.Min(SelectedIndex, Gradient.GradientStops.Count - 1); var next = index == 0 ? 1 : index - 1;
        Publish(Gradient.GradientStops.Select((s, i) => (Stop: s, Selected: i == next, Index: i)).Where(e => e.Index != index).Select(e => (e.Stop, e.Selected))); return true;
    }
    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingColorGradientBar));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingColorGradientBar));
    public static readonly RoutedCommand ToMinimumCommand = new("ToMinimum", typeof(DrawingColorGradientBar));
    public static readonly RoutedCommand ToMaximumCommand = new("ToMaximum", typeof(DrawingColorGradientBar));
    public static readonly RoutedCommand DeleteSelectedStopCommand = new("DeleteSelectedStop", typeof(DrawingColorGradientBar));
    static DrawingColorGradientBar()
    {
        DrawingControlDrag.Register<DrawingColorGradientBar>();
        ControlKeyMap.Register<DrawingColorGradientBar>(
            static (owner, key, source, action) => { owner.HandleKey(key, action); },
            GestureModifiers.None,
            (Key.Left, MoveLeftCommand),
            (Key.Right, MoveRightCommand),
            (Key.Home, ToMinimumCommand),
            (Key.End, ToMaximumCommand),
            (Key.Delete, DeleteSelectedStopCommand));
    }

    private void HandleKey(KeyEventArgs e, Key action)
    {
        if (e.Handled || e.IsComposing || !IsFocused || !CanEdit) return;
        var offset = Gradient.GradientStops[Math.Min(SelectedIndex, Gradient.GradientStops.Count - 1)].Offset;
        switch (action)
        {
            case Key.Left: MoveSelectedStop(Math.Max(0, offset - .01)); break;
            case Key.Right: MoveSelectedStop(Math.Min(1, offset + .01)); break;
            case Key.Home: MoveSelectedStop(0); break;
            case Key.End: MoveSelectedStop(1); break;
            case Key.Delete: RemoveSelectedStop(); break;
            default: return;
        }
        e.Handled = true;
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { if (e.NewRoot is null) _pointer = null; base.OnVisualRootChanged(e); }
    protected override void OnEffectiveInputStateChanged() { if (!IsInputEnabled) _pointer = null; RefreshCommands(); base.OnEffectiveInputStateChanged(); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e) { _pointer = null; base.OnTemplateRemoving(e); }
}
