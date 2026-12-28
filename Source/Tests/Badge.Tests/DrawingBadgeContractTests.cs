using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingBadgeContractTests
{
    [TestMethod]
    public void GalleryCanAttachInsideAStyleTransaction()
    {
        // All Ant Design themes coexist in an application, even before Steps is visited.
        using var slot = new DrawingPanel();
        DrawingStepLayout.SetPart(slot, StepLayoutPart.Header);
        DrawingBadgePresenter.SetPart(slot, BadgePresenterPart.Content);
        Assert.AreEqual(StepLayoutPart.Header, DrawingStepLayout.GetPart(slot));
        Assert.AreEqual(BadgePresenterPart.Content, DrawingBadgePresenter.GetPart(slot));
        using var scene = new DrawingScene();
        using var theme = AntDesignStyles.Attach(scene);
        using var page = new RenderSampleBadges();
        using (DrawingStyles.BeginUpdate()) scene.Children.Add(page);
        scene.Measure(1100, 1000); scene.Arrange(new Rect(0, 0, 1100, 1000));
        Assert.IsNotNull(Marker(page.Children.OfType<DrawingWrapPanel>().First().Children.OfType<DrawingBadge>().First()));
    }
    private static AntDesignBadgeIndicator Marker(DrawingBadge badge) => badge.TemplateNameScope!.Get<AntDesignBadgeIndicator>("PART_Indicator");
    [TestMethod]
    public void CountOverflowDotAndZeroAreIndependentOfAnyTheme()
    {
        using var badge = new DrawingBadge();
        Assert.IsNull(badge.Template); Assert.IsNull(badge.Background); Assert.IsFalse(badge.IsIndicatorVisible);
        badge.Count = 100; Assert.AreEqual("99+", badge.DisplayCount);
        badge.OverflowCount = 999; Assert.AreEqual("100", badge.DisplayCount);
        badge.Count = 0; Assert.IsFalse(badge.IsIndicatorVisible);
        badge.ShowZero = true; Assert.IsTrue(badge.IsIndicatorVisible); Assert.AreEqual("0", badge.DisplayCount);
        badge.Dot = true; Assert.IsTrue(badge.IsDot); Assert.AreEqual("", badge.DisplayCount);
        badge.ShowZero = false; Assert.IsFalse(badge.IsIndicatorVisible);
        badge.Count = null; Assert.IsTrue(badge.IsIndicatorVisible);
        badge.Dot = false; badge.Status = BadgeStatus.Success; Assert.IsTrue(badge.IsDot); Assert.IsTrue(badge.IsIndicatorVisible);
        badge.Count = -1; Assert.IsNull(badge.Count, "Invalid counts retain the previous value.");
        badge.Offset = new Point(double.NaN, 0); Assert.AreEqual(Point.Zero, badge.Offset);
    }
    [TestMethod]
    public void AntDesignSizesAndStatusColorsUpdateWithoutReplacingParts()
    {
        using var scene = new DrawingScene(); using var theme = AntDesignStyles.Attach(scene);
        using var badge = new DrawingBadge { Count = 8 }; scene.Children.Add(badge);
        var marker = Marker(badge); badge.Measure(800, 600);
        Assert.AreEqual(20d, marker.Height); Assert.AreEqual(20d, marker.MinWidth);
        badge.Size = BadgeSize.Small; Assert.AreEqual(14d, marker.Height); Assert.AreEqual(14d, marker.MinWidth);
        badge.Dot = true; Assert.AreEqual(6d, marker.Height); Assert.AreEqual(6d, marker.Width); Assert.AreEqual(0d, marker.MinWidth);
        badge.Status = BadgeStatus.Success; Assert.IsTrue(badge.TryFindResource("antd.success", out var success)); Assert.AreEqual(success, badge.Background);
        badge.Background = Brushes.Purple; badge.Status = BadgeStatus.Warning; Assert.AreSame(Brushes.Purple, badge.Background);
        badge.Dot = false; Assert.AreEqual(14d, marker.Height); Assert.IsTrue(double.IsNaN(marker.Width)); Assert.AreEqual(14d, marker.MinWidth);
        Assert.AreSame(marker, Marker(badge));
        badge.Theme = null; Assert.IsTrue(marker.IsDisposed); Assert.IsNull(badge.TemplateRoot);
        Assert.AreSame(Brushes.Purple, badge.Background); Assert.IsNull(badge.Foreground);
    }
    [TestMethod]
    public void ZeroHasNoStandaloneSpaceAndOverlayDoesNotConsumeContentSpace()
    {
        using var scene = new DrawingScene(); using var theme = AntDesignStyles.Attach(scene);
        using var badge = new DrawingBadge { Count = 0 }; scene.Children.Add(badge);
        badge.Measure(800, 600); Assert.AreEqual(Size.Zero, badge.DesiredSize);
        using var content = new DrawingButton { Width = 80, Height = 40 };
        badge.Content = content; badge.Count = 5; badge.Measure(800, 600); badge.Arrange(new Rect(0, 0, 80, 40));
        Assert.AreEqual(new Size(80, 40), badge.DesiredSize);
        Assert.AreEqual(new Rect(70, -10, 20, 20), Marker(badge).LayoutRect);
        badge.Offset = new Point(4, 3); badge.UpdateLayout(); Assert.AreEqual(new Rect(74, -7, 20, 20), Marker(badge).LayoutRect);
        badge.FlowDirection = DrawingFlowDirection.RightToLeft; badge.UpdateLayout(); Assert.AreEqual(-14d, Marker(badge).LayoutRect.X);
        var oldRoot = badge.TemplateRoot!; badge.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        Assert.IsTrue(oldRoot.IsDisposed); Assert.IsFalse(content.IsDisposed); Assert.AreSame(badge, content.LogicalParent); Assert.IsNull(content.VisualParent);
    }
    [TestMethod]
    public void PulseIsTemplateOwnedAndHonorsReducedMotionVisibilityAndDisposal()
    {
        using var scene = new DrawingScene(); using var theme = AntDesignStyles.Attach(scene);
        using var badge = new DrawingBadge { Status = BadgeStatus.Processing, Text = "Processing" }; scene.Children.Add(badge); scene.OnLoaded();
        var marker = Marker(badge); Assert.IsTrue(marker.IsProcessing); Assert.IsTrue(marker.IsPulseActive);
        scene.IsReducedMotionPreferred = true; Assert.IsFalse(marker.IsPulseActive);
        scene.IsReducedMotionPreferred = false; Assert.IsTrue(marker.IsPulseActive);
        badge.Status = BadgeStatus.Success; Assert.IsFalse(marker.IsPulseActive);
        badge.Status = BadgeStatus.Processing; Assert.IsTrue(marker.IsPulseActive);
        badge.Count = 0; Assert.IsFalse(marker.IsPulseActive);
        badge.Count = null; Assert.IsTrue(marker.IsPulseActive);
        badge.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        Assert.IsTrue(marker.IsDisposed); Assert.IsFalse(marker.IsPulseActive);
    }
    [TestMethod]
    public void RibbonPlacementFollowsFlowAndThemeReplacementKeepsContent()
    {
        using var scene = new DrawingScene(); using var theme = AntDesignStyles.Attach(scene);
        using var content = new DrawingPanel { Width = 200, Height = 80 };
        using var ribbon = new DrawingBadgeRibbon { Text = "Ribbon", Content = content }; scene.Children.Add(ribbon);
        ribbon.Measure(800, 600); ribbon.Arrange(new Rect(0, 0, 200, 80));
        var part = ribbon.TemplateNameScope!.Get<AntDesignBadgeIndicator>("PART_Ribbon");
        Assert.AreEqual(208d, part.LayoutRect.Right); Assert.AreEqual(8d, part.LayoutRect.Y);
        ribbon.Placement = BadgeRibbonPlacement.Start; ribbon.UpdateLayout(); Assert.AreEqual(-8d, part.LayoutRect.X);
        ribbon.FlowDirection = DrawingFlowDirection.RightToLeft; ribbon.UpdateLayout(); Assert.AreEqual(208d, part.LayoutRect.Right);
        ribbon.Theme = null; Assert.IsTrue(part.IsDisposed); Assert.IsFalse(content.IsDisposed); Assert.IsNull(content.VisualParent);
    }
    [TestMethod]
    public void RibbonFoldIsPaintedOutsideTheIndicator()
    {
        using var scene = new DrawingScene { Background = Brushes.White };
        using var theme = AntDesignStyles.Attach(scene);
        using var ribbon = new DrawingBadgeRibbon { Width = 200, Height = 80, Text = "Ribbon", Margin = new Thickness(24), Background = Brushes.Blue,
            Content = new DrawingPanel { Width = 200, Height = 80 } };
        scene.Children.Add(ribbon);
        var image = scene.RenderToImage(TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(300, 150)));
        var part = ribbon.TemplateNameScope!.Get<AntDesignBadgeIndicator>("PART_Ribbon");
        var x = part.LayoutRect.Width - 2; var y = part.LayoutRect.Height + 2;
        for (IDrawingElement? node = part; node is not null; node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
        var pixel = ((int)y * image.PixelWidth + (int)x) * 4; var pixels = image.CopyRgba32Pixels();
        Assert.AreEqual(0, pixels[pixel]); Assert.AreEqual(0, pixels[pixel + 1]); Assert.AreEqual(191, pixels[pixel + 2], 2, "The folded ribbon corner must paint below the indicator.");
    }
    [TestMethod]
    [DataRow(BadgeRibbonPlacement.Start, DrawingFlowDirection.LeftToRight)]
    [DataRow(BadgeRibbonPlacement.End, DrawingFlowDirection.LeftToRight)]
    [DataRow(BadgeRibbonPlacement.Start, DrawingFlowDirection.RightToLeft)]
    [DataRow(BadgeRibbonPlacement.End, DrawingFlowDirection.RightToLeft)]
    public void RibbonFoldJoinsASquareBodyCornerAndPreservesOtherCorners(BadgeRibbonPlacement placement, DrawingFlowDirection flow)
    {
        using var scene = new DrawingScene { Background = Brushes.White };
        using var theme = AntDesignStyles.Attach(scene);
        var radius = new CornerRadius(6, 7, 8, 9);
        using var ribbon = new DrawingBadgeRibbon { Width = 200, Height = 80, Margin = new Thickness(24),
            Text = "Ribbon", Background = Brushes.Blue, CornerRadius = radius, Placement = placement, FlowDirection = flow,
            Content = new DrawingPanel { Width = 200, Height = 80 } };
        scene.Children.Add(ribbon);
        var image = scene.RenderToImage(TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(300, 150), 4, 4));
        var part = ribbon.TemplateNameScope!.Get<AntDesignBadgeIndicator>("PART_Ribbon");
        Assert.AreEqual(radius, ribbon.CornerRadius); Assert.AreEqual(radius, part.CornerRadius, "Paint geometry must not overwrite template-bound corners.");
        var left = (placement == BadgeRibbonPlacement.Start) != (flow == DrawingFlowDirection.RightToLeft);
        var pixels = image.CopyRgba32Pixels();
        void Pixel(double localX, double localY, bool blue)
        {
            for (IDrawingElement? node = part; node is not null; node = node.VisualParent) { localX += node.LayoutRect.X; localY += node.LayoutRect.Y; }
            var index = ((int)(localY * 4) * image.PixelWidth + (int)(localX * 4)) * 4;
            Assert.AreEqual(blue ? 0 : 255, pixels[index], 2, "Only the lower corner adjoining the fold should be square.");
            Assert.AreEqual(blue ? 0 : 255, pixels[index + 1], 2);
            Assert.AreEqual(255, pixels[index + 2], 2);
        }
        Pixel(left ? .5 : part.LayoutRect.Width - .5, part.LayoutRect.Height - .5, true);
        Pixel(left ? part.LayoutRect.Width - .5 : .5, part.LayoutRect.Height - .5, false);
        Pixel(.5, .5, false); Pixel(part.LayoutRect.Width - .5, .5, false);
        var folder = Path.Combine(AppContext.BaseDirectory, "validation", "badge"); Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, $"ribbon-seam-{placement}-{flow}.png"), image.EncodePng());
    }
    [TestMethod]
    public void GalleryRendersLightAndDarkAndReportsNormalViewportPerformance()
    {
        using var scene = new DrawingScene { IsReducedMotionPreferred = true };
        using var theme = AntDesignStyles.Attach(scene);
        scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");
        using var page = new RenderSampleBadges { Width = 1000, Margin = new Thickness(24) }; scene.Children.Add(page);
        var backend = TestSnapshots.Create(); var options = new DrawingSnapshotOptions(new Size(1100, 1000));
        var folder = Path.Combine(AppContext.BaseDirectory, "validation", "badge"); Directory.CreateDirectory(folder);
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            scene.RequestedThemeVariant = variant;
            scene.RenderToImage(backend, options);
            var image = scene.RenderToImage(backend, options);
            var pixels = image.CopyRgba32Pixels();
            var firstBadge = page.Children.OfType<DrawingWrapPanel>().First().Children.OfType<DrawingBadge>().First();
            var indicator = Marker(firstBadge); var x = indicator.LayoutRect.Width / 2; var y = 2d;
            for (IDrawingElement? node = indicator; node is not null; node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
            var color = ((SolidColorBrush)firstBadge.Background!).Color;
            var pixel = ((int)y * image.PixelWidth + (int)x) * 4;
            Assert.AreEqual(color.R, pixels[pixel], 2, "The top half of overlay badges must not be clipped by sample containers.");
            Assert.AreEqual(color.G, pixels[pixel + 1], 2);
            File.WriteAllBytes(Path.Combine(folder, $"badge-{variant}.png"), image.EncodePng());
        }
        // Full gallery, 1100x1000 logical pixels; excludes PNG encoding and cold-start work.
        scene.RenderToImage(backend, options);
        var memory = GC.GetTotalAllocatedBytes(true); var stopwatch = Stopwatch.StartNew();
        for (var i = 0; i < 10; i++) scene.RenderToImage(backend, options);
        stopwatch.Stop();
        Console.WriteLine($"Badge gallery raster capture (layout + paint + readback), 1100x1000: {stopwatch.Elapsed.TotalMilliseconds / 10:F2} ms/frame; allocated {(GC.GetTotalAllocatedBytes(false) - memory) / 10} bytes/frame. Includes snapshot allocation/readback; not a native/GPU acceptance test.");
        var inputRow = page.Children.OfType<DrawingWrapPanel>().Single(row => row.Children.OfType<DrawingButton>().Any(button => Equals(button.Content, "+1")));
        var increment = inputRow.Children.OfType<DrawingButton>().Single(button => Equals(button.Content, "+1"));
        var counter = inputRow.Children.OfType<DrawingBadge>().First();
        var retainedMarker = Marker(counter);
        stopwatch.Restart(); for (var i = 0; i < 100; i++) increment.OnClick(); stopwatch.Stop();
        Console.WriteLine($"Input microbenchmark (OnClick + counter notification, excludes OS input/paint): {stopwatch.Elapsed.TotalMilliseconds / 100:F3} ms/update.");
        scene.Arrange(new Rect(0, 0, 1100, 1000));
        stopwatch.Restart(); for (var i = 0; i < 100; i++) { counter.Count = i; scene.UpdateLayout(); } stopwatch.Stop();
        Console.WriteLine($"Full-gallery relayout microbenchmark at 1100x1000: {stopwatch.Elapsed.TotalMilliseconds / 100:F3} ms/update.");
        Assert.AreSame(retainedMarker, Marker(counter), "Count changes must retain template parts.");
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            var surface = new TestSurface(drawing); var renderer = scene.CreateRenderer();
            renderer.Attach(surface); renderer.Resize(surface.Info);
            try
            {
                for (var i = 0; i < 3; i++) { scene.InvalidateVisual(); renderer.Render(new(i, TimeSpan.Zero, TimeSpan.Zero)); }
                memory = GC.GetTotalAllocatedBytes(true); stopwatch.Restart();
                for (var i = 0; i < 20; i++) { scene.InvalidateVisual(); renderer.Render(new(i + 3, TimeSpan.Zero, TimeSpan.Zero)); }
                stopwatch.Stop();
                Console.WriteLine($"Retained raster full-gallery repaint (no snapshot/readback), 1100x1000: {stopwatch.Elapsed.TotalMilliseconds / 20:F2} ms/frame; allocated {(GC.GetTotalAllocatedBytes(false) - memory) / 20} bytes/frame.");
            }
            finally { renderer.Detach(); }
        });

    }
    private sealed class TestSurface(IDrawingContext drawing) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(1100, 1000), 1100, 1000, 1, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Session(drawing);
        private sealed class Session(IDrawingContext context) : IDrawingSession
        { public IDrawingContext Context => context; public void Dispose() { } }
    }
}
