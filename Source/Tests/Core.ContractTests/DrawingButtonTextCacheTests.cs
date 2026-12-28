using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingButtonTextCacheTests
{
    [TestMethod]
    public void UnstyledControlsDoNotPaintUntilATemplateIsInstalled()
    {
        using var button = new DrawingButton { Content = "text", Background = Brushes.Red,
            Foreground = Brushes.Blue, Width = 120, Height = 36 };
        using var box = new DrawingTextBox { Text = "text", Background = Brushes.Red,
            Foreground = Brushes.Blue, Width = 120, Height = 36 };
        button.Arrange(new Rect(0, 0, 120, 36));
        box.Arrange(new Rect(0, 0, 120, 36));
        var surface = new Surface();
        button.Draw(surface);
        box.Draw(surface);
        Assert.AreEqual(0, surface.Layouts.Count);
        Assert.AreEqual(0, surface.FillColors.Count);
        Assert.AreEqual(0, surface.StrokeColors.Count);
        button.Template = LegacyTemplate();
        Paint(button, surface);
        Assert.AreEqual(1, surface.Layouts.Count);
    }

    [TestMethod]
    public void MovingButtonToAnotherSurfaceRebuildsBackendOwnedLayout()
    {
        using var first = new DrawingScene(); using var second = new DrawingScene(); using var button = Button();
        var a = new Surface(); var b = new Surface(); first.Children.Add(button);
        using var ca = new RenderSurfaceController(a) { Renderer = first.CreateRenderer() };
        using var cb = new RenderSurfaceController(b) { Renderer = second.CreateRenderer() };
        a.Paint(); first.Children.Remove(button);
        Assert.AreEqual(1, a.Layouts.Single().Disposals);
        second.Children.Add(button); cb.InvalidateVisual(); b.Paint();
        Assert.IsNull(cb.LastError); Assert.AreEqual(1, b.Layouts.Count);
        Assert.AreNotSame(a.Layouts[0], b.Layouts[0]);
        cb.Dispose(); Assert.AreEqual(1, b.Layouts[0].Disposals);
    }

    private static DrawingButton Button()
    {
        var button = new DrawingButton { Content = "text", Width = 120, Height = 36,
            Template = LegacyTemplate() };
        button.Arrange(new Rect(0, 0, 120, 36)); return button;
    }


    // These tests exercise the optional direct-text presenter, not a particular theme's visual tree.
    private static DrawingControlTemplate LegacyTemplate() => new(_ => new DrawingButtonPresenter { RecognizesAccessKey = false }, context =>
    {
        var presenter = (DrawingButtonPresenter)context.Root;
        context.Bind(presenter, DrawingElement.BackgroundProperty, DrawingElement.BackgroundProperty);
        context.Bind(presenter, DrawingElement.BorderBrushProperty, DrawingElement.BorderBrushProperty);
        context.Bind(presenter, DrawingElement.BorderThicknessProperty, DrawingElement.BorderThicknessProperty);
        context.Bind(presenter, DrawingElement.CornerRadiusProperty, DrawingElement.CornerRadiusProperty);
        context.Bind(presenter, DrawingContentPresenter.PaddingProperty, DrawingContentControl.PaddingProperty);
    });

    [TestMethod]
    public void AntDesignThreeSlotTemplateRendersTextAndInheritsUnifiedFont()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton { Content = "中文 / caption", Width = 200, FontSize = 18,
            FontFamily = FontFamily.Installed("Example Sans") };
        scene.Children.Add(button);
        using var styles = AntDesignStyles.Attach(scene);
        // DrawingScene is an absolute-layout surface, not an arranging panel.
        button.Arrange(new Rect(0, 0, 200, 36));
        var surface = new Surface();
        using var controller = new RenderSurfaceController(surface) { Renderer = scene.CreateRenderer() };
        surface.Paint(); controller.InvalidateVisual(); surface.Paint();
        controller.InvalidateVisual(); surface.Paint();
        Assert.IsNull(controller.LastError);
        Assert.IsTrue(surface.Layouts.Any(layout => layout.Request.Text == "中文 / caption" &&
            layout.Request.Style.FontFamily == "Example Sans" && layout.Request.Style.FontSize == 18));
        Assert.IsTrue(surface.TextColors.Count > 0);
        var caption = button.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        var text = (DrawingTextBlock)caption.PresentedContent!;
        Assert.IsTrue(text.LayoutRect.Width > 0);
        button.Content = "next"; controller.InvalidateVisual(); surface.Paint();
        Assert.AreSame(text, caption.PresentedContent, "Scalar text changes retain the presenter node and its measured layout lifecycle.");
        Assert.IsFalse(text.IsDisposed);
        Assert.AreEqual("next", text.Text);
        Assert.IsTrue(surface.Layouts.Any(layout => layout.Request.Text == "next"));
    }

    private static void Paint(DrawingButton button, Surface surface)
        => button.TemplateRoot!.Draw(surface);

    [TestMethod]
    public void AutoSizedButtonKeepsIntrinsicMetricsAndCachesBoundedOverflowText()
    {
        using var button = new DrawingButton { Content = "text", Foreground = Brushes.Blue, Height = 36,
            HorizontalContentAlignment = HorizontalAlignment.Right, Template = LegacyTemplate() };
        button.Arrange(new Rect(0, 0, 16, 36));
        var surface = new Surface(); Paint(button, surface); Paint(button, surface);
        Assert.AreEqual(2, surface.Layouts.Count);
        Assert.AreEqual(double.PositiveInfinity, surface.Layouts[0].Request.Constraint.Width);
        Assert.AreEqual(4d, surface.Layouts[1].Request.Constraint.Width);
        Assert.AreEqual(TextLayoutAlignment.End, surface.Layouts[1].Request.Alignment);
        Assert.AreEqual(new Rect(6, 4, 4, 28), surface.Clips.Last());
        button.ReleaseDrawingResources();
        Assert.IsTrue(surface.Layouts.All(layout => layout.Disposals == 1));
    }

    [TestMethod]
    public void StableRequestsReuseLayoutAndContentOrSizeChangesReplaceIt()
    {
        using var button = Button(); var surface = new Surface();
        Paint(button, surface); Paint(button, surface);
        Assert.AreEqual(1, surface.Layouts.Count);
        button.Foreground = Colors.Red; button.IsEnabled = false; Paint(button, surface);
        Assert.AreEqual(1, surface.Layouts.Count);
        button.Content = "new text"; Paint(button, surface);
        Assert.AreEqual(2, surface.Layouts.Count); Assert.AreEqual(1, surface.Layouts[0].Disposals);
        button.Width = 200; button.Arrange(new Rect(0, 0, 200, 36)); Paint(button, surface);
        Assert.AreEqual(3, surface.Layouts.Count); Assert.AreEqual(1, surface.Layouts[1].Disposals);
        button.ReleaseDrawingResources(); button.ReleaseDrawingResources(); button.Dispose();
        Assert.IsTrue(surface.Layouts.All(layout => layout.Disposals == 1));
    }

    [TestMethod]
    public void FontChangesReplaceLayoutAndUnstyledButtonHasNoPaintColors()
    {
        using var button = Button();
        Assert.IsNull(button.Background);
        Assert.IsNull(button.Foreground);
        Assert.IsNull(button.FocusIndicatorBrush);
        var surface = new Surface();
        Paint(button, surface);
        button.FontFamily = FontFamily.Installed("Example Sans");
        button.FontSize = 18;
        Paint(button, surface);
        Assert.AreEqual(2, surface.Layouts.Count);
        Assert.AreEqual(1, surface.Layouts[0].Disposals);
        Assert.AreEqual("Example Sans", surface.Layouts[1].Request.Style.FontFamily);
        Assert.AreEqual(18d, surface.Layouts[1].Request.Style.FontSize);
    }

    [TestMethod]
    public void ParentFontChangeInvalidatesChildTextLayout()
    {
        using var panel = new DrawingPanel();
        using var button = Button();
        panel.Children.Add(button);
        var surface = new Surface();
        Paint(button, surface);
        panel.FontFamily = FontFamily.Installed("Example Sans");
        Paint(button, surface);
        Assert.AreEqual(2, surface.Layouts.Count);
        Assert.AreEqual("Example Sans", surface.Layouts[1].Request.Style.FontFamily);
    }

    [TestMethod]
    public void ComplexAppearanceBrushesUseStableFallbackOnColorOnlyBackend()
    {
        using var button = Button();
        var gradient = new LinearGradientBrush(Colors.Red, Colors.Blue);
        button.Background = gradient;
        button.BorderBrush = gradient;
        button.BorderThickness = 1;
        button.Foreground = gradient;
        var surface = new Surface();
        Paint(button, surface);
        CollectionAssert.Contains(surface.FillColors, Colors.Red);
        // Complex brush strokes are painted as filled masks. Isolate the border
        // from the background so its color fallback is checked independently.
        surface.FillColors.Clear(); button.Background = null;
        Paint(button, surface);
        CollectionAssert.Contains(surface.FillColors, Colors.Red);
        CollectionAssert.Contains(surface.TextColors, Colors.Red);

        var image = DrawingImage.FromRgba32(1, 1, new byte[] { 12, 34, 56, 255 });
        button.Background = new DrawingImageBrush(image);
        button.Foreground = new DrawingImageBrush(image);
        Paint(button, surface);
        var expected = Color.FromArgb(255, 12, 34, 56);
        CollectionAssert.Contains(surface.FillColors, expected);
        CollectionAssert.Contains(surface.TextColors, expected);
    }

    [TestMethod]
    public void ImageAndGradientFillsUseBackendCapabilities()
    {
        using var button = Button();
        var gradient = new LinearGradientBrush(Colors.Red, Colors.Blue);
        var surface = new BrushSurface();
        button.Background = gradient;
        button.FocusIndicatorBrush = gradient;
        button.OnGotFocus(EventArgs.Empty);
        Paint(button, surface);
        Assert.AreEqual(2, surface.GradientFills);

        button.CornerRadius = new CornerRadius(4);
        button.Background = new DrawingImageBrush(DrawingImage.FromRgba32(1, 1,
            new byte[] { 12, 34, 56, 255 }));
        Paint(button, surface);
        Assert.AreEqual(1, surface.ImagePathFills);
    }

    [TestMethod]
    public void FailedReplacementKeepsOldLayoutUntilRetrySucceeds()
    {
        using var button = Button(); var surface = new Surface(); Paint(button, surface);
        button.Content = "replacement"; surface.FailCreation = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => Paint(button, surface));
        Assert.IsFalse(surface.Layouts[0].IsDisposed);
        surface.FailCreation = false; Paint(button, surface);
        Assert.AreEqual(2, surface.Layouts.Count); Assert.AreEqual(1, surface.Layouts[0].Disposals);
        button.Dispose(); Assert.AreEqual(1, surface.Layouts[1].Disposals);
    }

    [TestMethod]
    public void SurfaceGenerationAndReattachmentNeverReuseStaleTextLayouts()
    {
        using var scene = new DrawingScene(); using var button = Button(); scene.Children.Add(button);
        var surface = new Surface();
        using var controller = new RenderSurfaceController(surface) { Renderer = scene.CreateRenderer() };
        surface.Paint(); Assert.AreEqual(1, surface.Layouts.Count);
        surface.Visible = false; surface.Change();
        Assert.IsFalse(surface.Layouts[0].IsDisposed);
        surface.Visible = true; surface.Change(); surface.Paint(); Assert.AreEqual(1, surface.Layouts.Count);
        surface.Generation++; surface.Change();
        Assert.AreEqual(1, surface.Layouts[0].Disposals);
        surface.Paint(); Assert.AreEqual(2, surface.Layouts.Count);
        controller.Renderer = null; Assert.AreEqual(1, surface.Layouts[1].Disposals);
        controller.Renderer = scene.CreateRenderer(); surface.Paint(); Assert.AreEqual(3, surface.Layouts.Count);
        scene.Children.Remove(button); Assert.AreEqual(1, surface.Layouts[2].Disposals);
        scene.Children.Add(button); controller.InvalidateVisual(); surface.Paint();
        Assert.AreEqual(4, surface.Layouts.Count);
        controller.Dispose(); Assert.IsTrue(surface.Layouts.All(layout => layout.Disposals == 1));
        Assert.IsNull(controller.LastError);
        Assert.IsTrue(surface.SessionEnds >= 5);
    }

    private sealed class Layout(Surface owner, long generation, TextLayoutRequest request)
        : TextLayout(request, new TextLayoutMetrics(new Size(10, 10), Array.Empty<TextLineMetrics>()))
    {
        public readonly Surface Owner = owner;
        public readonly long Generation = generation;
        public int Disposals;
        protected override void DisposeCore() => Disposals++;
    }

    // Deterministic backend rejects stale/foreign resources just like native text backends.
    private class Surface : IRenderSurfaceHost, IRenderSurface, IDrawingSurfaceFeature, ITextLayoutContext, IPlatformView
    {
        public List<Layout> Layouts = new();
        public List<Color> FillColors = new(), StrokeColors = new(), TextColors = new();
        public List<Rect> Clips = new();
        public bool Visible = true, FailCreation;
        public long Generation = 1;
        public int SessionEnds;
        IRenderSurface IRenderSurfaceHost.Surface => this;
        public IPlatformView PlatformView => this;
        public bool IsVisible => Visible;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => new(new Size(300, 100), 300, 100, 1, Generation);
        public event EventHandler? StateChanged;
        public event EventHandler? Frame;
        public void Change() => StateChanged?.Invoke(this, EventArgs.Empty);
        public void Paint() => Frame?.Invoke(this, EventArgs.Empty);
        public void SetFrame(Rect bounds) { }
        public void RequestFrame() { }
        public void CancelFrame() { }
        public void Dispose() { }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Session(this);
        public TextLayout CreateTextLayout(TextLayoutRequest request)
        {
            if (FailCreation) throw new InvalidOperationException("injected layout creation failure");
            var layout = new Layout(this, Generation, request); Layouts.Add(layout); return layout;
        }
        public void DrawTextLayout(TextLayout layout, Point origin, Color color)
        {
            if (layout is not Layout owned || owned.Owner != this || owned.Generation != Generation || owned.IsDisposed)
                throw new InvalidOperationException("stale/foreign/disposed layout");
            TextColors.Add(color);
        }
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) => Clips.Add(bounds);
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) => FillColors.Add(color);
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => StrokeColors.Add(color);
        public void FillRectangle(Rect bounds, Color color) => FillColors.Add(color);
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        public nint Handle => 0;
        public object? View => null;
        public bool IsDisposed => false;
        private sealed class State : IDrawingState { public void Dispose() { } }
        private sealed class Session(Surface surface) : IDrawingSession
        {
            private bool _disposed;
            public IDrawingContext Context => surface;
            public void Dispose() { if (_disposed) return; _disposed = true; surface.SessionEnds++; }
        }
    }

    private sealed class BrushSurface : Surface, IBrushDrawingContext, IImageBrushDrawingContext
    {
        public int GradientFills, ImagePathFills;
        public void FillRectangle(Rect bounds, Brush brush) => GradientFills++;
        public void FillPath(DrawingPath path, Rect brushBounds, Brush brush,
            DrawingFillRule fillRule = DrawingFillRule.NonZero) => GradientFills++;
        public void FillRectangle(Rect bounds, DrawingImageBrush brush) { }
        public void FillPath(DrawingPath path, Rect brushBounds, DrawingImageBrush brush,
            DrawingFillRule fillRule = DrawingFillRule.NonZero) => ImagePathFills++;
    }
}
