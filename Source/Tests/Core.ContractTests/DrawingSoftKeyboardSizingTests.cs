using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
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
        using var f = new ViewportFixture(320, 800, styled: true);
        f.Editor.ReturnKey = TextInputReturnKey.Next;
        f.Keyboard.Mode = mode;
        if (mode == SoftKeyboardMode.Pinyin) Type(f.Keyboard, "ni");
        TestSnapshots.Capture(430, 800, drawing =>
        {
            var renderer = f.Scene.CreateRenderer();
            var surface = new KeyboardFrameSurface(drawing);
            renderer.Attach(surface);
            try
            {
                var count = 0;
                for (var width = 320; width <= 430; width++)
                {
                    f.Resize(width, 800);
                    surface.Info = new(new Size(width, 800), width, 800, 1, 1);
                    renderer.Resize(surface.Info);
                    renderer.Render(new(width, TimeSpan.Zero, TimeSpan.Zero));
                    var buttons = Descendants(f.Host.Child!).OfType<DrawingButton>()
                        .Where(b => b.CommandParameter is SoftKeyboardKey or SoftKeyboardCandidate).ToArray();
                    Assert.HasCount(f.Keyboard.Rows.Sum(row => row.Keys.Count) + (mode == SoftKeyboardMode.Pinyin ? 8 : 0), buttons);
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
                            Assert.IsTrue(slot.Height >= 44 && slot.Width >= (width - 10 - 27) / 11d - 1e-6, message);
                        count++;
                    }
                }
                Console.WriteLine($"{mode} 320..430 DIP, {count} labels");
            }
            finally { renderer.Detach(); }
        });
    }

    [TestMethod]
    public void KeyboardPreservesDesktopMetricsAndApplicationKeyStyle()
    {
        using var f = new ViewportFixture(900, 800, styled: true);
        var button = Descendants(f.Host.Child!).OfType<DrawingButton>().First(b => b.CommandParameter is SoftKeyboardKey);
        Assert.AreEqual(new Thickness(15, 0), button.Padding);
        Assert.AreEqual(HorizontalAlignment.Left, button.HorizontalAlignment);
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForClass("soft-keyboard-key"),
            [new DrawingStyleSetter(DrawingContentControl.PaddingProperty, new Thickness(1)),
             new DrawingStyleSetter(DrawingButton.FontSizeProperty, 13d)])]).Attach(button);
        f.Resize(360, 800);
        Assert.AreEqual(new Thickness(1), button.Padding);
        Assert.AreEqual(13d, button.FontSize);
    }
}
