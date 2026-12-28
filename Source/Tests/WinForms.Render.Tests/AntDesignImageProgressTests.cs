using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void SpinAutoRingAndImageProgressFollowMotionAndApplicationState()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        var spin = new DrawingSpin { IsIndeterminate = true }; SpinAssist.SetSize(spin, SpinSize.Large);
        f.Scene.Content = spin; f.Paint();
        var ring = spin.TemplateNameScope!.Get<AntDesignSpinIndicator>("PART_DefaultIndicator");
        Assert.IsTrue(ring.IsIndeterminate); Assert.IsTrue(ring.IsAnimating);
        f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(200)); f.Paint(); Assert.IsTrue(ring.Phase > 0);
        Assert.IsNull(spin.Percent); f.Scene.AnimationsEnabled = false; f.Paint(); Assert.IsFalse(ring.IsAnimating);
        f.Scene.AnimationsEnabled = true; spin.Percent = 75; f.Paint(); Assert.IsFalse(ring.IsAnimating); Assert.AreEqual(75d, ring.Percent);
        spin.Percent = null; f.Paint(); Assert.IsTrue(ring.IsAnimating);
        var placeholder = new DrawingTextBlock { Text = "Generating" };
        var image = new DrawingImageView { Width = 240, Height = 160, IsGenerating = true, Placeholder = placeholder, CornerRadius = new CornerRadius(8), SourceLoader = AvatarImageExampleData.Loader };
        ImageAssist.SetShowProgress(image, true); f.Scene.Content = image; f.Paint();
        var progress = image.TemplateNameScope!.Get<AntDesignImageProgressVisual>("PART_Progress");
        Assert.IsTrue(progress.IsVisible); Assert.IsTrue(progress.IsAnimating); Assert.IsFalse(image.OpenPreviewCommand.CanExecute(null));
        image.LoadingProgress = 35; f.Paint(); Assert.AreEqual(35d, progress.Percent); Assert.IsFalse(progress.IsAnimating);
        f.Scene.AnimationsEnabled = false; image.LoadingProgress = 90; f.Paint(); Assert.AreEqual(90d, progress.Percent);
        image.Source = AvatarImageExampleData.Landscape; image.IsGenerating = false; f.Paint(); Assert.IsFalse(progress.IsVisible);
        Assert.AreEqual(DrawingImageLoadState.Ready, image.LoadState); Assert.IsFalse(placeholder.IsDisposed);
        var original = AvatarImageExampleData.Loader.Load(AvatarImageExampleData.Landscape).CopyRgba32Pixels();
        image.ColorAdjustment = new DrawingImageColorAdjustment(grayscale: 1); f.Paint();
        CollectionAssert.AreEqual(original, AvatarImageExampleData.Loader.Load(AvatarImageExampleData.Landscape).CopyRgba32Pixels());
        image.Template = null; f.Paint(); Assert.IsTrue(progress.IsDisposed); Assert.IsFalse(placeholder.IsDisposed);
    }
}
