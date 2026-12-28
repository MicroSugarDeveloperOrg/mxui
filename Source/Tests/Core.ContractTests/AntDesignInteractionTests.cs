using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class AntDesignInteractionTests
{
    [TestMethod]
    public void WaveUsesSceneFramesAndRetiresWithTemplateOrReducedMotion()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton { Content = "Wave" };
        scene.Children.Add(button); using var styles = AntDesignStyles.Attach(scene);
        scene.OnLoaded();
        scene.Arrange(new Rect(0, 0, 200, 80));
        button.Arrange(new Rect(0, 0, 200, 80));
        var part = button.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_Container");
        button.OnClick(); Assert.IsTrue(part.IsWaveActive);
        scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200));
        Assert.IsTrue(part.LocalInkBounds!.Value.X < 0, "Wave ink outside the control must contribute to damage.");
        button.OnClick(); Assert.IsTrue(part.IsWaveActive);
        scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(2)); Assert.IsFalse(part.IsWaveActive);
        scene.IsReducedMotionPreferred = true;
        button.OnClick(); Assert.IsFalse(part.IsWaveActive);
        scene.IsReducedMotionPreferred = false;
        button.OnClick(); Assert.IsTrue(part.IsWaveActive);
        button.Template = new DrawingControlTemplate(_ => new DrawingBorder());
        Assert.IsTrue(part.IsDisposed); Assert.IsFalse(part.IsWaveActive);
        scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(3));
        button.OnClick(); Assert.IsFalse(part.IsWaveActive);
    }
    [TestMethod]
    public void WaveAndHaloHonorThemeOverridesDisabledAndTextVariants()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton { Content = "theme" };
        using var box = new DrawingTextBox();
        scene.Children.Add(button); scene.Children.Add(box); using var styles = AntDesignStyles.Attach(scene);
        scene.OnLoaded();
        var wave = button.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_Container");
        var halo = box.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_FocusHalo");
        scene.Resources["antd.primary-hover"] = Brushes.Gold; scene.Resources["antd.primary"] = Brushes.Green;
        Assert.AreSame(Brushes.Gold, wave.WaveBrush); Assert.AreSame(Brushes.Green, halo.HaloBrush);
        Assert.IsTrue(halo.HaloEnabled); Assert.IsFalse(halo.WaveEnabled);
        button.StyleClasses.Add("text"); button.OnClick(); Assert.IsFalse(wave.IsWaveActive);
        button.StyleClasses.Remove("text"); button.IsEnabled = false; button.OnClick(); Assert.IsFalse(wave.IsWaveActive);
        button.IsEnabled = true; button.OnClick(); Assert.IsTrue(wave.IsWaveActive);
        button.IsEnabled = false; Assert.IsFalse(wave.IsWaveActive);
    }
}
