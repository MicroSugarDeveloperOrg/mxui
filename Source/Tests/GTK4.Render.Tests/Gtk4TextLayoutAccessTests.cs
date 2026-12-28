using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GTK4.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class Gtk4TextLayoutAccessTests
{
    [TestMethod]
    public void SnapshotKeepsTextAccessUntilNextCapture()
    {
        Gtk.Module.Initialize();
        using var scene = new DrawingScene(null);
        var probe = new TextLayoutAccessContract.Probe { ReportsGlyphs = OperatingSystem.IsLinux() }; // Font probing needs Fontconfig.
        scene.Children.Add(probe);
        var backend = new Gtk4DrawingSnapshotBackend();
        scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(200, 80), 1.5, 1.5));
        CollectionAssert.Contains(probe.Checked, "draw");
        probe.VerifyProvider(scene, "after capture");
        using var kept = TextLayoutAccessContract.CreateLayout(scene);
        scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(200, 80), 2, 2));
        Assert.IsFalse(kept.IsCurrent);
        using var atTwo = TextLayoutAccessContract.CreateLayout(scene);
        scene.SetDetachedTextBackend(backend, 2);
        Assert.IsTrue(atTwo.IsCurrent);
        scene.SetDetachedTextBackend(backend, 1);
        Assert.IsFalse(atTwo.IsCurrent);
        using var atOne = TextLayoutAccessContract.CreateLayout(scene);
        Assert.IsTrue(atOne.IsCurrent);
        scene.SetDetachedTextBackend(null);
        Assert.IsFalse(atOne.IsCurrent);
        probe.Kept?.Dispose();
    }
}
