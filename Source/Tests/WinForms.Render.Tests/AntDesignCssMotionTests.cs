using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void GalleryCssMotionUsesNormalPointerInputAndGlobalPolicyOnBothBackends(bool skia)
    {
        var app = new GallerySampleApp(); using var f = new InputRasterFixture(skia);
        f.Scene.IsReducedMotionPreferred = false;
        f.Scene.Resources.MergedDictionaries.Add(app.Resources);
        using var appearance = GalleryAppearance.Create().AttachScope(f.Scene);
        var vm = new GalleryWindowViewModel { SelectedKey = GalleryPageKeys.Effects };
        var shell = new GalleryShell(); shell.Attach(vm); f.Scene.Content = shell; f.Paint();
        var shadow = SelectWalk(shell.PageHost).OfType<DrawingBorder>().Single(b => b.StyleClasses.Contains("css-shadow-motion"));
        var pulse = SelectWalk(shell.PageHost).OfType<DrawingBorder>().Single(b => b.StyleClasses.Contains("css-pulse-motion"));
        var initial = pulse.Opacity; f.Paint(TimeSpan.FromMilliseconds(200));
        Assert.AreNotEqual(initial, pulse.Opacity);
        f.Pointer(shadow, MicroSugar.Mxui.Input.PointerPhase.Moved); f.Paint(TimeSpan.FromMilliseconds(100));
        Assert.IsTrue(shadow.BoxShadow[0].BlurRadius is > 4 and < 20);
        Assert.IsTrue(shadow.Opacity is > .7 and < 1);
        f.Paint(TimeSpan.FromMilliseconds(400)); Assert.AreEqual(20, shadow.BoxShadow[0].BlurRadius, 1e-8);
        f.Pointer(pulse, MicroSugar.Mxui.Input.PointerPhase.Moved); var paused = pulse.Opacity;
        f.Paint(TimeSpan.FromMilliseconds(200)); Assert.AreEqual(paused, pulse.Opacity, 1e-8);
        f.Pointer(shadow, MicroSugar.Mxui.Input.PointerPhase.Moved); f.Paint(TimeSpan.FromMilliseconds(200));
        Assert.AreNotEqual(paused, pulse.Opacity);
        f.Scene.AnimationsEnabled = false; f.Paint(); Assert.AreEqual(1, pulse.Opacity, 1e-8);
        Assert.AreNotEqual(ValueSource.Animation, pulse.GetValueSource(DrawingElement.OpacityProperty));
        f.Scene.Content = new DrawingTextBlock { Text = "CSS page retired" }; f.Paint();
        Assert.AreNotEqual(ValueSource.Animation, shadow.GetValueSource(DrawingElement.OpacityProperty));
        Assert.AreNotEqual(ValueSource.Animation, pulse.GetValueSource(DrawingElement.OpacityProperty));
    }
}
