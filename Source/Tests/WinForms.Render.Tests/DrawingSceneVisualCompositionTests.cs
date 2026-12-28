using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.WinForms.Rendering;
using DrawingColors = MicroSugar.Mxui.Media.Colors;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class DrawingSceneVisualCompositionTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void DrawerAndMessageBoxDimTheSceneAndClearTheirMaskOnClose(bool skia)
    {
        using var bitmap = new Bitmap(800, 600); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null) { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var styles = AntDesignStyles.Attach(scene); using var anchor = new DrawingButton();
        scene.Children.Add(anchor);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(800, 600), 800, 600, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info)); renderer.Resize(info); scene.OnLoaded();
        using var drawer = new DrawingDrawer { Content = "drawer", Extent = 240 };
        using var dialog = new DrawingOverlayMessageBox { Content = "message" };
        try
        {
            var frame = 0;
            void Paint() => renderer.Render(new(++frame, TimeSpan.FromSeconds(frame), TimeSpan.FromSeconds(1)));
            foreach (var overlay in new DrawingOverlayPopup[] { drawer, dialog })
            {
                Assert.IsTrue(overlay.Show(anchor)); Paint();
                if (ReferenceEquals(overlay, drawer))
                {
                    // The drawer slide and backdrop fade start at zero on the first frame.
                    Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(5, 5).ToArgb());
                    Paint();
                }
                var dimmed = bitmap.GetPixel(5, 5);
                Assert.AreEqual(140, dimmed.R, 1); Assert.AreEqual(dimmed.R, dimmed.G); Assert.AreEqual(dimmed.G, dimmed.B);
                overlay.Close(); Paint();
                if (ReferenceEquals(overlay, drawer))
                {
                    Assert.AreEqual(dimmed.ToArgb(), bitmap.GetPixel(5, 5).ToArgb());
                    Paint();
                }
                Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(5, 5).ToArgb());
            }
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    [DataRow(SecondEngine.On, 1d)]
    [DataRow(SecondEngine.On, 1.5d)]
    public void SharedPageTransitionsPaintStableClippedFramesOnGdiAndSkia(bool skia, double scale)
    {
        using var bitmap = new Bitmap((int)(500 * scale), (int)(1000 * scale));
        using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null) { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var styles = AntDesignStyles.Attach(scene);
        var page = new MicroSugar.Mxui.RenderSample.RenderSamplePageTransitions(); scene.Children.Add(page);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(500, 1000), bitmap.Width, bitmap.Height, scale, scale, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info)); renderer.Resize(info);
        try
        {
            scene.OnLoaded(); page.Arrange(new Rect(0, 0, 500, 1000));
            void Paint(int number, TimeSpan delta)
            { graphics.Clear(System.Drawing.Color.White); renderer.Render(new(number, TimeSpan.FromMilliseconds(number * 160), delta)); }
            Paint(1, TimeSpan.Zero);
            page.DrillMode.OnClick(); page.OpenDetails.OnClick();
            Paint(2, TimeSpan.FromMilliseconds(160));
            double x = 0, y = 0;
            for (IDrawingElement? element = page.PageViewport; element is not null; element = element.VisualParent)
            { x += element.LayoutRect.X; y += element.LayoutRect.Y; }
            var outside = bitmap.GetPixel((int)((x + 2) * scale), (int)((y + page.PageViewport.LayoutRect.Height + 2) * scale));
            Assert.AreEqual(System.Drawing.Color.White.ToArgb(), outside.ToArgb());
            Paint(3, TimeSpan.FromMilliseconds(160));
            Assert.IsFalse(page.IsTransitioning); Assert.IsFalse(page.OverviewPage.IsVisible);
            Assert.AreEqual(System.Drawing.Color.FromArgb(255, 24, 91, 74).ToArgb(),
                bitmap.GetPixel((int)((x + 3) * scale), (int)((y + 3) * scale)).ToArgb());
            using var settled = (Bitmap)bitmap.Clone();
            Paint(4, TimeSpan.Zero);
            AssertSamePixels(settled, bitmap);
        }
        finally { renderer.Detach(); scene.Children.Remove(page);}
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void TransformOriginPaintsAndHitsTheSameRotatedRectangle(bool skia)
    {
        using var bitmap = new Bitmap(240, 160); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null) { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var border = new DrawingBorder { Width = 100, Height = 20, Background = MicroSugar.Mxui.Media.Brushes.Red,
            RenderTransformOrigin = RelativePoint.Center, RenderTransform = DrawingTransform.Rotation(Math.PI / 2) };
        using var leaf = new DrawingTextBlock { Width = 100, Height = 20 }; border.Child = leaf;
        scene.Children.Add(border); scene.Arrange(new Rect(0, 0, 240, 160)); border.Arrange(new Rect(40, 40, 100, 20));
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(240, 160), 240, 160, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info)); renderer.Resize(info);
        try
        {
            graphics.Clear(System.Drawing.Color.White); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(90, 10).ToArgb());
            Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(45, 50).ToArgb());
            Assert.AreSame(leaf, scene.HitTest(new MicroSugar.Mxui.Point(90, 10)));
            Assert.AreNotSame(leaf, scene.HitTest(new MicroSugar.Mxui.Point(45, 50)));
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void ProgressTextDoesNotDisappearOrMoveOnFirstValueUpdateFrame(bool skia)
    {
        using var bitmap = new Bitmap(360, 180); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null) { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var progress = new DrawingProgressBar { Value = 35, ShowProgressText = true };
        scene.Children.Add(progress); using var styles = AntDesignStyles.Attach(scene);
        progress.Arrange(new Rect(30, 50, 300, 24));
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(360, 180), 360, 180, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info)); renderer.Resize(info);
        try
        {
            void Paint(int number)
            { graphics.Clear(System.Drawing.Color.White); renderer.Render(new(number, TimeSpan.Zero, TimeSpan.Zero)); }
            Paint(1); Paint(2);
            var presenter = (AntDesignProgressPresenter)progress.TemplateRoot!;
            var text = presenter.Children.OfType<DrawingTextBlock>().Single();
            Assert.IsTrue(text.LayoutRect.Width > 0 && text.LayoutRect.Height > 0);
            for (var value = 36; value <= 42; value++)
            {
                progress.Value = value;
                Paint(value);
                Assert.AreSame(text, presenter.Children.OfType<DrawingTextBlock>().Single());
                Assert.AreEqual(value + "%", text.Text);
                Assert.IsTrue(text.LayoutRect.Width > 0 && text.LayoutRect.Height > 0);
                using var immediate = (Bitmap)bitmap.Clone();
                Paint(value + 100);
                AssertSamePixels(immediate, bitmap);
            }
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void ColdPageTextIsLaidOutBeforeItsFirstVisibleFrame(bool skia)
    {
        using var bitmap = new Bitmap(360, 180); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null) { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var stack = new DrawingStack { Spacing = 8 };
        using var title = new DrawingTextBlock { Text = "New page title", Foreground = MicroSugar.Mxui.Media.Brushes.Black };
        using var body = new DrawingTextBlock { Text = "A new wrapped page with several lines of text.", Wrapping = TextLayoutWrapping.Wrap, Foreground = MicroSugar.Mxui.Media.Brushes.Black };
        scene.Children.Add(stack); stack.Children.Add(title); stack.Children.Add(body);
        stack.Arrange(new Rect(20, 20, 260, 140));
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(360, 180), 360, 180, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info)); renderer.Resize(info);
        try
        {
            graphics.Clear(System.Drawing.Color.White); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.IsTrue(title.LayoutRect.Height > 0 && body.LayoutRect.Height > 0);
            Assert.IsTrue(body.LayoutRect.Y > title.LayoutRect.Bottom);
            using var first = (Bitmap)bitmap.Clone();
            graphics.Clear(System.Drawing.Color.White); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            AssertSamePixels(first, bitmap);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    [DataRow(false, SecondEngine.On)]
    [DataRow(true, SecondEngine.On)]
    public void HoverPartialPaintMatchesFullPaintForOffsetChoiceControls(bool radio, bool skia)
    {
        using var bitmap = new Bitmap(360, 220); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null) { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var group = new DrawingPanel(); scene.Children.Add(group);
        using DrawingToggleButton choice = radio ? new DrawingRadioButton() : new DrawingCheckBox();
        choice.Content = "Choice label"; choice.Height = 44; group.Children.Add(choice);
        using var styles = AntDesignStyles.Attach(scene);
        group.Arrange(new Rect(60, 70, 260, 120)); choice.Arrange(new Rect(12, 20, 210, 44));
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(360, 220), 360, 220, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info)); renderer.Resize(info);
        try
        {
            for (var frame = 1; frame <= 3; frame++)
            {
                graphics.Clear(System.Drawing.Color.White);
                renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.Zero));
            }
            var template = choice.TemplateRoot;
            scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 80, Y = 110 });
            Assert.AreSame(template, choice.TemplateRoot); Assert.IsTrue(choice.IsVisible);
            Assert.IsNotNull(scene.PendingDamage);
            var damage = scene.PendingDamage!.Value;
            var state = graphics.Save();
            graphics.SetClip(new RectangleF((float)damage.X, (float)damage.Y, (float)damage.Width, (float)damage.Height));
            using (var white = new SolidBrush(System.Drawing.Color.White)) graphics.FillRectangle(white, 0, 0, 360, 220);
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero, damage)); graphics.Restore(state);
            using var partial = (Bitmap)bitmap.Clone();
            graphics.Clear(System.Drawing.Color.White); renderer.Render(new(5, TimeSpan.Zero, TimeSpan.Zero));
            AssertSamePixels(bitmap, partial);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void ExposedStatusBelowOffsetContainerMustNotBeCulled(bool skia)
    {
        using var bitmap = new Bitmap(360, 220); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null) { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var group = new DrawingPanel(); using var status = new DrawingTextBlock
        { Text = "Selected item: 42", Foreground = MicroSugar.Mxui.Media.Brushes.Black };
        scene.Children.Add(group); group.Children.Add(status);
        group.Arrange(new Rect(30, 50, 300, 150)); status.Arrange(new Rect(12, 90, 270, 30));
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(360, 220), 360, 220, 1, 1, 1);
        var renderer = scene.CreateRenderer();
        if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info)); renderer.Resize(info);
        try
        {
            for (var frame = 1; frame <= 3; frame++)
            {
                graphics.Clear(System.Drawing.Color.White);
                renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.Zero));
            }
            using var full = (Bitmap)bitmap.Clone();
            var damage = new Rect(42, 140, 270, 30); var state = graphics.Save();
            graphics.SetClip(new Rectangle(42, 140, 270, 30));
            using (var white = new SolidBrush(System.Drawing.Color.White)) graphics.FillRectangle(white, 0, 0, 360, 220);
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero, damage)); graphics.Restore(state);
            AssertSamePixels(full, bitmap);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void ChangingStatusTextMustNotCollapseItsRowForOneFrame(bool skia)
    {
        using var bitmap = new Bitmap(360, 220);
        using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null) { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var stack = new DrawingStack { Spacing = 8 };
        using var status = new DrawingTextBlock
        { Text = "Selected item: 42", Foreground = MicroSugar.Mxui.Media.Brushes.Black };
        using var following = new DrawingPanel { Height = 24, Background = MicroSugar.Mxui.Media.Brushes.Blue };
        scene.Children.Add(stack);
        stack.Children.Add(status);
        stack.Children.Add(following);
        stack.Arrange(new Rect(30, 50, 300, 150));
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(360, 220), 360, 220, 1, 1, 1);
        var renderer = scene.CreateRenderer();
        if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info));
        renderer.Resize(info);
        try
        {
            for (var frame = 1; frame <= 3; frame++)
            {
                graphics.Clear(System.Drawing.Color.White);
                renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.Zero));
            }
            var height = status.LayoutRect.Height;
            var followingBounds = following.LayoutRect;
            Assert.IsTrue(height > 0);
            status.Text = "Selected item: 43";
            graphics.Clear(System.Drawing.Color.White);
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(height, status.LayoutRect.Height, "Pending backend metrics must not erase the text row.");
            Assert.AreEqual(followingBounds, following.LayoutRect, "Unchanged line height must not shift later content.");
            using var firstUpdate = (Bitmap)bitmap.Clone();
            graphics.Clear(System.Drawing.Color.White);
            renderer.Render(new(5, TimeSpan.Zero, TimeSpan.Zero));
            AssertSamePixels(bitmap, firstUpdate);

            // Retained metrics are provisional: a genuinely taller request must settle
            // to the new backend result rather than keeping the old one-line height.
            status.Wrapping = TextLayoutWrapping.Wrap;
            status.Text = string.Join(" ", Enumerable.Repeat("Updated selection details", 12));
            for (var frame = 6; frame <= 7; frame++)
            {
                graphics.Clear(System.Drawing.Color.White);
                renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.Zero));
            }
            Assert.IsTrue(status.LayoutRect.Height > height);
            status.Text = string.Empty;
            stack.UpdateLayout();
            Assert.AreEqual(0d, status.LayoutRect.Height, "Empty text must not retain the previous height.");
        }
        finally { renderer.Detach(); }
    }

    private static void AssertSamePixels(Bitmap expected, Bitmap actual)
    {
        for (var y = 0; y < expected.Height; y++)
            for (var x = 0; x < expected.Width; x++)
                Assert.AreEqual(expected.GetPixel(x, y).ToArgb(), actual.GetPixel(x, y).ToArgb(), $"pixel {x},{y}");
    }

    [TestMethod]
    public void XamlCardThemePaintsBorrowedContentOnlyAfterTemplateInstallation()
    {
        using var bitmap = new Bitmap(100, 60);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var scene = new DrawingScene();
        using var card = new DrawingContentControl();
        using var content = new DrawingPanel
        { Background = MicroSugar.Mxui.Media.Brushes.Red };
        card.Content = content;
        card.Arrange(new Rect(0, 0, 80, 50));
        scene.Children.Add(card);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(100, 60), 100, 60, 1, 1, 1);
        var renderer = scene.CreateRenderer();
        renderer.Attach(new BitmapSurface(graphics, info));
        renderer.Resize(info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(20, 20).ToArgb());

        using (AntDesignStyles.Attach(scene))
        {
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(20, 20).ToArgb());
            Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(5, 5).ToArgb());
        }
        Assert.IsFalse(content.IsDisposed);
        renderer.Detach();
    }

