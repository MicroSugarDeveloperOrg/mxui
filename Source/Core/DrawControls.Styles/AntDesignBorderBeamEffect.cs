using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Template-owned gradient square moving around a rounded border mask. No raster intermediates.</summary>
public sealed class AntDesignBorderBeamEffect : DrawingElement, ICompositionContentRequirementsProvider
{
    public static readonly BindableProperty<AntDesignBorderBeamEffect, Brush?> PrimaryBrushProperty =
        BindableProperty<AntDesignBorderBeamEffect, Brush?>.Create(nameof(PrimaryBrush), null,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignBorderBeamEffect, Brush?> HoverBrushProperty =
        BindableProperty<AntDesignBorderBeamEffect, Brush?>.Create(nameof(HoverBrush), null,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignBorderBeamEffect, double> GlowRadiusProperty =
        BindableProperty<AntDesignBorderBeamEffect, double>.Create(nameof(GlowRadius), 0d,
            validateValue: static (_, value) => value >= 0 && value <= 32, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignBorderBeamEffect, bool> IsReversedProperty =
        BindableProperty<AntDesignBorderBeamEffect, bool>.Create(nameof(IsReversed), false, options: BindablePropertyOptions.AffectsRender);
    public Brush? PrimaryBrush { get => GetValue(PrimaryBrushProperty); set => SetValue(PrimaryBrushProperty, value); }
    public Brush? HoverBrush { get => GetValue(HoverBrushProperty); set => SetValue(HoverBrushProperty, value); }
    public double GlowRadius { get => GetValue(GlowRadiusProperty); set => SetValue(GlowRadiusProperty, value); }
    public bool IsReversed { get => GetValue(IsReversedProperty); set => SetValue(IsReversedProperty, value); }
    public bool IsAnimating => _frames is not null;
    public double Progress => _progress;
    public CompositionContentRequirements CompositionRequirements => IsAnimating
        ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;

    private IDrawingBorderBeam? _owner;
    private INotifyPropertyChanged? _ownerChanges;
    private DrawingContentPresenter? _presenter;
    private DrawingElement? _host;
    private IDisposable? _frames;
    private IDrawingFrameClock? _clock;
    private bool _unloaded, _canPaint = true;
    private double _progress;
    private DrawingPath? _mask;
    private DrawingPath? _innerGlowMask, _outerGlowMask;
    private DrawingPathGeometrySnapshot? _track;
    private (Rect Bounds, CornerRadius Corners, double Width, double Size, double Glow)? _geometryKey;
    private Brush? _palette, _primary, _hover;
    private LinearGradientBrush? _gradient;
    private LinearGradientBrush? _innerGlow, _outerGlow;
    private bool _hasColor;

    public AntDesignBorderBeamEffect()
    {
        Loaded += (_, _) => { _unloaded = false; Connect(); Synchronize(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { base.OnVisualRootChanged(e); _canPaint = true; Connect(); }

    private void Connect()
    {
        var owner = VisualRoot is not null ? DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as IDrawingBorderBeam : null;
        if (!ReferenceEquals(owner, _owner))
        {
            Disconnect(); _owner = owner; _ownerChanges = owner as INotifyPropertyChanged;
            if (_ownerChanges is not null) _ownerChanges.PropertyChanged += OwnerChanged;
        }
        _presenter = owner is null ? null : (VisualParent as IDrawingContainer)?.Children.OfType<DrawingContentPresenter>().FirstOrDefault();
        Synchronize();
    }
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(IDrawingContentControl.Content)) SetHost(null); Synchronize(); InvalidateVisual(); }
    private void HostChanged(object? sender, PropertyChangedEventArgs e) { Synchronize(); InvalidateVisual(); }
    private void HostSizeChanged(object? sender, EventArgs e) { Synchronize(); InvalidateVisual(); }
    private void SetHost(DrawingElement? host)
    {
        if (ReferenceEquals(host, _host)) return;
        if (_host is not null) { _host.PropertyChanged -= HostChanged; _host.SizeChanged -= HostSizeChanged; }
        _host = host; _geometryKey = null;
        if (host is not null) { host.PropertyChanged += HostChanged; host.SizeChanged += HostSizeChanged; }
    }
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); Synchronize(); }

    private void Synchronize()
    {
        SetHost(_presenter?.PresentedContent as DrawingElement ?? _presenter);
        var owner = _owner;
        var clock = !IsDisposed && !_unloaded && _canPaint && IsVisible && IsMotionEnabled && AreEffectsEnabled &&
            owner is { IsBeamVisible: true, LineWidth: > 0, BeamSize: > 0, Count: > 0 } &&
            owner.Duration > TimeSpan.Zero && _host is { IsVisible: true, IsDisposed: false } &&
            _presenter?.PresentedContent is not null && HasVisibleAncestry() && UpdateGeometry() && UpdateGradient()
                ? VisualRoot as IDrawingFrameClock : null;
        if (ReferenceEquals(clock, _clock) && (clock is null || _frames is not null)) return;
        Stop(); _clock = clock;
        if (clock is not null) _frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden);
        if (_frames is null) _clock = null;
    }
    private bool HasVisibleAncestry()
    {
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (!node.IsVisible || node.IsDisposed) return false;
        return true;
    }
    private bool Advance(TimeSpan delta)
    {
        Synchronize();
        if (_frames is null || _owner is null) return false;
        var seconds = _owner.Duration.TotalSeconds;
        var step = Math.Max(0, delta.TotalSeconds) % seconds / seconds;
        _progress = (_progress + (IsReversed ? -step : step) + 1) % 1;
        InvalidateAppearanceVisual(boundsInvariant: true);
        return true;
    }
    private void Stop()
    { var frames = _frames; _frames = null; _clock = null; frames?.Dispose(); if (!IsDisposed) InvalidateVisual(); }

    private bool UpdateGeometry()
    {
        if (_owner is not { } owner || _host is not { } host || VisualParent is null) return false;
        var x = -LayoutRect.X; var y = -LayoutRect.Y;
        IDrawingElement? node = host;
        for (; node is not null && !ReferenceEquals(node, VisualParent); node = node.VisualParent)
        { if (node is not DrawingElement element) return false; x += element.LayoutRect.X; y += element.LayoutRect.Y; }
        if (node is null || host.LayoutRect.Width <= 0 || host.LayoutRect.Height <= 0) return false;
        var ownerElement = owner as DrawingElement;
        var corners = ownerElement is not null && ownerElement.GetValueSource(CornerRadiusProperty) != ValueSource.Default
            ? ownerElement.CornerRadius : host.CornerRadius;
        var outset = owner.Outset ?? host.BorderThickness.Max;
        var bounds = new Rect(x - outset, y - outset, host.LayoutRect.Width + 2 * outset, host.LayoutRect.Height + 2 * outset);
        if (!Finite(bounds.Left) || !Finite(bounds.Top) || !Finite(bounds.Right) || !Finite(bounds.Bottom) ||
            !Finite(bounds.Width) || !Finite(bounds.Height)) return false;
        var key = (bounds, corners, owner.LineWidth, owner.BeamSize, GlowRadius);
        if (_geometryKey == key) return _track?.Length > 0;
        corners = Normalize(corners, bounds.Width, bounds.Height);
        _mask = CreateRing(bounds, corners, owner.LineWidth);
        _innerGlowMask = GlowRadius > 0 ? CreateRing(bounds, corners, owner.LineWidth + GlowRadius * .45) : null;
        _outerGlowMask = GlowRadius > 0 ? CreateRing(bounds, corners, owner.LineWidth + GlowRadius) : null;
        // Match Ant Design's offset-path rect(... round size), including its square-size behavior near corners.
        _track = new DrawingPathBuilder().AddRoundedRectangle(bounds, Math.Min(owner.BeamSize, Math.Min(bounds.Width, bounds.Height) / 2))
            .Build().CreateGeometrySnapshot();
        _geometryKey = key;
        LocalInkBounds = bounds;
        return _track.Length > 0;
    }
    private static DrawingPath CreateRing(Rect bounds, CornerRadius corners, double width)
    {
        var builder = new DrawingPathBuilder().AddRoundedRectangle(bounds, corners);
        if (bounds.Width > 2 * width && bounds.Height > 2 * width)
            builder.AddRoundedRectangle(new Rect(bounds.X + width, bounds.Y + width,
                bounds.Width - 2 * width, bounds.Height - 2 * width), corners.Deflate(width));
        return builder.Build();
    }
    private static CornerRadius Normalize(CornerRadius c, double width, double height)
    {
        var tl = Math.Max(0, c.TopLeft); var tr = Math.Max(0, c.TopRight);
        var br = Math.Max(0, c.BottomRight); var bl = Math.Max(0, c.BottomLeft);
        static double Scale(double length, double sum) => sum > length ? length / sum : 1;
        var scale = Math.Min(Math.Min(Scale(width, tl + tr), Scale(width, bl + br)),
            Math.Min(Scale(height, Math.Max(0, c.TopLeftY) + Math.Max(0, c.BottomLeftY)), Scale(height, Math.Max(0, c.TopRightY) + Math.Max(0, c.BottomRightY))));
        return c.Deflate(0).Scale(scale);
    }
    private bool UpdateGradient()
    {
        var palette = _owner?.BeamBrush;
        if (_gradient is not null && ReferenceEquals(palette, _palette) && ReferenceEquals(PrimaryBrush, _primary) && ReferenceEquals(HoverBrush, _hover)) return _hasColor;
        _palette = palette; _primary = PrimaryBrush; _hover = HoverBrush; ClearGradients(); _hasColor = false;
        var stops = new List<GradientStop>();
        if (palette is LinearGradientBrush linear)
            foreach (var stop in linear.GradientStops) stops.Add(new GradientStop(stop.Offset * .7, BeamColor(stop.Color)));
        else if (palette is SolidColorBrush solid) stops.Add(new GradientStop(0, BeamColor(solid.Color)));
        else
        {
            if (PrimaryBrush is not SolidColorBrush primary || HoverBrush is not SolidColorBrush hover) return false;
            stops.Add(new GradientStop(0, BeamColor(primary.Color))); stops.Add(new GradientStop(.7, BeamColor(hover.Color)));
        }
        _hasColor = stops.Any(stop => stop.Color.A > 0);
        var end = stops[stops.Count - 1];
        if (end.Offset < .7) stops.Add(new GradientStop(.7, end.Color));
        stops.Add(new GradientStop(1, Color.FromArgb(0, end.Color.R, end.Color.G, end.Color.B)));
        // The gradient head is at the right of the square; the final 30% is always a transparent tail.
        _gradient = new LinearGradientBrush(new Point(1, .5), new Point(0, .5), stops.ToArray());
        return _hasColor;
    }
    private static LinearGradientBrush WithOpacity(LinearGradientBrush source, double opacity) =>
        new(source.StartPoint, source.EndPoint, source.GradientStops.Select(stop => new GradientStop(stop.Offset,
            Color.FromArgb((byte)Math.Round(stop.Color.A * opacity), stop.Color.R, stop.Color.G, stop.Color.B))).ToArray());

    private void ClearGradients() => _gradient = _innerGlow = _outerGlow = null;
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (context is not IPathClipDrawingContext clip || context is not IBrushDrawingContext brushes)
        { if (_canPaint) { _canPaint = false; Stop(); } return; }
        Synchronize();
        if (!IsAnimating || _owner is not { } owner || _mask is null || _track is null || _gradient is null) return;
        using var timing = RenderPerformanceDiagnostics.Begin("Scene.BorderBeam.Paint", nameof(DrawingBorderBeam));
        if (_outerGlowMask is not null && _innerGlowMask is not null)
        {
            PaintBeam(context, clip, brushes, owner, _outerGlowMask, _outerGlow ??= WithOpacity(_gradient, .10));
            PaintBeam(context, clip, brushes, owner, _innerGlowMask, _innerGlow ??= WithOpacity(_gradient, .24));
        }
        PaintBeam(context, clip, brushes, owner, _mask, _gradient);
    }
    private void PaintBeam(IDrawingContext context, IPathClipDrawingContext clip, IBrushDrawingContext brushes,
        IDrawingBorderBeam owner, DrawingPath path, LinearGradientBrush gradient)
    {
        using var mask = context.Save();
        clip.ClipPath(path, DrawingFillRule.EvenOdd);
        var size = owner.BeamSize;
        for (var i = 0; i < owner.Count; i++)
        {
            var track = _track!;
            var sample = track.GetPointAtDistance(((_progress + (double)i / owner.Count) % 1) * track.Length);
            var tangent = IsReversed ? new Point(-sample.Tangent.X, -sample.Tangent.Y) : sample.Tangent;
            using var beam = context.Save();
            context.ConcatTransform(new DrawingTransform(tangent.X, tangent.Y, -tangent.Y, tangent.X,
                sample.Position.X, sample.Position.Y));
            brushes.FillRectangle(new Rect(-.9 * size, -.5 * size, size, size), gradient);
        }
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty || property == IsVisibleProperty ||
            property == AreEffectsEnabledProperty || property == PrimaryBrushProperty || property == HoverBrushProperty ||
            property == GlowRadiusProperty) Synchronize();
    }
    private void Disconnect()
    {
        Stop(); SetHost(null);
        if (_ownerChanges is not null) _ownerChanges.PropertyChanged -= OwnerChanged;
        _ownerChanges = null; _owner = null; _presenter = null;
        ClearGeometry(); ClearGradients();
    }
    private void ClearGeometry()
    { _mask = _innerGlowMask = _outerGlowMask = null; _track = null; _geometryKey = null; }
    protected override void OnReleaseDrawingResources()
    { Stop(); ClearGeometry(); ClearGradients(); _canPaint = true; base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static Color BeamColor(Color color) => Color.FromArgb((byte)Math.Round(color.A * .95), color.R, color.G, color.B);
}
