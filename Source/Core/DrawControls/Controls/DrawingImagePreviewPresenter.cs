using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Generic aspect-fit image viewport and captured pan/zoom input. Third-party themes can replace it through the interface.</summary>
public class DrawingImagePreviewPresenter : DrawingPanel, IDrawingImagePreviewPresenter, IDrawingPointerInputOwner, IDrawingDragCaptureElement
{
    private IDrawingImagePreviewContext? _context;
    private readonly DrawingPanel _transform = new();
    private readonly object _transformProvider = new();
    protected DrawingPanel TransformHost => _transform;
    protected virtual void OnPanStateChanged() { }
    public DrawingImageView Image { get; } = new() { IsFaultTolerant = true, IsPreviewEnabled = false, Stretch = ImageStretch.Uniform, IsDecorative = true };
    private int? _pointer;
    private Point _start, _offset;
    private int? _press;
    private bool _moved, _backdropPress;
    private Rect _imageBounds;
    public bool OwnsPointerInput => true;
    public bool IsPointerDragging => _pointer is not null;
    private void EndPan()
    {
        _press = null; _pointer = null; OnPanStateChanged();
    }

    /// <summary>Zoom the preview by one wheel step in the direction of the wheel delta.</summary>
    public static readonly RoutedCommand ZoomWheelCommand = new("ZoomWheel", typeof(DrawingImagePreviewPresenter));

    static DrawingImagePreviewPresenter()
    {
        DrawingControlDrag.Register<DrawingImagePreviewPresenter>();
        InputDefaults.Register(typeof(DrawingImagePreviewPresenter), static () => new[] { new PointerBinding
        {
            Gesture = new PointerGesture(PointerGestureAction.Wheel, modifiers: null, devices: PointerGestureDevices.All),
            Command = ZoomWheelCommand
        } });
        CommandManager.RegisterClassCommandBinding(typeof(DrawingImagePreviewPresenter), new CommandBinding(ZoomWheelCommand,
            static (_, e) =>
            {
                e.Handled = false;
                if (((DrawingImagePreviewPresenter)e.Source)._context is not { CanWheelZoom: true } context ||
                    e.Pointer?.DeltaY is not double delta || delta == 0) return;
                context.Zoom(Math.Pow(1.2, delta / 120));
                e.Handled = true;
            }));
    }

    private DrawingControlDrag? _dragGesture;
    public DrawingImagePreviewPresenter()
    {
        ClipToBounds = true; _transform.Children.Add(Image); Children.Add(_transform);
        PointerPressed += (_, e) =>
        {
            if (_press is not null || e.X is not double x || e.Y is not double y || (_dragGesture = DrawingControlDrag.Begin(this, e)) is null) return;
            _press = e.PointerId ?? 0; _start = new Point(x, y); _moved = false; _backdropPress = !_imageBounds.Contains(x, y);
            if (_context?.CanMove != true || _backdropPress || _imageBounds.Width <= LayoutRect.Width && _imageBounds.Height <= LayoutRect.Height) return;
            _pointer = e.PointerId ?? 0; _start = new Point(x, y); _offset = _context.Offset;
            OnPanStateChanged();
        };
        PointerMoved += (_, e) =>
        {
            if (e.X is not double x || e.Y is not double y) return;
            if (_press == (e.PointerId ?? 0) && (Math.Abs(x - _start.X) > 4 || Math.Abs(y - _start.Y) > 4)) _moved = true;
            if (_pointer == (e.PointerId ?? 0)) _context?.PanTo(new Point(_offset.X + x - _start.X, _offset.Y + y - _start.Y));
        };
        PointerReleased += (_, e) =>
        {
            if (_dragGesture?.End(e) != true) return;
            if (_pointer == (e.PointerId ?? 0)) { _pointer = null; OnPanStateChanged(); }
            if (_press == (e.PointerId ?? 0)) { _press = null; if (!_moved && _backdropPress) _context?.DismissBackdrop(); }
        };
        PointerCancelled += (_, _) => EndPan();
        Unloaded += (_, _) => EndPan();
        Interactions.Changed += (_, _) => EndPan();
    }
    public IDisposable Attach(IDrawingImagePreviewContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingImagePreviewPresenter));
        _context = context;
        try { Synchronize(); return new Lease(this, context); } catch { _context = null; Image.Source = null; throw; }
    }
    private sealed class Lease(DrawingImagePreviewPresenter owner, IDrawingImagePreviewContext context) : IDisposable
    { public void Dispose() { if (ReferenceEquals(owner._context, context)) { owner._press = null; owner._pointer = null; owner._context = null; if (!owner.Image.IsDisposed) owner.Image.Source = null; } } }
    public void Synchronize()
    {
        if (IsDisposed || _context?.IsActive != true) return;
        Image.SourceLoader = _context.SourceLoader; Image.Source = _context.Source; Image.FallbackSource = _context.FallbackSource; Image.AlternativeText = _context.AlternativeText;
        InvalidateArrange();
    }
    protected override Size MeasureOverride(Size constraint)
    {
        Image.Measure(double.PositiveInfinity, double.PositiveInfinity);
        return new Size(double.IsInfinity(constraint.Width) ? 480 : constraint.Width, double.IsInfinity(constraint.Height) ? 360 : constraint.Height);
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_context?.IsActive != true) return;
        Image.Measure(double.PositiveInfinity, double.PositiveInfinity); var natural = Image.DesiredSize;
        var angle = (_context.Rotation % 360) * Math.PI / 180;
        var cosine = Math.Cos(angle); var sine = Math.Sin(angle);
        var rotatedWidth = Math.Abs(natural.Width * cosine) + Math.Abs(natural.Height * sine);
        var rotatedHeight = Math.Abs(natural.Width * sine) + Math.Abs(natural.Height * cosine);
        var fit = rotatedWidth > 0 && rotatedHeight > 0 ? Math.Min(1, Math.Min(Math.Max(0, size.Width - 48) / rotatedWidth, Math.Max(0, size.Height - 48) / rotatedHeight)) : 1;
        var width = natural.Width > 0 ? Math.Max(1, natural.Width * fit) : 96; var height = natural.Height > 0 ? Math.Max(1, natural.Height * fit) : 96;
        var scale = _context.Scale; var x = _context.FlipX ? -scale : scale; var y = _context.FlipY ? -scale : scale;
        var offset = _context.Offset;
        var rotatedW = (Math.Abs(width * cosine) + Math.Abs(height * sine)) * scale;
        var rotatedH = (Math.Abs(width * sine) + Math.Abs(height * cosine)) * scale;
        _imageBounds = new Rect((size.Width - rotatedW) / 2 + offset.X, (size.Height - rotatedH) / 2 + offset.Y, rotatedW, rotatedH);
        _transform.RenderTransformOrigin = RelativePoint.Center;
        _transform.SetValueFromProvider(RenderTransformProperty, new DrawingTransform(cosine * x, sine * x, -sine * y, cosine * y, offset.X, offset.Y), BindableValuePriority.Template, _transformProvider);
        _transform.Arrange(new Rect((size.Width - width) / 2, (size.Height - height) / 2, width, height));
        Image.Arrange(new Rect(0, 0, width, height));
    }
    protected override void OnDispose() { _context = null; Image.Dispose(); _transform.Dispose(); base.OnDispose(); }
}
