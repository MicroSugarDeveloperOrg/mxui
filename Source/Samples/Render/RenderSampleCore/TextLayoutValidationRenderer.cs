using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.RenderSample;

internal sealed class TextLayoutValidationRenderer : IRenderSurfaceRenderer
{
    private readonly DrawingPath _motionPath;
    private readonly DrawingPath _motionStrokeOutline;
    private readonly DrawingPathGeometrySnapshot _motionGeometry;
    private IDrawingSurfaceFeature? _feature;
    private RenderSurfaceInfo? _info;
    private TextLayout? _wrapped;
    private TextLayout? _ellipsis;
    private TextLayout? _rtl;
    private long _layoutGeneration = -1;
    private int _activeLayouts;
    private int _totalLayouts;
    private int _attachCount;
    private int _detachCount;
    private int _renderCount;

    internal TextLayoutValidationRenderer()
    {
        _motionPath = new DrawingPathBuilder()
            .MoveTo(350, 256)
            .CubicTo(390, 216, 530, 216, 570, 256)
            .CubicTo(530, 296, 390, 296, 350, 256)
            .Close()
            .Build();
        _motionGeometry = _motionPath.CreateGeometrySnapshot(0.1);
        _motionStrokeOutline = _motionPath.StrokeToPath(new DrawingStrokeStyle(5,
            join: DrawingLineJoin.Round, dashPattern: new[] { 14d, 8d }, dashOffset: 3),
            flatteningTolerance: 0.1);
    }

    public string Diagnostics =>
        $"generation {_info?.Generation.ToString() ?? "none"} · active {_activeLayouts} / total {_totalLayouts} · " +
        $"attach {_attachCount} / detach {_detachCount} · renders {_renderCount} · " +
        $"geometry {_motionGeometry.SegmentCount} segments / {_motionGeometry.Length:0.0}px · " +
        $"stroke outline {_motionStrokeOutline.Commands.Count} commands";

    public void Attach(IRenderSurface surface)
    {
        if (_feature is not null) throw new InvalidOperationException("Renderer is already attached.");
        _feature = surface?.GetFeature<IDrawingSurfaceFeature>()
            ?? throw new NotSupportedException("Surface does not provide a 2D drawing backend.");
        _attachCount++;
    }

    public void Resize(RenderSurfaceInfo info)
    {
        if (_feature is null) throw new InvalidOperationException("Attach must precede Resize.");
        if (_layoutGeneration >= 0 && _layoutGeneration != info.Generation) DisposeLayouts();
        _info = info ?? throw new ArgumentNullException(nameof(info));
    }

    public void Render(RenderFrame frame)
    {
        if (_feature is null || _info is null) throw new InvalidOperationException("Attach and Resize must precede Render.");
        if (frame is null) throw new ArgumentNullException(nameof(frame));
        using var session = _feature.BeginDraw();
        if (session.Context is not ITextLayoutContext layouts)
            throw new NotSupportedException("This sample requires ITextLayoutContext.");
        EnsureLayouts(layouts, _info.Generation);
        DrawScene(session.Context, layouts, _info, frame);
        _renderCount++;
    }

    public void Detach()
    {
        DisposeLayouts();
        _feature = null;
        _info = null;
        _detachCount++;
    }

    private void EnsureLayouts(ITextLayoutContext context, long generation)
    {
        if (_layoutGeneration == generation && _wrapped is not null && _ellipsis is not null && _rtl is not null)
            return;
        DisposeLayouts();
        try
        {
            _wrapped = Create(context, new TextLayoutRequest(
                "The drawing backend measures Unicode 字形 across wrapped lines, then clips the remaining text with a character ellipsis. Extra words remain hidden to prove trimming.",
                new FontDescriptor(fontSize: 14), new Size(280, 80), TextLayoutWrapping.Wrap,
                trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 3, lineHeight: 20,
                language: "en"));
            _ellipsis = Create(context, new TextLayoutRequest(
                "Centered layout keeps complete words before adding an ellipsis marker.",
                new FontDescriptor(fontSize: 14, weight: FontWeight.Bold), new Size(280, 26),
                alignment: TextLayoutAlignment.Center, trimming: TextLayoutTrimming.WordEllipsis,
                maxLines: 1, lineHeight: 22, language: "en"));
            _rtl = Create(context, new TextLayoutRequest(
                "مرحبا بإطار Mxui\nمحاذاة البداية من اليمين",
                new FontDescriptor(fontSize: 16), new Size(280, 60),
                alignment: TextLayoutAlignment.Start, direction: TextLayoutDirection.RightToLeft,
                lineHeight: 22, language: "ar"));
            _layoutGeneration = generation;
        }
        catch
        {
            DisposeLayouts();
            throw;
        }
    }

