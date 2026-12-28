using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.RenderSample;

public sealed class AppleTextValidationScenario : IRenderSampleScenario
{
    private DrawingSurface? _surface;

    public void Dispose()
    {
        _surface = null;
    }

    public IVirtualView CreateView()
    {
        var renderer = new AppleTextValidationRenderer();
        var surface = _surface = new DrawingSurface { Width = 360, Height = 560, Renderer = renderer };
        var redraw = new Button { Content = "Request redraw", Width = 180, Height = 38 };
        redraw.Click += (_, _) => surface.InvalidateVisual();

        var holder = new StackPanel { Spacing = 8 };
        holder.Children.Add(surface);
        var attached = true;
        var attachment = new Button { Content = "Detach surface", Width = 180, Height = 38 };
        attachment.Click += (_, _) =>
        {
            if (attached)
            {
                surface.Renderer = null;
                holder.Children.Remove(surface);
            }
            else
            {
                holder.Children.Add(surface);
                surface.Renderer = renderer;
            }
            attached = !attached;
            attachment.Content = attached ? "Detach surface" : "Reattach surface";
        };

        var diagnostics = new Button { Content = "Snapshot TextLayout resources", Width = 360, Height = 42 };
        diagnostics.Click += (_, _) => diagnostics.Content = renderer.Diagnostics;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(redraw);
        actions.Children.Add(attachment);
        var root = new StackPanel { Spacing = 8 };
        root.Children.Add(actions);
        root.Children.Add(diagnostics);
        root.Children.Add(holder);
        return new Window
        {
            Title = "Mxui Apple CoreText validation",
            Width = 430,
            Height = 720,
            Background = new SolidColorBrush(Colors.White),
            Content = root
        };
    }
}

internal sealed class AppleTextValidationRenderer : IRenderSurfaceRenderer
{
    private IDrawingSurfaceFeature? _feature;
    private RenderSurfaceInfo? _info;
    private TextLayout? _wrapped;
    private TextLayout? _ellipsis;
    private TextLayout? _rtl;
    private long _layoutGeneration = -1;
    private int _activeLayouts, _totalLayouts, _attachCount, _detachCount, _renderCount;

    public string Diagnostics =>
        $"generation {_info?.Generation.ToString() ?? "none"} · active {_activeLayouts} / total {_totalLayouts} · " +
        $"attach {_attachCount} / detach {_detachCount} · renders {_renderCount}";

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
        if (_layoutGeneration == generation && _wrapped is not null && _ellipsis is not null && _rtl is not null) return;
        DisposeLayouts();
        try
        {
            _wrapped = Create(context, new TextLayoutRequest(
                "CoreText shapes Unicode 字形 and wraps this paragraph. Extra words verify the third-line ellipsis and clipping boundary.",
                new FontDescriptor(fontSize: 14), new Size(320, 78), TextLayoutWrapping.Wrap,
                trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 3, lineHeight: 21));
            _ellipsis = Create(context, new TextLayoutRequest(
                "Centered bold text is deliberately too long for this single line.",
                new FontDescriptor(fontSize: 14, weight: FontWeight.Bold), new Size(320, 26),
                alignment: TextLayoutAlignment.Center, trimming: TextLayoutTrimming.WordEllipsis,
                maxLines: 1, lineHeight: 22));
            _rtl = Create(context, new TextLayoutRequest(
                "Auto LTR paragraph\nمرحبا بإطار Mxui وهذه فقرة طويلة لاختبار موضع علامة الحذف",
                new FontDescriptor(fontSize: 16), new Size(320, 60),
                alignment: TextLayoutAlignment.Start, trimming: TextLayoutTrimming.CharacterEllipsis,
                direction: TextLayoutDirection.Auto, maxLines: 2, lineHeight: 23));
            _layoutGeneration = generation;
        }
        catch { DisposeLayouts(); throw; }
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
        var labels = context as ITextDrawingContext
            ?? throw new NotSupportedException("This sample requires ITextDrawingContext.");
        labels.DrawText($"CoreText · frame {frame.Number} · generation {info.Generation} · scale {info.ScaleX:0.##}",
            new Point(20, 12), Colors.White, new FontDescriptor(fontSize: 16, weight: FontWeight.Bold));
        labels.DrawText("Wrap + max lines + clip", new Point(20, 42), DrawingColor.FromRgb(148, 210, 255));
        labels.DrawText("Centered tail ellipsis", new Point(20, 154), DrawingColor.FromRgb(148, 210, 255));
        labels.DrawText("Per-paragraph Auto + RTL visual-end ellipsis", new Point(20, 244), DrawingColor.FromRgb(148, 210, 255));
        labels.DrawText("Same native layout drawn a second time", new Point(20, 338), DrawingColor.FromRgb(148, 210, 255));
        DrawPanel(context, layouts, _wrapped!, new Point(20, 62), new Size(320, 78));
        DrawPanel(context, layouts, _ellipsis!, new Point(20, 174), new Size(320, 48));
        DrawPanel(context, layouts, _rtl!, new Point(20, 264), new Size(320, 60));
        DrawPanel(context, layouts, _wrapped!, new Point(20, 358), new Size(320, 78));
        labels.DrawText($"{Diagnostics} · lines {_wrapped!.Metrics.LineCount} · overflow {_wrapped.Metrics.HasOverflow}",
            new Point(20, 458), Colors.White, new FontDescriptor(fontSize: 12));
        context.FillRectangle(new Rect(20, 492, 320, 5), Colors.White);
    }

    private static void DrawPanel(IDrawingContext context, ITextLayoutContext layouts,
        TextLayout layout, Point origin, Size size)
    {
        context.FillRectangle(new Rect(origin.X, origin.Y, size.Width, size.Height), DrawingColor.FromArgb(90, 53, 86, 115));
        foreach (var line in layout.Metrics.Lines)
            context.DrawLine(new Point(origin.X + line.Left, origin.Y + line.Baseline),
                new Point(origin.X + line.Left + line.Width, origin.Y + line.Baseline),
                DrawingColor.FromArgb(100, 250, 204, 21));
        layouts.DrawTextLayout(layout, origin, Colors.White);
    }
}
