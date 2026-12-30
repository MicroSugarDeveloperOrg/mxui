using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSoftKeyboardTests
{
    [TestMethod]
    [DataRow(SoftKeyboardMode.Latin)]
    [DataRow(SoftKeyboardMode.Numeric)]
    [DataRow(SoftKeyboardMode.Symbols)]
    [DataRow(SoftKeyboardMode.Pinyin)]
    public void CompactKeyLabelsFitTheirFullTouchSlots(SoftKeyboardMode mode)
    {
        CheckSlots(mode, 430, Enumerable.Range(320, 111), false);
    }

    [TestMethod]
    public void NarrowKeyboardInWideWindowMeasuresItsOwnKeys()
        => CheckSlots(SoftKeyboardMode.Latin, 830, [340], true);

    [TestMethod]
    [DataRow(SoftKeyboardMode.Latin)]
    [DataRow(SoftKeyboardMode.Numeric)]
    [DataRow(SoftKeyboardMode.Symbols)]
    [DataRow(SoftKeyboardMode.Pinyin)]
    public void InlineKeyboardFillsWeightedSlotsAcrossWidths(SoftKeyboardMode mode)
        => CheckSlots(mode, 1400, Enumerable.Range(0, 55).Select(i => 320 + 20 * i)
            .Concat([409, 410, 599, 600, 601, 679, 680, 681]).Distinct().OrderBy(w => w), true);

    private static void CheckSlots(SoftKeyboardMode mode, int viewport, IEnumerable<int> widths, bool inline)
    {
        using var f = new ViewportFixture(inline ? viewport : 320, 800, styled: true);
        if (inline) f.Host.PresentationMode = SoftKeyboardPresentationMode.Inline;
        f.Editor.ReturnKey = TextInputReturnKey.Next;
        f.Keyboard.Mode = mode;
        if (mode == SoftKeyboardMode.Pinyin) Type(f.Keyboard, "ni");
        TestSnapshots.Capture(viewport, 800, drawing =>
        {
            var renderer = f.Scene.CreateRenderer();
            var surface = new KeyboardFrameSurface(drawing);
            renderer.Attach(surface);
            try
            {
                var count = 0;
                foreach (var width in widths)
                {
                    if (inline) f.Card.Width = width;
                    var window = inline ? viewport : width;
                    f.Resize(window, 800);
                    surface.Info = new(new Size(window, 800), window, 800, 1, 1);
                    renderer.Resize(surface.Info);
                    renderer.Render(new(width, TimeSpan.Zero, TimeSpan.Zero));
                    var buttons = Descendants(f.Host.Child!).OfType<DrawingButton>()
                        .Where(b => b.CommandParameter is SoftKeyboardKey or SoftKeyboardCandidate).ToArray();
                    Assert.HasCount(f.Keyboard.Rows.Sum(row => row.Keys.Count) + (mode == SoftKeyboardMode.Pinyin ? 8 : 0), buttons);
                    Assert.AreEqual((double)width, f.Host.Child!.LayoutRect.Width, 1e-6);
                    foreach (var button in buttons)
                    {
                        var caption = Descendants(button).OfType<DrawingTextBlock>().Single();
                        var text = button.CommandParameter is SoftKeyboardCandidate candidate ? candidate.Text : (string)button.Content!;
                        using var layout = ((ITextLayoutContext)drawing).CreateTextLayout(new TextLayoutRequest(text, caption.TextStyle));
                        var size = layout!.Metrics.Size;
                        var slot = button.LayoutRect;
                        var message = $"{mode} {width} '{text}' natural={size} caption={caption.LayoutRect} slot={slot}";
                        Assert.IsTrue(size.Width > 0 && size.Width <= caption.LayoutRect.Width + 1e-6 &&
                            size.Height <= caption.LayoutRect.Height + 1e-6, message);
                        double x = 0, y = 0;
                        for (IDrawingElement? node = caption; node != button; node = node!.VisualParent)
                        {
                            x += node!.LayoutRect.X;
                            y += node.LayoutRect.Y;
                        }
                        Assert.IsTrue(size.Width + button.Padding.Horizontal + button.BorderThickness.Horizontal <= slot.Width + 1e-6 &&
                            x >= -1e-6 && y >= -1e-6 && x + size.Width <= slot.Width + 1e-6 &&
                            y + size.Height <= slot.Height + 1e-6, message);
                        if (button.CommandParameter is SoftKeyboardKey)
                        {
                            if (!inline) Assert.IsTrue(slot.Height >= 44 && slot.Width >= (width - 10 - 27) / 11d - 1e-6, message);
                            var row = (DrawingPanel)button.VisualParent!;
                            var keys = row.Children.OfType<DrawingButton>().ToArray();
                            var spacing = width < 600 ? 3 : 6;
                            var weight = ((SoftKeyboardKey)button.CommandParameter).Weight;
                            var total = keys.Sum(k => ((SoftKeyboardKey)k.CommandParameter!).Weight);
                            var expected = (row.LayoutRect.Width - (keys.Length - 1) * spacing) * weight / total;
                            Assert.AreEqual(expected, slot.Width, 1e-6, message);
                            Assert.AreEqual(row.LayoutRect.Height, slot.Height, 1e-6, message);
                        }
                        count++;
                    }
                }
                Console.WriteLine($"{mode} viewport={viewport} DIP, {count} labels");
            }
            finally { renderer.Detach(); }
        });
    }

    [TestMethod]
    [DataRow(1d)]
    [DataRow(1.1d)]
    [DataRow(1.25d)]
    [DataRow(1.3d)]
    [DataRow(1.35d)]
    [DataRow(1.5d)]
    [DataRow(1.75d)]
    [DataRow(2.25d)]
    [DataRow(2.625d)]
    [DataRow(2.8d)]
    [DataRow(3d)]
    [DataRow(3.5d)]
    public void DockingNeverCreatesScrollForFittingContent(double scale)
    {
        const int width = 1080, height = 2400;
        var size = new Size(width / scale, height / scale);
        using var f = new ViewportFixture(size.Width, size.Height, styled: true, avoid: true);
        f.Host.PresentationMode = SoftKeyboardPresentationMode.ViewportBottom;
        TestSnapshots.Capture(width, height, drawing =>
        {
            var renderer = f.Scene.CreateRenderer();
            var surface = new KeyboardFrameSurface(drawing) { Info = new(size, width, height, scale, scale, 1) };
            renderer.Attach(surface);
            try
            {
                renderer.Resize(surface.Info);
                renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                var popup = (DrawingElement)f.Popup!;
                var viewer = Descendants(popup).OfType<DrawingScrollViewer>().First();
                var bars = Descendants(popup).OfType<DrawingScrollBar>().Count(b => b.IsVisible);
                Console.WriteLine($"scale={scale} edgePx={popup.LayoutRect.Top * scale:F3} extent={viewer.ExtentHeight:F4} viewport={viewer.ViewportHeight:F4} scrollable={viewer.ScrollableHeight:R} policy={viewer.VerticalScrollBarVisibility} visibleBars={bars}");
                Assert.AreEqual(0d, viewer.ScrollableHeight);
                Assert.AreEqual(0, bars);
            }
            finally { renderer.Detach(); }
        }, scale);
    }

    [TestMethod]
    [DataRow(390, 800, 1d)]
    [DataRow(1080, 2400, 1.1)]
    [DataRow(1080, 2400, 2.25)]
    [DataRow(1080, 2400, 3.5)]
    [DataRow(1080, 2400, 2.625)]
    [DataRow(1080, 2400, 1.25)]
    [DataRow(1080, 2400, 1.5)]
    [DataRow(1080, 2400, 1.75)]
    public void DockedKeyboardCoversCornersAndReturnsToRoundedInline(int width, int height, double scale)
    {
        var size = new Size(width / scale, height / scale);
        using var f = new ViewportFixture(size.Width, size.Height, styled: true, avoid: true);
        f.Host.PresentationMode = SoftKeyboardPresentationMode.ViewportBottom;
        f.Viewport!.Background = Brushes.Blue;
        f.Keyboard.Background = Brushes.Red;
        double edge = 0;
        var image = TestSnapshots.Capture(width, height, drawing =>
        {
            var renderer = f.Scene.CreateRenderer();
            var surface = new KeyboardFrameSurface(drawing) { Info = new(size, width, height, scale, scale, 1) };
            renderer.Attach(surface);
            try
            {
                renderer.Resize(surface.Info);
                renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                edge = f.Popup!.LayoutRect.Top * scale;
                Console.WriteLine($"scale={scale} edge={edge:R} page={f.Viewport.LayoutRect.Bottom * scale:R}");
            }
            finally { renderer.Detach(); }
        }, scale);
        var pixels = image.CopyRgba32Pixels();
        int top = (int)Math.Round(edge);
        for (int y = top - 3; y <= top + 3; y++)
        for (int x = 0; x < width; x++)
        {
            int i = (width * y + x) * 4;
            if (pixels[i] != (y < top ? 0 : 255) || pixels[i + 1] != 0 ||
                pixels[i + 2] != (y < top ? 255 : 0) || pixels[i + 3] != 255)
                Assert.Fail($"({x},{y}) edge={edge:R} rgba={Convert.ToHexString(pixels.AsSpan(i, 4))}");
        }
        Assert.AreEqual((double)top, edge, 1e-8);
        foreach (var x in new[] { 0, width - 1 })
        {
            int i = (width * (height - 1) + x) * 4;
            CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, pixels[i..(i + 4)]);
        }
        f.Host.PresentationMode = SoftKeyboardPresentationMode.Inline;
        f.Card.Width = 340;
        f.Resize(390, 800);
        Assert.IsTrue(((DrawingBorder)f.Host.Child!).CornerRadius.TopLeft > 0);
    }

    [TestMethod]
    public void KeyboardPreservesDesktopMetricsAndApplicationKeyStyle()
    {
        using var f = new ViewportFixture(900, 800, styled: true);
        f.Card.Width = 900;
        f.Resize(900, 800);
        var button = Descendants(f.Host.Child!).OfType<DrawingButton>().First(b => b.CommandParameter is SoftKeyboardKey);
        Assert.AreEqual(new Thickness(15, 0), button.Padding);
        Assert.AreEqual(HorizontalAlignment.Stretch, button.HorizontalAlignment);
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForClass("soft-keyboard-key"),
            [new DrawingStyleSetter(DrawingContentControl.PaddingProperty, new Thickness(1)),
             new DrawingStyleSetter(DrawingButton.FontSizeProperty, 13d)])]).Attach(button);
        f.Resize(360, 800);
        Assert.AreEqual(new Thickness(1), button.Padding);
        Assert.AreEqual(13d, button.FontSize);
    }
}
