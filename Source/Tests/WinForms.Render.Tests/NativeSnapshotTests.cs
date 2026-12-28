using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Color = MicroSugar.Mxui.Media.Color;
namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed partial class NativeSnapshotTests
{
    [TestMethod]
    public void GdiCaptureRecoversAfterFailureAndRejectsBudgetBeforePainter()
    {
        var backend = new WinFormsDrawingSnapshotBackend(1600); var info = new DrawingSnapshotOptions(new Size(20, 20)).SurfaceInfo;
        Assert.ThrowsExactly<InvalidOperationException>(() => backend.Capture(info, _ => throw new InvalidOperationException("paint")));
        var called = false;
        Assert.ThrowsExactly<InvalidOperationException>(() => backend.Capture(new(new Size(21, 20), 21, 20, 1, 0), _ => called = true));
        Assert.IsFalse(called);
        var image = backend.Capture(info, c => c.FillRectangle(new Rect(0, 0, 20, 20), Colors.Blue));
        Assert.AreEqual(255, image.CopyRgba32Pixels()[2]);
    }
    [TestMethod]
    public void GdiExportsThemedControlsAndDoesNotMountInput()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        scene.Children.Add(new DrawingButton { Content = "Native export", Width = 100, Height = 36 });
        var image = scene.RenderToImage(new WinFormsDrawingSnapshotBackend(), new(new Size(120, 50), 2, 2));
        Assert.IsTrue(image.CopyRgba32Pixels().Where((_, i) => i % 4 == 3).Any(a => a != 0));
        Assert.IsNull(DrawingTree.GetVisualRoot(scene.Children[0]));
    }
}
