using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Headless;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public sealed class OverlayShadowTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ShadowExtendsPastEveryEdgeWithoutExpandingTheHitTarget(bool message)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        var background = new DrawingBorder { Background = Brushes.White };
        scene.Content = background;
        using var host = new HeadlessSceneHost(scene, new Size(640, 360));
        using DrawingOverlayPopup card = message
            ? new DrawingMessage { Content = "Saved", Duration = TimeSpan.Zero, Top = 60 }
            : new DrawingNotification { Content = "Saved", Title = "Notification", Duration = TimeSpan.Zero, ViewportMargin = 60 };
        Assert.IsTrue(card.Show(background));
        host.RunFrame();
        var image = host.CaptureFrame(TestSnapshots.Create());
        var pixels = image.CopyRgba32Pixels();
        var rect = card.LayoutRect;
        var left = (int)Math.Floor(rect.X);
        var top = (int)Math.Floor(rect.Y);
        var right = (int)Math.Ceiling(rect.Right);
        var bottom = (int)Math.Ceiling(rect.Bottom);
        int Gray(int x, int y) => pixels[(y * image.PixelWidth + x) * 4];
        foreach (var dx in new[] { -1, 0, 1 })
        foreach (var dy in new[] { -1, 0, 1 })
        {
            if (dx == 0 && dy == 0) continue;
            var x = dx < 0 ? left - 1 : dx > 0 ? right : (left + right) / 2;
            var y = dy < 0 ? top - 1 : dy > 0 ? bottom : (top + bottom) / 2;
            var near = Gray(x, y);
            var next = Gray(x + dx, y + dy);
            Assert.IsTrue(near is > 0 and < 255 && next >= near && next < 255,
                $"Shadow at ({x},{y}): {near}, {next}");
            Assert.AreSame(background, scene.HitTest(new Point(x + .5, y + .5)));
        }
        card.Close(false);
        host.RunFrame();
        Assert.IsFalse(card.IsOpen);
    }

    [TestMethod]
    public void PickerPopupDoesNotClipItsOverlayBorder()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        var picker = new DrawingDatePicker { Width = 200 };
        scene.Content = picker;
        using var host = new HeadlessSceneHost(scene, new Size(800, 600));
        picker.IsDropDownOpen = true;
        host.RunFrame();
        var popup = picker.DropDownPopup;
        Assert.IsTrue(popup.IsOpen);
        Assert.IsInstanceOfType<AntDesignOverlayBorder>(popup.TemplateRoot);
        Assert.IsFalse(popup.ClipToBounds);
    }

    [TestMethod]
    public void RefreshVisualizerAllowsThemedShadowOutsideItsCircle()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        var visualizer = new DrawingRefreshVisualizer { Opacity = 1, Width = 36, Height = 36 };
        var canvas = new DrawingCanvas { Background = Brushes.White };
        DrawingCanvas.SetLeft(visualizer, 40);
        DrawingCanvas.SetTop(visualizer, 40);
        canvas.Children.Add(visualizer);
        scene.Content = canvas;
        using var host = new HeadlessSceneHost(scene, new Size(120, 120));
        var border = (DrawingBorder)visualizer.TemplateRoot!;
        border.BoxShadow = new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 0, 0, 4, Colors.Red));
        host.RunFrame();
        var pixels = host.CaptureFrame(TestSnapshots.Create()).CopyRgba32Pixels();
        var i = (58 * 120 + 38) * 4;
        Assert.IsTrue(pixels[i] > pixels[i + 1], "The configured red shadow should extend past the left edge.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FirstVisibleFrameHasOnlyLightShadowOutsideMovingCard(bool message)
    {
        using var scene = new DrawingScene();
        using var theme = AntDesignStyles.Attach(scene);
        var background = new DrawingBorder { Background = Brushes.White };
        scene.Content = background;
        using var host = new HeadlessSceneHost(scene, new Size(640, 360));
        using DrawingOverlayPopup card = message
            ? new DrawingMessage { Content = "Saved", Duration = TimeSpan.Zero, Top = 60 }
            : new DrawingNotification { Content = "Saved", Title = "Notification", Duration = TimeSpan.Zero, ViewportMargin = 60 };
        Assert.IsTrue(card.Show(background));
        host.RunFrame();
        var stack = (AntDesignNotificationStackPresenter)card.TemplateRoot!;
        var border = (AntDesignOverlayBorder)stack.Child!;
        var image = host.CaptureFrame(TestSnapshots.Create());
        var pixels = image.CopyRgba32Pixels();
        var rect = card.LayoutRect;
        // Capture can remeasure the card. Include both stack reflow and entry motion.
        var reflow = stack.RenderTransform;
        var entry = border.RenderTransform;
        var x0 = rect.X + reflow.OffsetX + entry.OffsetX;
        var y0 = rect.Y + reflow.OffsetY + entry.OffsetY;
        var min = 255;
        for (var y = 0; y < image.PixelHeight; y++)
        for (var x = 0; x < image.PixelWidth; x++)
        {
            if (x + 1 > x0 && x < x0 + rect.Width && y + 1 > y0 && y < y0 + rect.Height) continue;
            min = Math.Min(min, pixels[(y * image.PixelWidth + x) * 4]);
        }
        // At most the six black layers (one alpha 14 and five alpha 4) over white.
        Assert.IsTrue(min >= 255 - (14 + 5 * 4) && min < 255, $"Outside gray {min}");
    }

    [TestMethod]
    public void StackInkFollowsTheMovingShadowAndCloseInvalidatesItsFootprint()
    {
        using var scene = new DrawingScene();
        using var theme = AntDesignStyles.Attach(scene);
        var background = new DrawingBorder { Background = Brushes.White };
        scene.Content = background;
        using var host = new HeadlessSceneHost(scene, new Size(640, 360));
        using var notice = new DrawingNotification { Content = "Saved", Duration = TimeSpan.Zero, ViewportMargin = 60 };
        Assert.IsTrue(notice.Show(background));
        host.RunFrame();
        var stack = (AntDesignNotificationStackPresenter)notice.TemplateRoot!;
        var border = (AntDesignOverlayBorder)stack.Child!;
        Assert.IsTrue(DrawingEffectBounds.TryCalculate(stack, out var moving));
        Assert.IsTrue(moving.Right > stack.LayoutRect.Width + border.RenderTransform.OffsetX);
        host.Advance(TimeSpan.FromMilliseconds(400));
        Assert.IsTrue(DrawingEffectBounds.TryCalculate(stack, out var settled));
        Assert.IsTrue(settled.X < 0 && settled.Y < 0 && settled.Bottom > stack.LayoutRect.Height);
        Assert.IsTrue(settled.Right > stack.LayoutRect.Width && settled.Right < moving.Right);
        var placed = notice.LayoutRect;
        notice.CloseImmediately();
        Assert.IsTrue(scene.HasPendingDamage);
        if (scene.PendingDamage is Rect damage)
        {
            Assert.IsTrue(damage.X <= placed.X + settled.X && damage.Y <= placed.Y + settled.Y);
            Assert.IsTrue(damage.Right >= placed.X + settled.Right && damage.Bottom >= placed.Y + settled.Bottom);
        }
    }
}
