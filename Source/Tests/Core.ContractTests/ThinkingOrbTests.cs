using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ThinkingOrbTests
{
    // Counts from the upstream golden frames at geometry time 0.6 seconds.
    [TestMethod]
    [DataRow(ThinkingOrbDesign.Working, 516, 39)]
    [DataRow(ThinkingOrbDesign.Searching, 204, 54)]
    [DataRow(ThinkingOrbDesign.Solving, 138, 30)]
    [DataRow(ThinkingOrbDesign.Listening, 134, 42)]
    [DataRow(ThinkingOrbDesign.Connecting, 48, 9)]
    [DataRow(ThinkingOrbDesign.Weaving, 153, 35)]
    [DataRow(ThinkingOrbDesign.Composing, 566, 208)]
    [DataRow(ThinkingOrbDesign.Breathing, 484, 120)]
    [DataRow(ThinkingOrbDesign.Shaping, 24, 18)]
    public void PresetsProduceDepthOrderedAndAnimatedGeometry(ThinkingOrbDesign design, int regularCount, int smallCount)
    {
        var geometry = new ThinkingOrbGeometry();
        foreach (var (size, count) in new[] { (ThinkingOrbSize.Regular, regularCount), (ThinkingOrbSize.Small, smallCount) })
        {
            geometry.Build(design, size, .6);
            var initial = geometry.Dots.ToArray();
            Assert.HasCount(count, initial);
            Assert.HasCount(design == ThinkingOrbDesign.Connecting && size == ThinkingOrbSize.Regular ? 81 : 0, geometry.Lines);
            for (int i = 0; i < initial.Length; i++)
            {
                var dot = initial[i];
                Assert.IsTrue(double.IsFinite(dot.X) && double.IsFinite(dot.Y) && double.IsFinite(dot.Z));
                Assert.IsTrue(dot.Radius > 0 && dot.Alpha is >= .02 and <= 1);
                Assert.IsTrue(i == 0 || initial[i - 1].Z <= dot.Z);
            }

            geometry.Build(design, size, 1.9);
            Assert.IsFalse(geometry.Dots.SequenceEqual(initial));
        }
    }

    [TestMethod]
    public void AnimationRespondsToPlaybackMotionPolicyViewportAndDetachment()
    {
        using var scene = new DrawingScene();
        using var orb = new DrawingThinkingOrb { OrbSize = ThinkingOrbSize.Small };
        scene.Children.Add(orb);
        scene.OnLoaded();
        scene.Arrange(new Rect(0, 0, 180, 180));
        orb.Measure(180, 180);
        Assert.AreEqual(new Size(20, 20), orb.DesiredSize);
        orb.Arrange(new Rect(0, 0, 20, 20));
        orb.RefreshEffectiveViewport();
        Assert.AreEqual(CompositionContentRequirements.PerFramePainting, orb.CompositionRequirements);

        orb.IsPlaying = false;
        Assert.AreEqual(CompositionContentRequirements.None, orb.CompositionRequirements);
        orb.IsPlaying = true;
        Assert.AreEqual(CompositionContentRequirements.PerFramePainting, orb.CompositionRequirements);
        scene.IsReducedMotionPreferred = true;
        Assert.AreEqual(CompositionContentRequirements.None, orb.CompositionRequirements);
        scene.IsReducedMotionPreferred = false;
        scene.AnimationsEnabled = false;
        Assert.AreEqual(CompositionContentRequirements.None, orb.CompositionRequirements);
        scene.AnimationsEnabled = true;
        Assert.AreEqual(CompositionContentRequirements.PerFramePainting, orb.CompositionRequirements);

        orb.Arrange(new Rect(0, 190, 20, 20));
        orb.RefreshEffectiveViewport();
        Assert.AreEqual(CompositionContentRequirements.None, orb.CompositionRequirements);
        orb.Arrange(new Rect(0, 0, 20, 20));
        orb.RefreshEffectiveViewport();
        Assert.AreEqual(CompositionContentRequirements.PerFramePainting, orb.CompositionRequirements);
        scene.Children.Remove(orb);
        Assert.AreEqual(CompositionContentRequirements.None, orb.CompositionRequirements);
    }
}
