using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Fixture = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Real headless renderer comparisons, not native platform pixel certification.
/// The negative cases lock in why production backends must not advertise pixel flags yet.</summary>
[TestClass]
public sealed class DrawingTransformPixelQualificationTests
{
    [TestMethod]
    [DataRow(1d, false)] [DataRow(1.5d, false)] [DataRow(2d, false)]
    [DataRow(1d, true)] [DataRow(1.5d, true)] [DataRow(2d, true)]
    public void FractionalTranslationAndScalingAreNotCertifiedByIntegerPixelExamples(double dpi, bool scaling)
    {
        using var shared = new Fixture(dpi, effects: true, skia: true);
        using var frozen = new Fixture(dpi, effects: true, skia: true);
        shared.Target.Effects = new DrawingEffectChain(new DrawingDropShadowEffect(2, 2, 2, Color.FromArgb(128, 0, 0, 0)), new DrawingBlurEffect(1));
        frozen.Target.Effects = shared.Target.Effects;
        using var sharedText = new TextDecoration();
        using var frozenText = new TextDecoration();
        var raster = DrawingImage.FromRgba32(2, 2, new byte[] { 56, 112, 210, 255, 230, 240, 255, 255, 230, 240, 255, 255, 56, 112, 210, 255 });
        using var sharedImage = new Raster(raster);
        using var frozenImage = new Raster(raster);
        void Add(Fixture tree, TextDecoration text, Raster image)
        {
            tree.Target.Children.Add(text); text.Arrange(new Rect(1, 28, 65, 20));
            tree.Target.Children.Add(image); image.Arrange(new Rect(38, 3, 20, 20)); tree.Render();
        }
        Add(shared, sharedText, sharedImage); Add(frozen, frozenText, frozenImage);
        var matrix = scaling ? new DrawingTransform(1.13, 0, 0, .91, 0, 0) : DrawingTransform.Translation(.37, .23);
        shared.Target.RenderTransform = matrix; shared.Render();
        // Test-only qualified feature lets us capture actual renderer pixels, not a mocked painter.
        frozen.Feature.Groups = IndependentCompositionGroupGuarantees.ExactAxisAlignedTransform;
        var declaration = DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
            new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity), new DrawingKeyframe<DrawingTransform>(1, matrix) }, TimeSpan.FromSeconds(1)));
        using var playback = frozen.Scene.Decorations.StartSubtree(frozen.Target, new[] { declaration });
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, playback.State, playback.LastError?.ToString() ?? playback.Reason);
        frozen.Render(); var layer = frozen.Feature.Layers.Single(); var image = layer.Image!;
        var offset = new Point(matrix.OffsetX + (matrix.M11 - 1) * (layer.Bounds.X - 30),
            matrix.OffsetY + (matrix.M22 - 1) * (layer.Bounds.Y - 30));
        var expected = shared.Surface.Image!.CopyRgba32Pixels(); var actual = TestSnapshots.Capture(shared.Surface.Info.PixelWidth, shared.Surface.Info.PixelHeight, ctx =>
        {
            ((IImageDrawingContext)ctx).DrawImage(frozen.Surface.Image!, new Rect(0, 0, frozen.Surface.Info.PixelWidth, frozen.Surface.Info.PixelHeight), new Rect(0, 0, 160, 120));
            ((IImageDrawingContext)ctx).DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight),
                new Rect(layer.Bounds.X + offset.X, layer.Bounds.Y + offset.Y, layer.Bounds.Width * matrix.M11, layer.Bounds.Height * matrix.M22));
        }, dpi).CopyRgba32Pixels();
        Assert.IsTrue(expected.Zip(actual, (a, b) => Math.Abs(a - b)).Any(diff => diff > 3),
            "Fractional text/image/effect sampling or scaled rerasterization differs: timing support must not enable pixel equivalence.");
    }

    // Exercise real text rasterization without DrawingTextBlock's selection/accessibility
    // semantics, which correctly prohibit freezing that control into a decorative layer.
    private sealed class TextDecoration : DrawingBorder
    {
        protected override void OnDraw(IDrawingContext context) => ((ITextDrawingContext)context).DrawText(
            "Aa 中文", Point.Zero, Colors.Blue, new MicroSugar.Mxui.Typography.FontDescriptor(fontSize: 12));
    }

    // Explicit immutable, nonsemantic decoration. DrawingImageView itself deliberately remains
    // semantic-capable and must not be used to bypass the native-subtree gate, even when decorative.
    private sealed class Raster(DrawingImage image) : DrawingBorder
    {
        protected override void OnDraw(IDrawingContext context) => ((IImageSamplingDrawingContext)context).DrawImage(image,
            new Rect(0, 0, image.PixelWidth, image.PixelHeight), new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), ImageSampling.Linear);
    }
}