#if MXUI_TEST_SKIA
    [TestMethod]
    public void SharedRasterFrameBlitsThroughExistingWinFormsDrawingSurface()
    {
        using var bitmap = new Bitmap(40, 20);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var scene = new DrawingScene();
        using var red = new SolidProbe(DrawingColors.Red);
        red.Arrange(new Rect(2, 2, 10, 10));
        scene.Children.Add(red);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(40, 20), 40, 20, 1, 1, 1);
        var renderer = scene.CreateRenderer().UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info));
        renderer.Resize(info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(5, 5).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(30, 15).ToArgb());
        renderer.Detach();
    }

    [TestMethod]
    public void SkiaSampleKeepsButtonAndWrappedTextAfterEffectsOff()
    {
        using var bitmap = new Bitmap(150, 100);
        using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene();
        using var appearance = AntDesignStyles.Attach(scene);
        using var button = new DrawingButton
        {
            Content = "Drawn button: 0", Width = 90, Height = 28,
            Effects = new DrawingEffectChain(new DrawingDropShadowEffect(1.5, 3, 4, DrawingColors.Blue))
        };
        using var description = new DrawingTextBlock
        {
            Text = "Auto + Star columns, backend-measured text; resize this surface to see wrapping.",
            Wrapping = TextLayoutWrapping.Wrap, MaxLines = 2
        };
        button.Arrange(new Rect(8, 8, 90, 28));
        description.Arrange(new Rect(8, 50, 120, 40));
        scene.Children.Add(button);
        scene.Children.Add(description);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(150, 100), 150, 100, 1, 1, 1);
        var renderer = scene.CreateRenderer().UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info));
        renderer.Resize(info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        var clicks = 0;
        button.Click += (_, _) => clicks++;
        // Rendering alone does not mount the visual root. Input has the same load boundary as a real host.
        scene.OnLoaded();
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
        { X = 20, Y = 20, Button = MouseButton.Left, PointerId = 0 });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
        { X = 20, Y = 20, Button = MouseButton.Left, PointerId = 0 });
        Assert.AreEqual(1, clicks);
        button.Effects = DrawingEffectChain.Empty;
        graphics.Clear(System.Drawing.Color.White);
        renderer.Render(new(2, TimeSpan.FromMilliseconds(16), TimeSpan.FromMilliseconds(16)));
        bool HasInk(int x, int y, int width, int height)
        {
            for (var row = y; row < y + height; row++)
            for (var column = x; column < x + width; column++)
                if (bitmap.GetPixel(column, row).ToArgb() != System.Drawing.Color.White.ToArgb()) return true;
            return false;
        }
        Assert.IsTrue(HasInk(8, 8, 90, 28), "The button border/caption must remain after removing its effect.");
        Assert.IsTrue(HasInk(8, 50, 120, 40), "Wrapped text must remain visible.");
        renderer.Detach();
    }
