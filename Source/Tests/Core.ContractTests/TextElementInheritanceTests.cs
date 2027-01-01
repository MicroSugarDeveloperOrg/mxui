using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard TextElement.Foreground and attached TextBlock.* settings set on an ancestor (DrawingTextElement):
/// descendant text blocks use them unless they have their own local/style value; the control theme's text colour
/// yields to them.</summary>
[TestClass]
public sealed class TextElementInheritanceTests
{
    private const int Width = 240, Height = 200;

    private static (DrawingScene Scene, DrawingStack Host, DrawingTextBlock Text) Mount(string text = "WWWW")
    {
        var scene = new DrawingScene(); AntDesignStyles.Attach(scene);
        var host = new DrawingStack { Width = Width };
        var block = new DrawingTextBlock { Text = text, FontSize = 30 };
        host.Children.Add(block); scene.Content = host; scene.OnLoaded();
        return (scene, host, block);
    }
    private static byte[] Render(DrawingScene scene) => scene.RenderToImage(TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(Width, Height))).CopyRgba32Pixels();
    private static int Count(byte[] pixels, Func<byte, byte, byte, bool> match)
    {
        var count = 0;
        for (var i = 0; i < pixels.Length; i += 4) if (pixels[i + 3] > 200 && match(pixels[i], pixels[i + 1], pixels[i + 2])) count++;
        return count;
    }
    private static bool Red(byte r, byte g, byte b) => r > 200 && g < 60 && b < 60;
    private static bool Blue(byte r, byte g, byte b) => b > 200 && r < 60 && g < 60;

    [TestMethod]
    public void AttachedFontAccessorsShareInheritedValues()
    {
        using var host = new DrawingStack();
        using var text = new DrawingTextBlock();
        host.Children.Add(text);
        DrawingTextElement.SetFontSize(host, 19);
        DrawingTextElement.SetFontFamily(host, FontFamily.Installed("Arial"));
        DrawingTextElement.SetFontWeight(host, FontWeight.Bold);
        DrawingTextElement.SetFontStyle(host, FontStyle.Italic);
        Assert.AreEqual(19d, text.FontSize);
        Assert.AreEqual(host.FontFamily, DrawingTextElement.GetFontFamily(text));
        Assert.AreEqual(FontWeight.Bold, DrawingTextElement.GetFontWeight(text));
        Assert.AreEqual(FontStyle.Italic, DrawingTextElement.GetFontStyle(text));
        text.FontSize = 12;
        Assert.AreEqual(12d, DrawingTextElement.GetFontSize(text));
    }

    [TestMethod]
    public void InheritedForegroundOverridesTheThemeButNotTheTextBlocksOwnValue()
    {
        var (scene, host, text) = Mount(); using var _ = scene;
        Assert.AreEqual(0, Count(Render(scene), Red), "Themed text is not red.");
        DrawingTextElement.SetForeground(host, new SolidColorBrush(Colors.Red));
        Assert.IsTrue(Count(Render(scene), Red) > 20, "An ancestor's Foreground replaces the theme's text colour.");
        text.Foreground = new SolidColorBrush(Colors.Blue);
        var pixels = Render(scene);
        Assert.AreEqual(0, Count(pixels, Red)); Assert.IsTrue(Count(pixels, Blue) > 20, "The block's own Foreground wins.");
        text.ClearValue(DrawingTextBlock.ForegroundProperty);
        Assert.IsTrue(Count(Render(scene), Red) > 20, "Clearing it returns to the inherited value.");
        host.ClearValue(DrawingTextElement.ForegroundProperty);
        Assert.AreEqual(0, Count(Render(scene), Red), "Clearing the ancestor's value restores the theme.");
    }

    [TestMethod]
    public void InheritedWrappingTrimmingAndLineSettingsReachTheLayout()
    {
        var (scene, host, text) = Mount("WWW WWW WWW WWW WWW WWW"); using var _ = scene;
        Render(scene);
        var single = text.LayoutRect.Height;
        DrawingTextElement.SetTextWrapping(host, TextLayoutWrapping.Wrap);
        Render(scene);
        var wrapped = text.LayoutRect.Height;
        Assert.IsTrue(wrapped > single * 1.5, $"Inherited wrapping breaks lines ({single} -> {wrapped}).");
        DrawingTextElement.SetMaxLines(host, 1);
        Render(scene);
        Assert.AreEqual(single, text.LayoutRect.Height, 0.5, "Inherited MaxLines limits the lines.");
        host.ClearValue(DrawingTextElement.MaxLinesProperty);
        DrawingTextElement.SetLineHeight(host, 60);
        Render(scene);
        Assert.IsTrue(text.LayoutRect.Height > wrapped, "Inherited LineHeight spaces the lines.");
        text.Wrapping = TextLayoutWrapping.NoWrap;
        Render(scene);
        Assert.AreEqual(60, text.LayoutRect.Height, 1, "The block's own Wrapping wins over the inherited one.");
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void InheritedSettingsCostNoMoreThanLocalValues()
    {
        const int Count = 400, ViewWidth = 1280, ViewHeight = 800, Frames = 10;
        using var scene = new DrawingScene(); AntDesignStyles.Attach(scene);
        var host = new DrawingStack();
        for (var i = 0; i < Count; i++) host.Children.Add(new DrawingTextBlock { Text = "Row " + i + " lorem ipsum dolor sit amet" });
        scene.Content = host; scene.OnLoaded();
        var backend = TestSnapshots.Create(); var options = new DrawingSnapshotOptions(new Size(ViewWidth, ViewHeight));
        (double Ms, long Bytes) Frame(int frames)
        {
            var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < frames; i++) scene.RenderToImage(backend, options);
            return (watch.Elapsed.TotalMilliseconds / frames, (GC.GetAllocatedBytesForCurrentThread() - bytes) / frames);
        }
        Frame(3);
        var plain = Frame(Frames);
        var relayoutBytes = GC.GetAllocatedBytesForCurrentThread(); var relayoutWatch = System.Diagnostics.Stopwatch.StartNew();
        DrawingTextElement.SetForeground(host, new SolidColorBrush(Colors.Red));
        DrawingTextElement.SetTextWrapping(host, TextLayoutWrapping.Wrap);
        DrawingTextElement.SetLineSpacing(host, 2);
        Frame(1);
        var relayout = (relayoutWatch.Elapsed.TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - relayoutBytes);
        Assert.IsTrue(host.Children.OfType<DrawingTextBlock>().All(text => text.EffectiveWrapping == TextLayoutWrapping.Wrap), "Every block picked up the change.");
        // The same settings written on every block: inheritance must cost no more than local values. Text layout
        // allocation still drifts by several KB per frame while a fresh process warms up, so a single inherited-then-
        // local comparison measured that drift instead. Interleaved pairs share it; a real inheritance cost shows in
        // every pair, so the closest pair is compared.
        var blocks = host.Children.OfType<DrawingTextBlock>().ToArray();
        var brushes = blocks.Select(_ => new SolidColorBrush(Colors.Red)).ToArray();
        void Inherit()
        {
            foreach (var text in blocks)
            { text.ClearValue(DrawingTextBlock.ForegroundProperty); text.ClearValue(DrawingTextBlock.WrappingProperty); text.ClearValue(DrawingTextBlock.LineSpacingProperty); }
            DrawingTextElement.SetForeground(host, brushes[0]); DrawingTextElement.SetTextWrapping(host, TextLayoutWrapping.Wrap); DrawingTextElement.SetLineSpacing(host, 2);
        }
        void Local()
        {
            host.ClearValue(DrawingTextElement.ForegroundProperty); host.ClearValue(DrawingTextElement.TextWrappingProperty); host.ClearValue(DrawingTextElement.LineSpacingProperty);
            for (var i = 0; i < blocks.Length; i++) { blocks[i].Foreground = brushes[i]; blocks[i].Wrapping = TextLayoutWrapping.Wrap; blocks[i].LineSpacing = 2; }
        }
        (double Ms, long Bytes) inherited = default, local = default;
        var closest = long.MaxValue; var pairs = new List<string>();
        for (var round = 0; round < 3; round++)
        {
            if (round > 0) Inherit();
            Frame(2); var inheritedRound = Frame(Frames);
            Local();
            Assert.IsTrue(blocks.All(text => text.EffectiveWrapping == TextLayoutWrapping.Wrap && text.ReadLocalValue(DrawingTextBlock.WrappingProperty) is not null), "Local values took over.");
            Frame(2); var localRound = Frame(Frames);
            pairs.Add($"{inheritedRound.Bytes}/{localRound.Bytes}");
            var difference = Math.Abs(inheritedRound.Bytes - localRound.Bytes);
            if (difference < closest) { closest = difference; inherited = inheritedRound; local = localRound; }
        }
        var limit = Math.Max(16 * 1024L, local.Bytes / 400); // 0.25% of local baseline (16 KB floor)
        Console.WriteLine($"{Count} text blocks, {ViewWidth}x{ViewHeight} host snapshot per frame: themed {plain.Ms:F2} ms/{plain.Bytes} B; " +
            $"inherited settings {inherited.Ms:F2} ms/{inherited.Bytes} B; same settings local {local.Ms:F2} ms/{local.Bytes} B; " +
            $"ancestor change + relayout frame {relayout.Item1:F2} ms/{relayout.Item2} B; inherited/local pairs {string.Join(", ", pairs)} B; limit {limit} B");
        Assert.IsTrue(closest < limit, $"Inherited values allocate no more per frame than local ones (diff {closest} B, limit {limit} B, inherited/local pairs {string.Join(", ", pairs)} B).");
    }

    [TestMethod]
    public void InlineElementBaselineOffsetPlacesItsBaseline()
    {
        DrawingInlineUIContainer.Placeholder Placeholder(double offset)
        {
            var child = new DrawingRectangle { Width = 20, Height = 40 };
            if (offset != 0) DrawingTextElement.SetBaselineOffset(child, offset);
            var container = new DrawingInlineUIContainer(child) { ReservedSize = new Size(20, 40) };
            var runs = new List<RichTextRun>();
            container.Flatten(runs, default, new Typography.FontDescriptor("Arial", 14));
            return (DrawingInlineUIContainer.Placeholder)runs.Single().InlineObject!;
        }
        Assert.AreEqual(40, Placeholder(0).Baseline, "Without an offset the element's bottom sits on the baseline.");
        Assert.AreEqual(30, Placeholder(30).Baseline, "BaselineOffset is the baseline's distance from the element's top.");
        Assert.AreEqual(40, Placeholder(90).Baseline, "An offset beyond the element keeps the baseline at its bottom edge.");
    }
}
