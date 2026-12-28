using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard Window.SizeToContent: the window follows the drawing content's desired size.</summary>
[TestClass]
public sealed class SizeToContentTests
{
    private static (Window Window, DrawingScene Scene, DrawingContentView View, DrawingBorder Box) Create()
    {
        TestAppContext.EnsureInitialized();
        var scene = new DrawingScene(null);
        var box = new DrawingBorder { Width = 300, Height = 200 };
        scene.Content = box;
        var view = new DrawingContentView(scene);
        var window = new Window { Width = 800, Height = 600, Content = view, Padding = new Thickness(10) };
        return (window, scene, view, box);
    }

    private static void Report(Window window, double frameWidth, double frameHeight)
    { window.ClientWidth = window.Width - frameWidth; window.ClientHeight = window.Height - frameHeight; window.Measure(window.Width, window.Height); }

    [TestMethod]
    public void WidthAndHeightFollowTheContentPlusPaddingAndFrame()
    {
        var (window, scene, view, box) = Create();
        using (scene) using (view)
        {
            window.SizeToContent = SizeToContent.WidthAndHeight;
            window.Measure(window.Width, window.Height);
            Assert.AreEqual(320, window.Width, "Content 300 + Padding 20 (frame not yet known).");
            Assert.AreEqual(220, window.Height);
            Report(window, 16, 39); // the platform reports a client area smaller by the frame
            Report(window, 16, 39);
            Assert.AreEqual(SizeToContent.WidthAndHeight, window.SizeToContent);
            box.Width = 400; window.Measure(window.Width, window.Height);
            Assert.AreEqual(436, window.Width, $"400 + 20 padding + the learned 16 frame (was {window.Width}, client {window.ClientWidth}).");
            Assert.AreEqual(259, window.Height);
        }
    }

    [TestMethod]
    public void OnlyTheChosenDimensionFollowsAndManualLeavesTheSizeAlone()
    {
        var (window, scene, view, _) = Create();
        using (scene) using (view)
        {
            window.Measure(window.Width, window.Height);
            Assert.AreEqual(800, window.Width, "Manual keeps Width/Height.");
            window.SizeToContent = SizeToContent.Height;
            window.Measure(window.Width, window.Height);
            Assert.AreEqual(800, window.Width);
            Assert.AreEqual(220, window.Height);
        }
    }

    [TestMethod]
    public void AUserResizeSwitchesBackToManual()
    {
        var (window, scene, view, _) = Create();
        using (scene) using (view)
        {
            window.SizeToContent = SizeToContent.WidthAndHeight;
            window.Measure(window.Width, window.Height);
            Report(window, 16, 39); Report(window, 16, 39);
            // The user drags the border: the client grows while the requested Width stays.
            window.ClientWidth += 120; window.Measure(window.Width, window.Height);
            Assert.AreEqual(SizeToContent.Manual, window.SizeToContent, $"W {window.Width} H {window.Height} CW {window.ClientWidth} CH {window.ClientHeight}");
        }
    }

    [TestMethod]
    public void WindowKeepsTheViewportWhenNativeContentReportsProvisionalZero()
    {
        TestAppContext.EnsureInitialized();
        using var box = new DrawingBorder();
        using var scene = new DrawingScene(null) { Content = box };
        using var content = new DrawingContentView(scene);
        using var window = new Window
        {
            Width = 680, Height = 280, Padding = new Thickness(16), Content = content,
            SizeToContent = SizeToContent.WidthAndHeight
        };
        window.Measure(680, 280);
        Assert.AreEqual(680d, window.Width);
        Assert.AreEqual(280d, window.Height);

        box.Width = 180;
        box.Height = 30;
        window.InvalidateMeasure();
        window.Measure(680, 280);
        Assert.AreEqual(212d, window.Width);
        Assert.AreEqual(62d, window.Height);
    }

    [TestMethod]
    public void InvalidValuesAreRejected()
    {
        var window = new Window();
        window.SizeToContent = (SizeToContent)9;
        Assert.AreEqual(SizeToContent.Manual, window.SizeToContent, $"W {window.Width} H {window.Height} CW {window.ClientWidth} CH {window.ClientHeight}");
    }
}

[TestClass]
public sealed class PageSizeToContentTests
{
    [TestMethod]
    public void APageDeclarationForwardsToTheHostingWindowAndWithdrawsWithThePage()
    {
        TestAppContext.EnsureInitialized();
        var window = new Window();
        using var scene = new DrawingScene(null) { Window = window };
        var page = new DrawingStack(); DrawingWindow.SetSizeToContent(page, SizeToContent.Height);
        scene.Content = page;
        Assert.AreEqual(SizeToContent.Height, window.SizeToContent);
        DrawingWindow.SetSizeToContent(page, SizeToContent.WidthAndHeight);
        Assert.AreEqual(SizeToContent.WidthAndHeight, window.SizeToContent);
        scene.Content = new DrawingStack();
        Assert.AreEqual(SizeToContent.Manual, window.SizeToContent, "Replacing the page withdraws its declaration.");
        window.SizeToContent = SizeToContent.Width; scene.Content = new DrawingStack();
        Assert.AreEqual(SizeToContent.Width, window.SizeToContent, "A window setting made in code is not overridden by a page without one.");
    }

    [TestMethod]
    public void ConvertedWindowPageCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingUserControl xmlns="urn:mxui:drawing" DrawingWindow.SizeToContent="WidthAndHeight" />
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "SizeToContent.WidthAndHeight");
    }
}
