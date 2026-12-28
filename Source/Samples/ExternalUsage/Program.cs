using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace ExternalUsage;

public sealed class CompatTransform { }
public sealed class ArcGlyph : DrawingBorder
{
    public new CompatTransform? RenderTransform { get; set; }
}

internal static class Program
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static void Main()
    {
        using var page = Compat.Create();
        Require(page.Children.Single() is ArcGlyph { Transitions: [DrawingTransformTransition transition] }
            && ReferenceEquals(transition.Property, DrawingElement.RenderTransformProperty), "C147 shadowed transform");
        Console.WriteLine("PASS C147");
        Layout();
        Selection();
    }

    private sealed class Surface(ITextLayoutProvider text) : IRenderSurface, IDrawingSurfaceFeature,
        IRenderSurfaceTextLayoutFeature, ITextLayoutProvider, IFontCoverage
    {
        public TextLayout CreateTextLayout(TextLayoutRequest request) => text.CreateTextLayout(request);
        public ITextFormatter CreateTextFormatter(TextLayoutRequest request) => text.CreateTextFormatter(request);
        public FontLookupStatus GetGlyph(FontDescriptor face, int codePoint, out ushort glyphIndex) =>
            text.GetFontCoverage()!.GetGlyph(face, codePoint, out glyphIndex);
        public FontLookupStatus MatchCharacter(FontDescriptor request, int codePoint,
            out FontMatch? match, System.Globalization.CultureInfo? culture = null) =>
            text.GetFontCoverage()!.MatchCharacter(request, codePoint, out match, culture);
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(320, 80), 320, 80, 1, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new SkiaDrawingSession(320, 80);
    }

    private sealed class Label(DrawingScene scene) : DrawingElement
    {
        public bool Measured, Painted;
        public void Check(string stage, IDrawingContext? context = null)
        {
            Require(scene.TryGetTextLayoutProvider(out var provider), stage + " provider");
            using var layout = provider!.CreateTextLayout(new TextLayoutRequest("Mxui", FontDescriptor.Default));
            Require(layout.IsCurrent && layout.Metrics.Size.Width > 0 && layout.TryGetGeometry(out var geometry)
                && geometry!.HitTestTextRange(0, 1).Any(r => r.Width > 0), stage + " layout");
            var coverage = provider.GetFontCoverage();
            Require(coverage != null && coverage.GetGlyph(FontDescriptor.Default, 'M', out var glyph) == FontLookupStatus.Found
                && glyph != 0 && coverage.MatchCharacter(FontDescriptor.Default, 'M', out var match) == FontLookupStatus.Found
                && match != null, stage + " font");
            if (context != null) ((ITextLayoutContext)context).DrawTextLayout(layout, Point.Zero, Colors.Black);
        }

        protected override Size MeasureOverride(Size available)
        {
            // The first unmounted measure precedes the snapshot's drawing session.
            // The frame callback resets Measured so a missing provider there fails.
            if (!scene.TryGetTextLayoutProvider(out _)) return new Size(120, 40);
            Check("measure");
            Measured = true;
            return new Size(120, 40);
        }

        protected override void OnDraw(IDrawingContext context)
        {
            Check("paint", context);
            Painted = true;
        }
    }

    private static void Layout()
    {
        using var scene = new DrawingScene();
        var label = new Label(scene);
        scene.Children.Add(label);
        scene.RenderToImage(new SkiaDrawingSnapshotBackend(), new DrawingSnapshotOptions(new Size(320, 80), 1, 1));
        Require(label.Painted, "snapshot");
        label.Check("after snapshot");
        var renderer = scene.CreateRenderer();
        Require(new SkiaDrawingSnapshotBackend().TryGetTextLayoutProvider(1, out var text), "surface text");
        var surface = new Surface(text!);
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        bool ran = false;
        using var callback = scene.RequestAnimationFrame(_ =>
        {
            label.Check("animation");
            label.Measured = label.Painted = false;
            label.InvalidateMeasure();
            ran = true;
        });
        label.InvalidateVisual();
        renderer.Render(new(2, TimeSpan.FromMilliseconds(16), TimeSpan.FromMilliseconds(16)));
        renderer.Detach();
        Require(ran && label.Measured && label.Painted, "frame");
        Console.WriteLine("PASS C148 C149 snapshot, frame, measure, draw, glyph");
    }

    private static void Selection()
    {
        using var scene = new DrawingScene();
        using var face = SkiaSharp.SKTypeface.FromFamilyName("Consolas");
        Console.WriteLine($"C151 requested=Consolas systemMatch={face.FamilyName}");
        var font = new FontDescriptor("Consolas", 28);
        var block = new DrawingSelectableTextBlock
        {
            Width = 320, Height = 80, Foreground = Brushes.Black,
            SelectionBrush = Brushes.Blue, SelectionForegroundBrush = Brushes.White,
            RichText = new RichTextDocument(new[] {
                new RichTextRun("public ", new(font, Colors.Red)),
                new RichTextRun("int H", new(font, Colors.Green)) })
        };
        scene.Children.Add(block);
        scene.Arrange(new Rect(0, 0, 320, 80));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        block.Arrange(new Rect(0, 0, 320, 80));
        Require(block.Focus(), "selection focus");
        block.SelectText(0, 10);
        using var session = new SkiaDrawingSession(320, 80);
        block.Draw(session.Context);
        var rgba = session.Snapshot().CopyRgba32Pixels();
        int white = 0, green = 0, red = 0;
        var blue = new int[320];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] < 240) continue;
            int r = rgba[i], g = rgba[i + 1], b = rgba[i + 2];
            if (r > 230 && g > 230 && b > 230) white++;
            if (g > 90 && r < 40 && b < 40) green++;
            if (r > 230 && g < 30) red++;
            if (b > 230 && r < 40 && g < 40) blue[i / 4 % 320]++;
        }
        int left = Array.FindIndex(blue, x => x > 0), right = Array.FindLastIndex(blue, x => x > 0);
        Console.WriteLine($"C151 white={white} green={green} red={red} selection={left}..{right}");
        Require(left >= 0 && right > left && blue[left..(right + 1)].All(n => n > 0), "C151 selection gap");
        Require(white > 0 && green > 0 && red == 0, "C151 selected foreground");
    }
}
