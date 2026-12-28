using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingOverlayPopupPlacementTests
{
    private static readonly Size DesktopViewport = new(1440, 960);

    [TestMethod]
    public void AutoAxesFitTheContentAndExplicitAxesStayCentered()
    {
        using var scene = CreateScene(out var anchor);
        using var styles = AntDesignStyles.Attach(scene);
        using var body = new DrawingBorder { Width = 240, Height = 60 };
        using var popup = new DrawingOverlayPopup { Content = body };
        Assert.IsTrue(popup.Show(anchor));
        var natural = popup.LayoutRect;
        Assert.IsTrue(natural.Width >= 240 && natural.Width < 520, natural.ToString());
        Assert.IsTrue(natural.Height >= 60 && natural.Height < 240, natural.ToString());
        AssertCentered(natural, DesktopViewport);

        popup.Width = 520;
        Arrange(scene, DesktopViewport);
        Assert.AreEqual(new Rect(460, natural.Y, 520, natural.Height), popup.LayoutRect);
        popup.Width = double.NaN;
        popup.Height = 240;
        Arrange(scene, DesktopViewport);
        Assert.AreEqual(new Rect(natural.X, 360, natural.Width, 240), popup.LayoutRect);

        popup.Width = 520;
        Arrange(scene, DesktopViewport);
        Assert.AreEqual(new Rect(460, 360, 520, 240), popup.LayoutRect);
        popup.Width = 0;
        Arrange(scene, DesktopViewport);
        Assert.AreEqual(new Rect(720, 360, 0, 240), popup.LayoutRect);
        popup.Width = 2000;
        Arrange(scene, DesktopViewport);
        Assert.AreEqual(new Rect(0, 360, 1440, 240), popup.LayoutRect);
    }

    [TestMethod]
    public void MinimumAndMaximumAreLimitsAndMaximaDoNotStretchShortContent()
    {
        using var scene = CreateScene(out var anchor);
        using var styles = AntDesignStyles.Attach(scene);
        using var body = new DrawingBorder { Width = 120, Height = 60 };
        using var popup = new DrawingOverlayPopup { Content = body };
        Assert.IsTrue(popup.Show(anchor));
        var natural = popup.LayoutRect;

        popup.MaxWidth = 210;
        popup.MaxHeight = 200;
        Arrange(scene, DesktopViewport);
        Assert.AreEqual(natural, popup.LayoutRect);

        body.Width = 500;
        body.Height = 480;
        Arrange(scene, DesktopViewport);
        Assert.AreEqual(new Rect(615, 380, 210, 200), popup.LayoutRect);
        Assert.IsTrue(FindScrollViewer(popup)!.ScrollableExtent > 0);

        body.Width = 120;
        body.Height = 60;
        popup.MaxWidth = double.PositiveInfinity;
        popup.MaxHeight = double.PositiveInfinity;
        popup.MinWidth = 360;
        popup.MinHeight = 210;
        Arrange(scene, DesktopViewport);
        Assert.AreEqual(new Rect(540, 375, 360, 210), popup.LayoutRect);
    }

    [TestMethod]
    public void ViewportLimitReflowsContentAndOverflowScrollsAfterResize()
    {
        using var scene = CreateScene(out var anchor);
        using var styles = AntDesignStyles.Attach(scene);
        using var body = new WrappingContent();
        using var popup = new DrawingOverlayPopup { Content = body };
        Assert.IsTrue(popup.Show(anchor));
        var naturalHeight = popup.LayoutRect.Height;
        var roomy = new Size(360, 300);
        Arrange(scene, roomy);
        Assert.AreEqual(328d, popup.LayoutRect.Width);
        Assert.AreEqual(16d, popup.LayoutRect.X);
        Assert.IsTrue(popup.LayoutRect.Height > naturalHeight, popup.LayoutRect.ToString());
        AssertCentered(popup.LayoutRect, roomy);
        var scroll = FindScrollViewer(popup);
        Assert.IsNotNull(scroll);
        Assert.AreEqual(0d, scroll.ScrollableExtent);

        Arrange(scene, new Size(216, 112));
        Assert.AreEqual(new Rect(16, 16, 184, 80), popup.LayoutRect);
        Assert.IsTrue(scroll.ScrollableExtent > 0);
        scroll.ScrollTo(scroll.ScrollableExtent);
        Assert.AreEqual(scroll.ScrollableExtent, scroll.VerticalOffset);
        Arrange(scene, roomy);
        Assert.AreEqual(0d, scroll.ScrollableExtent);
        Assert.AreEqual(0d, scroll.VerticalOffset);
    }

    [TestMethod]
    public void StarGridContentCombinesWithOverlayMarginsWrappingAndScrolling()
    {
        using var scene = CreateScene(out var anchor);
        using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingGrid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) });
        grid.Children.Add(new WrappingContent());
        using var popup = new DrawingOverlayPopup { Content = grid };
        Assert.IsTrue(popup.Show(anchor));
        var naturalHeight = popup.LayoutRect.Height;
        Arrange(scene, new Size(360, 300));
        Assert.AreEqual(328d, popup.LayoutRect.Width);
        Assert.IsGreaterThan(naturalHeight, popup.LayoutRect.Height);
        Arrange(scene, new Size(216, 112));
        Assert.AreEqual(new Rect(16, 16, 184, 80), popup.LayoutRect);
        var scroll = FindScrollViewer(popup);
        Assert.IsNotNull(scroll);
        Assert.IsGreaterThan(0d, scroll.ScrollableExtent);
    }

    [TestMethod]
    public void RelativeExplicitWidthStillUsesTheViewportWhileHeightFitsContent()
    {
        using var scene = CreateScene(out var anchor);
        using var styles = AntDesignStyles.Attach(scene);
        using var body = new DrawingBorder { Width = 120, Height = 60 };
        using var popup = new DrawingOverlayPopup { Content = body, WidthLength = new DrawingLength(0.5, isPercentage: true) };
        Assert.IsTrue(popup.Show(anchor));
        Assert.AreEqual(720d, popup.LayoutRect.Width);
        var height = popup.LayoutRect.Height;
        Assert.IsTrue(height >= 60 && height < 240);
        Arrange(scene, new Size(800, 500));
        Assert.AreEqual(new Rect(200, (500 - height) / 2, 400, height), popup.LayoutRect);
    }

    [TestMethod]
    public void SpecializedOverlaysKeepTheirOwnPlacement()
    {
        using var scene = CreateScene(out var anchor);
        using var styles = AntDesignStyles.Attach(scene);
        using var drawer = new DrawingDrawer { Extent = 240 };
        using var preview = new DrawingImagePreview
        {
            SourceLoader = new ImageLoader(),
            ItemsSource = new[] { new DrawingImagePreviewItem(ImageSource.FromBytes(new byte[] { 1 })) }
        };
        using var messageBody = new DrawingBorder { Width = 240, Height = 60 };
        using var notificationBody = new DrawingBorder { Width = 240, Height = 60 };
        using var message = new DrawingMessage { Content = messageBody, Duration = TimeSpan.Zero };
        using var notification = new DrawingNotification { Content = notificationBody, Duration = TimeSpan.Zero };
        using var box = new DrawingOverlayMessageBox { Width = 520, Height = 240, Content = "message box" };

        OpenAt(drawer, new Rect(1200, 0, 240, 960));
        OpenAt(preview, new Rect(0, 0, 1440, 960));
        Assert.IsTrue(message.Show(anchor));
        var messageBounds = message.LayoutRect;
        Assert.AreEqual(message.Top, messageBounds.Y);
        Assert.AreEqual((DesktopViewport.Width - messageBounds.Width) / 2, messageBounds.X);
        Assert.IsTrue(messageBounds.Width >= 240 && messageBounds.Width < 384);
        Assert.IsTrue(messageBounds.Height >= 60 && messageBounds.Height < 240);
        message.Close(false);
        Assert.IsTrue(notification.Show(anchor));
        var notificationBounds = notification.LayoutRect;
        Assert.AreEqual(384d, notificationBounds.Width);
        Assert.AreEqual(notification.ViewportMargin, notificationBounds.Y);
        Assert.AreEqual(DesktopViewport.Width - notification.ViewportMargin, notificationBounds.Right);
        Assert.IsTrue(notificationBounds.Height >= 60 && notificationBounds.Height < 240);
        notification.Close(false);
        OpenAt(box, new Rect(460, 100, 520, 240));
        box.IsCentered = true;
        OpenAt(box, new Rect(460, 360, 520, 240));

        using var spin = new DrawingSpin { IsFullscreen = true };
        scene.Children.Add(spin);
        spin.Measure(1440, 960);
        spin.Arrange(new Rect(0, 0, 1440, 960));
        Arrange(scene, DesktopViewport);
        var hit = scene.FocusedElement ?? scene.HitTest(new Point(720, 480));
        while (hit is not DrawingOverlayPopup && hit is not null) hit = hit.VisualParent;
        Assert.IsNotNull(hit);
        Assert.AreEqual(new Rect(0, 0, 1440, 960), hit.LayoutRect);

        void OpenAt(DrawingOverlayPopup overlay, Rect bounds)
        {
            Assert.IsTrue(overlay.Show(anchor));
            Assert.AreEqual(bounds, overlay.LayoutRect);
            overlay.Close(false);
        }
    }

    private static DrawingScene CreateScene(out DrawingButton anchor)
    {
        var scene = new DrawingScene { AnimationsEnabled = false };
        anchor = new DrawingButton();
        scene.Children.Add(anchor);
        Arrange(scene, DesktopViewport);
        scene.OnLoaded();
        return scene;
    }

    private static void Arrange(DrawingScene scene, Size viewport)
    {
        scene.Arrange(new Rect(viewport));
        scene.HitTest(new Point(1, 1));
    }

    private static void AssertCentered(Rect bounds, Size viewport)
    {
        Assert.AreEqual((viewport.Width - bounds.Width) / 2, bounds.X);
        Assert.AreEqual((viewport.Height - bounds.Height) / 2, bounds.Y);
    }

    private static DrawingScrollViewer? FindScrollViewer(IDrawingElement element)
    {
        if (element is DrawingScrollViewer scroll) return scroll;
        if (element is IDrawingContainer container)
            foreach (var child in container.Children)
                if (FindScrollViewer(child) is { } found) return found;
        return null;
    }

    private sealed class WrappingContent : DrawingElement
    {
        protected override Size MeasureOverride(Size constraint)
        {
            var width = Math.Min(constraint.Width, 480);
            return new Size(width, 36 * Math.Ceiling(480 / Math.Max(1, width)));
        }
    }

    private sealed class ImageLoader : IDrawingImageSourceLoader
    {
        public DrawingImage Load(ImageSource source) => DrawingImage.FromRgba32(2, 2, new byte[16]);
    }
}