    private TextLayout Create(ITextLayoutContext context, TextLayoutRequest request)
    {
        var layout = context.CreateTextLayout(request);
        _activeLayouts++;
        _totalLayouts++;
        return layout;
    }

    private void DisposeLayouts()
    {
        Dispose(ref _wrapped);
        Dispose(ref _ellipsis);
        Dispose(ref _rtl);
        _layoutGeneration = -1;
    }

    private void Dispose(ref TextLayout? layout)
    {
        if (layout is null) return;
        layout.Dispose();
        layout = null;
        _activeLayouts--;
    }

    private void DrawScene(IDrawingContext context, ITextLayoutContext layouts,
        RenderSurfaceInfo info, RenderFrame frame)
    {
        context.FillRectangle(new Rect(info.LogicalSize), DrawingColor.FromRgb(24, 32, 48));
        if (context is ITextDrawingContext labels)
        {
            labels.DrawText( $"Mxui TextLayout · frame {frame.Number} · generation {info.Generation} · " +
                $"scale {info.ScaleX:0.##} × {info.ScaleY:0.##}", new Point(20, 12), Colors.White,
                new FontDescriptor(fontSize: 16, weight: FontWeight.Bold));
            labels.DrawText("Wrap + max lines + character ellipsis", new Point(20, 40),
                DrawingColor.FromRgb(148, 210, 255), new FontDescriptor(fontSize: 12));
            labels.DrawText("Centered word ellipsis", new Point(330, 40),
                DrawingColor.FromRgb(148, 210, 255), new FontDescriptor(fontSize: 12));
            labels.DrawText("RTL Start + explicit paragraph", new Point(330, 130),
                DrawingColor.FromRgb(148, 210, 255), new FontDescriptor(fontSize: 12));
            labels.DrawText("Same layout resource drawn again", new Point(20, 188),
                DrawingColor.FromRgb(148, 210, 255), new FontDescriptor(fontSize: 12));
            labels.DrawText("Reusable geometry snapshot · path sampling + hit test", new Point(330, 218),
                DrawingColor.FromRgb(148, 210, 255), new FontDescriptor(fontSize: 12));
        }

        DrawPanel(context, layouts, _wrapped!, new Point(20, 60), new Size(280, 80));
        DrawPanel(context, layouts, _ellipsis!, new Point(330, 60), new Size(280, 48));
        DrawPanel(context, layouts, _rtl!, new Point(330, 150), new Size(280, 60));
        DrawPanel(context, layouts, _wrapped!, new Point(20, 208), new Size(280, 80));
        DrawGeometrySnapshotScene(context, frame);
        if (context is ITextDrawingContext summary)
            summary.DrawText($"{Diagnostics} · wrap {_wrapped!.Metrics.LineCount} lines · overflow {_wrapped.Metrics.HasOverflow}",
                new Point(20, 302), Colors.White, new FontDescriptor(fontSize: 13));
        context.FillRectangle(new Rect(20, 332, 590, 5), Colors.White);
    }

    private void DrawGeometrySnapshotScene(IDrawingContext context, RenderFrame frame)
    {
        var probe = new Point(460, 256);
        var probeInside = _motionGeometry.FillContains(probe);
        var elapsed = Math.Max(0, frame.Timestamp.TotalSeconds);
        var distance = elapsed * 80 % _motionGeometry.Length;
        var sample = _motionGeometry.GetPointAtDistance(distance);

        context.FillPath(_motionStrokeOutline, DrawingColor.FromRgb(250, 204, 21),
            DrawingFillRule.EvenOdd);
        context.FillPath(_motionPath, DrawingColor.FromArgb(72, 34, 211, 238));
        context.StrokePath(_motionPath, Colors.White, 2);
        context.FillEllipse(new Rect(probe.X - 3, probe.Y - 3, 6, 6),
            probeInside ? DrawingColor.FromRgb(34, 197, 94) : Colors.Red);
        context.FillEllipse(new Rect(sample.Position.X - 6, sample.Position.Y - 6, 12, 12),
            DrawingColor.FromRgb(250, 204, 21));
    }

    private static void DrawPanel(IDrawingContext context, ITextLayoutContext layouts,
        TextLayout layout, Point origin, Size panelSize)
    {
        context.FillRectangle(new Rect(origin.X, origin.Y, panelSize.Width, panelSize.Height),
            DrawingColor.FromArgb(90, 53, 86, 115));
        foreach (var line in layout.Metrics.Lines)
            context.DrawLine(new Point(origin.X + line.Left, origin.Y + line.Baseline),
                new Point(origin.X + line.Left + line.Width, origin.Y + line.Baseline),
                DrawingColor.FromArgb(100, 250, 204, 21));
        layouts.DrawTextLayout(layout, origin, Colors.White);
    }
}
