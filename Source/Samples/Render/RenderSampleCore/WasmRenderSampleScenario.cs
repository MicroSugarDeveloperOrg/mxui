using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public sealed class WasmRenderSampleScenario : IRenderSampleScenario
{
    private readonly IWasmRenderSamplePlatform _platform;
    public WasmRenderSampleScenario(IWasmRenderSamplePlatform platform)
        => _platform = platform ?? throw new ArgumentNullException(nameof(platform));

    private DrawingSurface? _drawing;
    private Viewport3D? _viewport;
    private TextLayout? _wrappedLayout;
    private TextLayout? _ellipsisLayout;
    private TextLayout? _rtlLayout;
    private long _textLayoutGeneration = -1;
    private bool _showTextLayoutScene = true;
    private readonly List<IDisposable> _listeners = new();
    private readonly DrawingPath _dashPath = new DrawingPathBuilder().MoveTo(20, 170).LineTo(600, 170).Build();
    private readonly DrawingStrokeStyle _dashStyle = new(4, dashPattern: new[] { 12d, 8d }, dashOffset: 4);
    private readonly DrawingPath _path = new DrawingPathBuilder()
        .MoveTo(360, 60).CubicTo(360, 10, 480, 10, 480, 60)
        .LineTo(480, 110).LineTo(360, 110).Close()
        .MoveTo(390, 60).LineTo(450, 60).LineTo(450, 90).LineTo(390, 90).Close().Build();
    private readonly DrawingImage _image = CreateValidationImage();
    private readonly DrawingPath _imagePath = new DrawingPathBuilder()
        .MoveTo(350, 210).LineTo(600, 222).LineTo(574, 300).LineTo(330, 286).Close()
        .MoveTo(410, 238).LineTo(520, 244).LineTo(510, 274).LineTo(400, 268).Close()
        .Build();
    private readonly DrawingPath _gradientPath = new DrawingPathBuilder()
        .MoveTo(230, 326).LineTo(358, 334).LineTo(346, 384).LineTo(218, 374).Close()
        .Build();
    private readonly DrawingPath _radialGradientPath = new DrawingPathBuilder()
        .MoveTo(500, 356).LineTo(610, 360).LineTo(598, 385).LineTo(492, 380).Close()
        .Build();
    private readonly LinearGradientBrush _linearGradient = new(
        new Point(0, 0.5), new Point(1, 0.5),
        new GradientStop(0, MicroSugar.Mxui.Media.Color.FromArgb(255, 244, 63, 94)),
        new GradientStop(0.48, MicroSugar.Mxui.Media.Color.FromArgb(144, 139, 92, 246)),
        // Equal offsets must retain their order to form a sharp violet/cyan edge.
        new GradientStop(0.48, MicroSugar.Mxui.Media.Color.FromArgb(255, 34, 211, 238)),
        new GradientStop(1, MicroSugar.Mxui.Media.Color.FromArgb(255, 34, 211, 238)));
    private readonly RadialGradientBrush _radialGradient = new(
        new Point(0.5, 0.5), 0.5, 0.5, new Point(0.5, 0.5),
        new GradientStop(0, MicroSugar.Mxui.Media.Colors.White),
        new GradientStop(0.55, MicroSugar.Mxui.Media.Color.FromArgb(190, 250, 204, 21)),
        new GradientStop(1, MicroSugar.Mxui.Media.Color.FromArgb(0, 250, 204, 21)));
    private readonly RadialGradientBrush _offsetRadialGradient = new(
        new Point(0.5, 0.5), 0.5, 0.5, new Point(0.25, 0.35),
        new GradientStop(0, MicroSugar.Mxui.Media.Colors.White),
        new GradientStop(0.58, MicroSugar.Mxui.Media.Color.FromArgb(210, 34, 211, 238)),
        new GradientStop(1, MicroSugar.Mxui.Media.Color.FromArgb(0, 59, 130, 246)));
    private readonly FontDescriptor _unicodeTextStyle = new(
        "Definitely Missing Mxui Font, sans-serif", 16);
    private readonly FontDescriptor _boldTextStyle = new(
        "sans-serif", 18, FontWeight.Bold);
    private readonly FontDescriptor _italicTextStyle = new(
        "serif", 16, style: FontStyle.Italic);
    public void Dispose()
    {
        foreach (var listener in _listeners) listener.Dispose();
        _listeners.Clear();
        DisposeTextLayouts();
    }
    public IVirtualView CreateView()
    {
        // Stack respects DesiredSize; render surfaces have no intrinsic content width.
        // Explicit widths are constrained by the available window width during measure.
        var drawing = _drawing = new DrawingSurface
        {
            Width = 640, Height = 500,
            Renderer = _platform.TrackRenderer(new DrawingRenderer((context, info, frame) =>
            {
                if (_showTextLayoutScene)
                {
                    DrawTextLayoutScene(context, info, frame);
                    return;
                }
                context.FillRectangle(new Rect(info.LogicalSize), MicroSugar.Mxui.Media.Color.FromRgb(35, 87, 137));
                var x = 14 + Math.Max(0, info.LogicalSize.Width - 48) * (0.5 + 0.5 * Math.Sin(frame.Timestamp.TotalSeconds));
                context.FillEllipse(new Rect(x, 80, 20, 20), MicroSugar.Mxui.Media.Colors.Gold);
                context.DrawLine(new Point(20, 140), new Point(200, 140), MicroSugar.Mxui.Media.Colors.White, 4);
                if (context is IStyledStrokeDrawingContext styled)
                    styled.StrokePath(_dashPath, MicroSugar.Mxui.Media.Colors.White, _dashStyle);
                context.FillRectangle(new Rect(20, 20, 50, 30), MicroSugar.Mxui.Media.Color.FromArgb(128, 255, 0, 0));
                if (context is ITextDrawingContext text)
                    text.DrawText($"Frame {frame.Number}", new Point(20, 52), MicroSugar.Mxui.Media.Colors.White,
                        new FontDescriptor(fontSize: 14, weight: FontWeight.Bold));
                context.FillPath(_path, MicroSugar.Mxui.Media.Colors.Gold, DrawingFillRule.EvenOdd);
                context.StrokePath(_path, MicroSugar.Mxui.Media.Colors.White, 3);
                if (context is IPathClipDrawingContext pathClip)
                {
                    using (context.Save())
                    {
                        pathClip.ClipPath(_path, DrawingFillRule.EvenOdd);
                        // Stripes stop at the curve and leave the inner hole untouched.
                        for (var stripe = 365; stripe < 480; stripe += 16)
                            context.FillRectangle(new Rect(stripe, 0, 6, 130), MicroSugar.Mxui.Media.Colors.Red);
                    }
                }
                using (context.Save())
                {
                    context.ConcatTransform(DrawingTransform.Translation(220, 25));
                    context.ConcatTransform(DrawingTransform.Rotation(Math.PI / 12));
                    context.ClipRectangle(new Rect(0, 0, 80, 40));
                    context.FillRectangle(new Rect(-20, -20, 120, 80), MicroSugar.Mxui.Media.Colors.White);
                    context.FillEllipse(new Rect(40, -10, 60, 60), MicroSugar.Mxui.Media.Colors.Red);
                }
                if (context is IImageBrushDrawingContext imageBrushes)
                {
                    var tiled = new DrawingImageBrush(_image, new Rect(4, 4, 40, 24), ImageStretch.None,
                        DrawingImageTileMode.Mirror, DrawingImageTileMode.Repeat, ImageSampling.Nearest);
                    imageBrushes.FillRectangle(new Rect(20, 210, 270, 82), tiled);

                    var cropped = new DrawingImageBrush(_image, new Rect(4, 4, 40, 24), ImageStretch.UniformToFill);
                    imageBrushes.FillPath(_imagePath, new Rect(330, 204, 280, 104), cropped, DrawingFillRule.EvenOdd);

                    // Must remain an ordinary solid fill after tile transforms and clips are restored.
                    context.FillRectangle(new Rect(20, 300, 590, 5), MicroSugar.Mxui.Media.Colors.White);
                }
                if (context is IBrushDrawingContext brushes)
                {
                    brushes.FillRectangle(new Rect(20, 326, 180, 58), _linearGradient);
                    brushes.FillPath(_gradientPath, new Rect(215, 320, 150, 70), _linearGradient);
                    brushes.FillRectangle(new Rect(380, 326, 100, 58), _radialGradient);
                    brushes.FillRectangle(new Rect(490, 326, 120, 25), _offsetRadialGradient);
                    brushes.FillPath(_radialGradientPath, new Rect(490, 354, 120, 32),
                        _offsetRadialGradient);

                    // The red marker is the R2 rectangle's expected focus at (0.25, 0.35).
                    context.FillEllipse(new Rect(518, 333, 4, 4), MicroSugar.Mxui.Media.Colors.Red);

                    // Must stay white after gradient creation, path clipping and local brush transforms.
                    context.FillRectangle(new Rect(20, 396, 590, 5), MicroSugar.Mxui.Media.Colors.White);
                }
                if (context is ITextDrawingContext validationText)
                {
                    validationText.DrawText("Mxui 文本 · Ελληνικά · العربية · 🙂", new Point(20, 410),
                        MicroSugar.Mxui.Media.Colors.White, _unicodeTextStyle);
                    validationText.DrawText("Bold 18 · fallback family", new Point(20, 438),
                        MicroSugar.Mxui.Media.Colors.White, _boldTextStyle);
                    validationText.DrawText("Italic 16 · baseline", new Point(320, 440),
                        MicroSugar.Mxui.Media.Colors.White, _italicTextStyle);
                }
            }))
        };
        var viewport = _viewport = new Viewport3D
        {
            Width = 640,
            Height = 180,
            Renderer = _platform.TrackRenderer(_platform.CreateViewportRenderer())
        };
        var toggle = new Button { Content = "Start continuous drawing", Width = 280, Height = 42 };
        var redraw = new Button { Content = "Request one redraw", Width = 280, Height = 42 };
        var visibility = new Button { Content = "Hide render surfaces", Width = 280, Height = 42 };
        var attachment = new Button { Content = "Detach drawing surface", Width = 280, Height = 42 };
        var textLayouts = new Button { Content = "Show graphics scene", Width = 280, Height = 42 };
        var resources = new Button { Content = "Snapshot resource diagnostics", Width = 640, Height = 42 };
        var surfaces = new StackPanel { Spacing = 8 };
        surfaces.Children.Add(drawing);
        surfaces.Children.Add(viewport);
        _listeners.Add(_platform.SubscribeClick(toggle, () =>
        {
            drawing.RenderMode = drawing.RenderMode == RenderMode.OnDemand ? RenderMode.Continuous : RenderMode.OnDemand;
            toggle.Content = drawing.RenderMode == RenderMode.Continuous ? "Stop continuous drawing" : "Start continuous drawing";
        }));
        _listeners.Add(_platform.SubscribeClick(redraw, () =>
        {
            drawing.InvalidateVisual();
            viewport.InvalidateVisual();
        }));
        var surfacesHidden = false;
        _listeners.Add(_platform.SubscribeClick(visibility, () =>
        {
            surfacesHidden = !surfacesHidden;
            _platform.SetSurfaceGroupVisible(surfaces, !surfacesHidden);
            visibility.Content = surfacesHidden ? "Restore render surfaces" : "Hide render surfaces";
        }));
        var drawingAttached = true;
        _listeners.Add(_platform.SubscribeClick(attachment, () =>
        {
            if (drawingAttached)
            {
                DisposeTextLayouts();
                surfaces.Children.Remove(drawing);
            }
            else
                surfaces.Children.Insert(0, drawing);
            drawingAttached = !drawingAttached;
            attachment.Content = drawingAttached ? "Detach drawing surface" : "Reattach drawing surface";
        }));
        _listeners.Add(_platform.SubscribeClick(textLayouts, () =>
        {
            _showTextLayoutScene = !_showTextLayoutScene;
            textLayouts.Content = _showTextLayoutScene ? "Show graphics scene" : "Show text layout scene";
            drawing.InvalidateVisual();
        }));
        _listeners.Add(_platform.SubscribeClick(resources, () => resources.Content = _platform.GetResourceDiagnostics()));
        drawing.RenderFailed += (_, _) => toggle.Content = $"Render failed: {drawing.LastRenderError?.Message}";
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(toggle);
        stack.Children.Add(redraw);
        stack.Children.Add(visibility);
        stack.Children.Add(attachment);
        stack.Children.Add(textLayouts);
        stack.Children.Add(resources);
        stack.Children.Add(surfaces);
        return new Window { Title = "Mxui Wasm render surfaces", Content = stack };
    }

    private void DrawTextLayoutScene(IDrawingContext context, RenderSurfaceInfo info, RenderFrame frame)
    {
        context.FillRectangle(new Rect(info.LogicalSize), MicroSugar.Mxui.Media.Color.FromRgb(24, 32, 48));
        if (context is not ITextLayoutContext layouts)
            throw new NotSupportedException("This scene requires ITextLayoutContext.");
        EnsureTextLayouts(layouts, info.Generation);

        if (context is ITextDrawingContext labels)
        {
            labels.DrawText($"TextLayout · frame {frame.Number} · generation {info.Generation}",
                new Point(20, 14), MicroSugar.Mxui.Media.Colors.White,
                new FontDescriptor(fontSize: 16, weight: FontWeight.Bold));
            labels.DrawText("Wrap + max lines + character ellipsis", new Point(20, 42),
                MicroSugar.Mxui.Media.Color.FromRgb(148, 210, 255), new FontDescriptor(fontSize: 12));
            labels.DrawText("Centered word ellipsis", new Point(330, 42),
                MicroSugar.Mxui.Media.Color.FromRgb(148, 210, 255), new FontDescriptor(fontSize: 12));
            labels.DrawText("Per-paragraph Auto + RTL ellipsis", new Point(330, 132),
                MicroSugar.Mxui.Media.Color.FromRgb(148, 210, 255), new FontDescriptor(fontSize: 12));
            labels.DrawText("Same layout resource drawn again", new Point(20, 190),
                MicroSugar.Mxui.Media.Color.FromRgb(148, 210, 255), new FontDescriptor(fontSize: 12));
        }

        DrawLayoutPanel(context, layouts, _wrappedLayout!, new Point(20, 62), new Size(280, 80));
        DrawLayoutPanel(context, layouts, _ellipsisLayout!, new Point(330, 62), new Size(280, 48));
        DrawLayoutPanel(context, layouts, _rtlLayout!, new Point(330, 152), new Size(280, 60));
        DrawLayoutPanel(context, layouts, _wrappedLayout!, new Point(20, 210), new Size(280, 80));

        var summary = $"wrap {_wrappedLayout!.Metrics.LineCount} lines / {_wrappedLayout.Metrics.Size} / " +
            $"overflow {_wrappedLayout.Metrics.HasOverflow}   ·   layouts {_platform.GetTextLayoutDiagnostics()}";
        if (context is ITextDrawingContext summaryText)
            summaryText.DrawText(summary, new Point(20, 310), MicroSugar.Mxui.Media.Colors.White,
                new FontDescriptor(fontSize: 13));
        // State restoration sentinel after all layout clips and font state.
        context.FillRectangle(new Rect(20, 340, 590, 5), MicroSugar.Mxui.Media.Colors.White);
    }

    private static void DrawLayoutPanel(IDrawingContext context, ITextLayoutContext layouts,
        TextLayout layout, Point origin, Size panelSize)
    {
        context.FillRectangle(new Rect(origin.X, origin.Y, panelSize.Width, panelSize.Height),
            MicroSugar.Mxui.Media.Color.FromArgb(90, 53, 86, 115));
        foreach (var line in layout.Metrics.Lines)
        {
            context.DrawLine(new Point(origin.X + line.Left, origin.Y + line.Baseline),
                new Point(origin.X + line.Left + line.Width, origin.Y + line.Baseline),
                MicroSugar.Mxui.Media.Color.FromArgb(100, 250, 204, 21));
        }
        layouts.DrawTextLayout(layout, origin, MicroSugar.Mxui.Media.Colors.White);
    }

    private void EnsureTextLayouts(ITextLayoutContext context, long generation)
    {
        if (_textLayoutGeneration == generation && _wrappedLayout is not null &&
            _ellipsisLayout is not null && _rtlLayout is not null) return;
        DisposeTextLayouts();
        try
        {
            _wrappedLayout = context.CreateTextLayout(new TextLayoutRequest(
                "Canvas measures words, Unicode 字形 and emoji 🙂 across several wrapped lines, then clips the remaining text with a character ellipsis.",
                new FontDescriptor("sans-serif", 14), new Size(280, 80), TextLayoutWrapping.Wrap,
                trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 3, lineHeight: 18,
                language: "en"));
            _ellipsisLayout = context.CreateTextLayout(new TextLayoutRequest(
                "Centered layout keeps complete words before adding an ellipsis marker.",
                new FontDescriptor("sans-serif", 14, FontWeight.Bold), new Size(280, 26),
                alignment: TextLayoutAlignment.Center, trimming: TextLayoutTrimming.WordEllipsis,
                maxLines: 1, lineHeight: 22, language: "en"));
            _rtlLayout = context.CreateTextLayout(new TextLayoutRequest(
                "Auto LTR paragraph\nمرحبا بإطار Mxui وهذه فقرة طويلة لاختبار موضع علامة الحذف",
                new FontDescriptor("sans-serif", 16), new Size(280, 60),
                alignment: TextLayoutAlignment.Start, trimming: TextLayoutTrimming.CharacterEllipsis,
                direction: TextLayoutDirection.Auto, maxLines: 2, lineHeight: 22, language: "ar"));
            _textLayoutGeneration = generation;
        }
        catch
        {
            DisposeTextLayouts();
            throw;
        }
    }

    private void DisposeTextLayouts()
    {
        _wrappedLayout?.Dispose();
        _ellipsisLayout?.Dispose();
        _rtlLayout?.Dispose();
        _wrappedLayout = _ellipsisLayout = _rtlLayout = null;
        _textLayoutGeneration = -1;
    }

    private static DrawingImage CreateValidationImage()
    {
        const int width = 48;
        const int height = 32;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                var band = x * 4 / width;
                (pixels[offset], pixels[offset + 1], pixels[offset + 2]) = band switch
                {
                    0 => ((byte)244, (byte)63, (byte)94),
                    1 => ((byte)250, (byte)204, (byte)21),
                    2 => ((byte)34, (byte)211, (byte)238),
                    _ => ((byte)59, (byte)130, (byte)246)
                };
                pixels[offset + 3] = (byte)((x + y) % 9 < 3 ? 144 : 255);
            }
        }
        return DrawingImage.FromRgba32(width, height, pixels);
    }
}
