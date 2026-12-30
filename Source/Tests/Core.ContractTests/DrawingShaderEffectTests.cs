using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingShaderEffectTests
{
    private sealed class TransitionProbe : EffectsTransition
    {
        public DrawingShaderEffect Midpoint(DrawingShaderEffect a, DrawingShaderEffect b, double t = .5)
            => (DrawingShaderEffect)Interpolate(t, new DrawingEffectChain(a), new DrawingEffectChain(b))[0];
    }

    [TestMethod]
    public void ComponentWritesAndMathUseTheSameConventionsAcrossLanguages()
    {
        var sources = new ShaderMathEffect().Shader.Sources;
        Assert.AreEqual(5, sources.Count);
        foreach (var (language, source) in sources)
        {
            StringAssert.Contains(source, "uc.rgb *=");
            StringAssert.Contains(source, "x - y * floor(x / y)");
            StringAssert.Contains(source, "sign(x) * floor(abs(x) + 0.5)");
            StringAssert.Contains(source, language == "HLSL" ? "lerp(" : "mix(");
            StringAssert.Contains(source, language == "HLSL" ? "frac(" : "fract(");
        }
    }

    [TestMethod]
    public void AffineShaderLayoutRoundTripsUvsAndKeepsImageAndParameterSlotsSeparate()
    {
        var mask = DrawingImage.FromRgba32(3, 2, new byte[24]);
        var effect = new MaskEffect(.75, mask);
        var data = new float[32];
        var element = new Rect(7, 11, 144, 112);
        foreach (var linear in new[] { DrawingTransform.Rotation(Math.PI / 6), DrawingTransform.Rotation(Math.PI / 2),
            DrawingTransform.Skew(.24, .08), DrawingTransform.Scaling(-1, 1) })
        {
            var transform = DrawingTransform.Translation(121, 95).Concat(linear);
            DrawingShaderLayout.Write(data, effect, element, transform, -4, 13, 256);
            Assert.AreEqual(256f, data[3]);
            Assert.AreEqual(3f, data[18]);
            Assert.AreEqual(2f, data[19]);
            Assert.AreEqual(.75f, data[28]);
            foreach (var (u, v) in new[] { (0d, 0d), (1d, 1d), (.25, .6) })
            {
                var expected = transform.TransformPoint(new Point(element.X + u * element.Width, element.Y + v * element.Height));
                double x = expected.X + 4 - data[8], y = expected.Y - 13 - data[9];
                Assert.AreEqual(x, u * data[4] + v * data[6], .0001);
                Assert.AreEqual(y, u * data[5] + v * data[7], .0001);
                Assert.AreEqual(u, x * data[12] + y * data[14], .00001);
                Assert.AreEqual(v, x * data[13] + y * data[15], .00001);
            }
        }
    }

    private sealed class Custom(DrawingShader shader, float[] data, DrawingImage?[] images)
        : DrawingShaderEffect(shader, data, images)
    {
        protected override DrawingShaderEffect WithValues(ReadOnlySpan<float> values)
            => new Custom(Shader, values.ToArray(), Images.ToArray());
    }

    [TestMethod]
    public void InputsAreImmutableAndCountsAreEnforced()
    {
        var programs = new Dictionary<string, string> { ["SkSL"] = "original" };
        var description = new DrawingShader("Sample", 1, 1, programs);
        var numbers = new[] { 1f };
        var images = new DrawingImage?[1];
        var effect = new Custom(description, numbers, images);
        numbers[0] = 2;
        images[0] = DrawingImage.FromRgba32(1, 1, new byte[4]);
        programs.Clear();
        Assert.AreEqual("original", effect.Sources["SkSL"]);
        Assert.AreEqual(1f, effect.Values[0]);
        Assert.IsNull(effect.Images[0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingShader("a", 65, 0, programs));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingShader("b", 0, 4, programs));
        Assert.ThrowsExactly<ArgumentException>(() => new Custom(description, [], images));
        Assert.ThrowsExactly<ArgumentException>(() => new Custom(description, numbers, []));
    }

    [TestMethod]
    public void GeneratedProgramsHaveFiveTargetsAndShareDescriptions()
    {
        DrawingShaderEffect[] effects = [new BlurEffect(), new DissolveEffect(), new FunctionEffect(), new GrayEffect(),
            new MaskEffect(), new SplitEffect(), new ThresholdEffect(), new WaveEffect()];
        foreach (var effect in effects)
        {
            CollectionAssert.AreEquivalent(new[] { "GLSL330", "GLSLES300", "SkSL", "HLSL", "MSL" }, effect.Sources.Keys.ToArray());
            Assert.AreEqual(.5f, effect.Values[0]);
        }
        Assert.AreSame(effects[7].Shader, new WaveEffect(amount: .25).Shader);
    }

    [TestMethod]
    public void TransitionAndBoundsPreserveInputs()
    {
        var mask = DrawingImage.FromRgba32(1, 1, new byte[4]);
        var a = new MaskEffect(.25, mask) { Padding = new Thickness(1, 2, 3, 4) };
        var b = new MaskEffect(.75, mask) { Padding = a.Padding };
        var mid = new TransitionProbe().Midpoint(a, b);
        Assert.AreSame(a.Shader, mid.Shader);
        Assert.AreEqual(.875f, new TransitionProbe().Midpoint(a, b, 1.25).Values[0]);
        Assert.AreEqual(.125f, new TransitionProbe().Midpoint(a, b, -.25).Values[0]);
        Assert.AreSame(mask, mid.Images[0]);
        Assert.AreEqual(.5f, mid.Values[0]);
        Assert.AreEqual(a.Padding, mid.Padding);
        var handler = BuiltInDrawingEffectHandlers.Create().Resolve(mid);
        Assert.IsTrue(handler.TryExpandBounds(mid, new Rect(0, 0, 20, 10), out var bounds));
        Assert.AreEqual(new Rect(-1, -2, 24, 16), bounds);
    }

    [TestMethod]
    public void UnsupportedContextDoesNotRequireLayerResources()
    {
        var effect = new WaveEffect();
        var context = new DrawingShapePerformanceTests.ProbeContext();
        using var state = BuiltInDrawingEffectHandlers.Create().Resolve(effect)
            .Push(effect, context, 0, new Rect(0, 0, 100, 100));
        Assert.IsNotNull(state);
    }
}