#endif

    [TestMethod]
    public void BitmapPixelsFollowTransformedZOrderAndHitTesting()
    {
        using var bitmap = new Bitmap(80, 40);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var scene = new DrawingScene();
        using var front = new SolidProbe(DrawingColors.Red) { ZIndex = 1,
            RenderTransform = DrawingTransform.Translation(10, 0) };
        using var back = new SolidProbe(DrawingColors.Blue);
        front.Arrange(new Rect(0, 0, 20, 20));
        back.Arrange(new Rect(0, 0, 20, 20));
        scene.Children.Add(front);
        scene.Children.Add(back);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(80, 40), 80, 40, 1, 1, 1);
        var renderer = scene.CreateRenderer();
        renderer.Attach(new BitmapSurface(graphics, info));
        renderer.Resize(info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));

        Assert.AreEqual(System.Drawing.Color.Blue.ToArgb(), bitmap.GetPixel(5, 5).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(15, 5).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(25, 5).ToArgb());
        Assert.AreSame(front, scene.HitTest(new MicroSugar.Mxui.Point(15, 5)));

        front.ZIndex = -1;
        graphics.Clear(System.Drawing.Color.Black);
        renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(System.Drawing.Color.Blue.ToArgb(), bitmap.GetPixel(15, 5).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(25, 5).ToArgb());
        Assert.AreSame(back, scene.HitTest(new MicroSugar.Mxui.Point(15, 5)));
        renderer.Detach();
    }

    [TestMethod]
    public void OpacityCompositesOverlappingChildrenOnceAndKeepsHitTesting()
    {
        using var bitmap = new Bitmap(80, 40);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var scene = new DrawingScene();
        using var group = new DrawingPanel { Opacity = 0.5 };
        using var red = new SolidProbe(DrawingColors.Red);
        using var blue = new SolidProbe(DrawingColors.Blue) { RenderTransform = DrawingTransform.Translation(10, 0) };
        red.Arrange(new Rect(0, 0, 20, 20));
        blue.Arrange(new Rect(0, 0, 20, 20));
        group.Arrange(new Rect(0, 0, 40, 20));
        group.Children.Add(red);
        group.Children.Add(blue);
        scene.Children.Add(group);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(80, 40), 80, 40, 1, 1, 1);
        var renderer = scene.CreateRenderer();
        renderer.Attach(new BitmapSurface(graphics, info));
        renderer.Resize(info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));

        var redPixel = bitmap.GetPixel(5, 5);
        var overlapPixel = bitmap.GetPixel(15, 5);
        Assert.IsTrue(redPixel.R is >= 126 and <= 129, $"red: {redPixel}");
        Assert.IsTrue(overlapPixel.B is >= 126 and <= 129, $"overlap: {overlapPixel}");
        Assert.IsTrue(overlapPixel.R <= 1, $"overlap: {overlapPixel}");
        Assert.AreSame(blue, scene.HitTest(new MicroSugar.Mxui.Point(15, 5)));

        group.Opacity = 0;
        graphics.Clear(System.Drawing.Color.Black);
        renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(15, 5).ToArgb());
        Assert.AreSame(blue, scene.HitTest(new MicroSugar.Mxui.Point(15, 5)));
        renderer.Detach();
    }

    [TestMethod]
    public void OpacityRejectsOutOfRangeValues()
    {
        using var element = new DrawingPanel();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => element.Opacity = double.NaN);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => element.Opacity = -0.1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => element.Opacity = 1.1);
        Assert.AreEqual(1d, element.Opacity);
    }

    [TestMethod]
    public void OpacityLayerRespectsTransformedAncestorClip()
    {
        using var bitmap = new Bitmap(80, 40);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var scene = new DrawingScene();
        using var group = new DrawingPanel
        {
            Opacity = 0.5,
            ClipToBounds = true,
            RenderTransform = DrawingTransform.Translation(10, 0)
        };
        using var child = new SolidProbe(DrawingColors.Red);
        child.Arrange(new Rect(15, 0, 20, 20));
        group.Arrange(new Rect(0, 0, 20, 20));
        group.Children.Add(child);
        scene.Children.Add(group);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(80, 40), 80, 40, 1, 1, 1);
        var renderer = scene.CreateRenderer();
        renderer.Attach(new BitmapSurface(graphics, info));
        renderer.Resize(info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.IsTrue(bitmap.GetPixel(27, 5).R is >= 126 and <= 129);
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(32, 5).ToArgb());
        renderer.Detach();
    }

    [TestMethod]
    public void EffectChainComposesNestedOpacityAndClipAcrossChildren()
    {
        using var bitmap = new Bitmap(80, 40);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var scene = new DrawingScene();
        using var group = new DrawingPanel
        {
            Opacity = 0.5,
            Effects = new DrawingEffectChain(
                new DrawingOpacityEffect(0.5),
                new DrawingClipEffect(new Rect(0, 0, 20, 20)))
        };
        using var red = new SolidProbe(DrawingColors.Red);
        using var blue = new SolidProbe(DrawingColors.Blue) { RenderTransform = DrawingTransform.Translation(10, 0) };
        red.Arrange(new Rect(0, 0, 20, 20));
        blue.Arrange(new Rect(0, 0, 20, 20));
        group.Arrange(new Rect(0, 0, 40, 20));
        group.Children.Add(red);
        group.Children.Add(blue);
        scene.Children.Add(group);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(80, 40), 80, 40, 1, 1, 1);
        var renderer = scene.CreateRenderer();
        renderer.Attach(new BitmapSurface(graphics, info));
        renderer.Resize(info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.IsTrue(bitmap.GetPixel(5, 5).R is >= 62 and <= 65);
        Assert.IsTrue(bitmap.GetPixel(15, 5).B is >= 62 and <= 65);
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(25, 5).ToArgb());
        Assert.AreSame(blue, scene.HitTest(new MicroSugar.Mxui.Point(15, 5)));
        Assert.IsNull(scene.HitTest(new MicroSugar.Mxui.Point(25, 5)));
        renderer.Detach();
    }

    [TestMethod]
    public void NativeWinFormsPathFiltersWholeSubtreeWithoutChangingHitTesting()
    {
        using var bitmap = new Bitmap(64, 48);
        using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene();
        using var group = new DrawingPanel
        {
            Effects = new DrawingEffectChain(new DrawingBlurEffect(2))
        };
        using var red = new SolidProbe(DrawingColors.Red);
        red.Arrange(new Rect(10, 10, 20, 20));
        group.Arrange(new Rect(0, 0, 50, 40));
        group.Children.Add(red);
        scene.Children.Add(group);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(64, 48), 64, 48, 1, 1, 1);
        var renderer = scene.CreateRenderer();
        renderer.Attach(new BitmapSurface(graphics, info));
        renderer.Resize(info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.IsTrue(bitmap.GetPixel(9, 20).R > 0, "Blur extends beyond the source rectangle.");
        Assert.IsNull(scene.HitTest(new MicroSugar.Mxui.Point(9, 20)));

        group.Effects = new DrawingEffectChain(new DrawingDropShadowEffect(0, 5, 0, DrawingColors.Blue));
        graphics.Clear(System.Drawing.Color.Transparent);
        renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.IsTrue(bitmap.GetPixel(32, 20).B > 0, "The group casts a shadow behind its source.");
        Assert.IsNull(scene.HitTest(new MicroSugar.Mxui.Point(32, 20)));
        Assert.AreSame(red, scene.HitTest(new MicroSugar.Mxui.Point(15, 20)));
        Assert.IsNull(scene.PendingDamage, "Raster effects conservatively request full repaint.");
        renderer.Detach();
    }

    private sealed class SolidProbe(MicroSugar.Mxui.Media.Color color) : DrawingElement
    {
        protected override void OnDraw(IDrawingContext context)
            => context.FillRectangle(new Rect(0, 0, 20, 20), color);
    }

    private sealed class BitmapSurface(Graphics graphics, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly object _layoutOwner = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new WinFormsDrawingSession(graphics, info, _layoutOwner, () => { });
    }
}
