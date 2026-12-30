using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
#if MXUI_WINDOWS_LOCALE_WIN2D
using Graphics.Win2D.Tests;
using Backend = MicroSugar.Mxui.Rendering.Win2D.Win2DGpuDrawingBackend;
#else
using Graphics.Direct2D.Tests;
using Backend = MicroSugar.Mxui.Rendering.Direct2D.Direct2DGpuDrawingBackend;
#endif

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class WindowsShaderTests
{
    private const int W = 256, H = 192;
    private static DrawingImage Input(int width, int height, bool mask)
    {
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int n = (y * width + x) * 4;
            byte v = (byte)((17 * x + 31 * y) & 255);
            pixels[n] = mask ? v : (byte)x;
            pixels[n + 1] = mask ? v : (byte)y;
            pixels[n + 2] = mask ? v : (byte)((x + y) / 2);
            pixels[n + 3] = 255;
        }
        return DrawingImage.FromRgba32(width, height, pixels);
    }


    private sealed class Broken(string language) : DrawingShaderEffect(new DrawingShader("BadWindowsTest", 0, 0,
        new Dictionary<string, string> { [language] = "invalid shader" }), [])
    {
        protected override DrawingShaderEffect WithValues(ReadOnlySpan<float> values) => this;
    }

    // The opaque input is a linear ramp. Linear sampling at a horizontal offset
    // is analytic, including the transparent region outside the source.
    private static void Compare(byte[] pixels, string shader, double amount)
    {
        int max = 0;
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            double alpha = 255;
            double red = x, green = y, blue = (x + y) / 2;
            double mask = ((17 * x + 31 * y) & 255) / 255.0;
            double Sample(double offset, int channel)
            {
                double p = x + offset;
                if (p < -.5 || p > W - .5) return 0;
                p = Math.Clamp(p, 0, W - 1);
                int left = (int)p;
                return channel switch
                {
                    0 => p,
                    1 => y,
                    2 => (left + y) / 2 + ((left + y) % 2) * (p - left),
                    _ => 255
                };
            }
            switch (shader)
            {
                case "Gray":
                    double gray = .299 * red + .587 * green + .114 * blue;
                    red += (gray - red) * amount;
                    green += (gray - green) * amount;
                    blue += (gray - blue) * amount;
                    break;
                case "Mask":
                case "Dissolve":
                    double t = Math.Clamp((mask - amount + .04) / .08, 0, 1);
                    double k = shader == "Mask" ? 1 + amount * (mask - 1) : t * t * (3 - 2 * t);
                    red *= k; green *= k; blue *= k; alpha *= k;
                    break;
                case "Wave":
                    double dx = .035 * amount * W * Math.Sin((y + .5) * 25 / H);
                    red = Sample(dx, 0); green = Sample(dx, 1); blue = Sample(dx, 2); alpha = Sample(dx, 3);
                    break;
                case "Split":
                    red = Sample(.03 * amount * W, 0);
                    blue = Sample(-.03 * amount * W, 2);
                    break;
                case "Threshold":
                    if (red < amount * 255) red = green = blue = 0;
                    break;
                case "Function":
                    red += (255 - red * 2) * amount;
                    green += (255 - green * 2) * amount;
                    blue += (255 - blue * 2) * amount;
                    break;
                case "Blur":
                    red = green = blue = alpha = 0;
                    for (int i = -2; i <= 2; i++)
                    {
                        red += Sample(i * amount, 0) / 5;
                        green += Sample(i * amount, 1) / 5;
                        blue += Sample(i * amount, 2) / 5;
                        alpha += Sample(i * amount, 3) / 5;
                    }
                    break;
                default: throw new ArgumentException(shader);
            }
            int index = (W * y + x) * 4;
            void Check(int c, double expected) => max = Math.Max(max, Math.Abs(pixels[index + c] - (int)Math.Round(expected)));
            Check(0, red); Check(1, green); Check(2, blue); Check(3, alpha);
        }
        Console.WriteLine($"{shader} {amount} max={max}");
        Assert.IsTrue(max <= 3, shader);
    }

    [TestMethod]
    public void ShaderLayers()
    {
        var source = Input(W, H, false);
        var mask = Input(W, H, true);
        var samples = new List<RenderPerformanceSample>();
        using var subscription = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (!sample.Stage.StartsWith("Effects.Shader.")) return;
            Console.WriteLine($"{sample.Stage} {sample.Subject} {sample.Elapsed.TotalMilliseconds:F2}ms");
            samples.Add(sample);
        });
        byte[] Draw(DrawingShaderEffect? effect, bool nested = false, long budget = 8 << 20,
            DrawingTransform? transform = null, DrawingImage? content = null)
        {
            using var device = new Direct3D11Device();
            IGpuSurfaceLease? output = null;
            using var backend = new Backend((lease, _) => output = lease, device);
            double scale = nested ? 1.5 : 1;
            var rect = transform.HasValue ? new Rect(0, 0, 96, 64) : new Rect(0, 0, W / scale, H / scale);
            using (var session = backend.BeginGpuDraw(new RenderSurfaceInfo(new Size(W / scale, H / scale), W, H, scale, 1, 1), new(1, TimeSpan.Zero, TimeSpan.Zero)))
            {
                var context = session.Context;
                if (transform is { } matrix) context.ConcatTransform(matrix);
                var shaders = (IShaderEffectLayerDrawingContext)context;
                Assert.IsTrue(shaders.SupportsShaderEffects);
                if (nested) ((IPathClipDrawingContext)context).ClipPath(new DrawingPathBuilder().AddRoundedRectangle(rect, 24).Build());
                using var outer = nested ? shaders.PushShaderEffect(new GrayEffect(.5f), rect, rect, budget) : null;
                using var inner = effect == null ? null : shaders.PushShaderEffect(effect, rect, nested ? new Rect(-4,-4,rect.Width+8,rect.Height+8) : rect, budget);
                ((IImageDrawingContext)context).DrawImage(content ?? source, new Rect(0, 0, content?.PixelWidth ?? W, content?.PixelHeight ?? H), rect);
            }
            var pixels = GpuPixelProbe.Read(device, output!);
            for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            return pixels;
        }
        DrawingShaderEffect[] Cases(float amount) => [new GrayEffect(amount), new MaskEffect(amount, mask),
            new WaveEffect(amount), new SplitEffect(amount), new DissolveEffect(amount, mask),
            new ThresholdEffect(amount), new FunctionEffect(amount), new BlurEffect(amount)];
        var original = Draw(null);
        var first = Cases(.25f);
        var next = Cases(.75f);
        for (int i = 0; i < first.Length; i++)
        {
            var a = Draw(first[i]);
            var b = Draw(next[i]);
            Compare(a, first[i].Shader.Name, .25);
            Compare(b, first[i].Shader.Name, .75);
            Assert.IsFalse(a.SequenceEqual(b), first[i].Shader.Name);
            Assert.IsTrue(a.SequenceEqual(Draw(first[i])), "Device recreation");
            var folder = Environment.GetEnvironmentVariable("MXUI_SHADER_OUTPUT");
            if (!string.IsNullOrEmpty(folder))
            {
                File.WriteAllBytes(Path.Combine(folder, first[i].GetType().Name+"25.rgba"), a);
                File.WriteAllBytes(Path.Combine(folder, first[i].GetType().Name+"75.rgba"), b);
            }
        }
        Assert.AreEqual(8, samples.Count(s => s.Stage == "Effects.Shader.Compile"));
        Assert.IsFalse(original.SequenceEqual(Draw(new ShaderMathEffect())));
#if !MXUI_WINDOWS_LOCALE_WIN2D
        using (var device = new Direct3D11Device())
        {
            IGpuSurfaceLease? hdr = null;
            using var backend = new Backend((lease, _) => hdr = lease, device, colorSpace: GpuColorSpace.ExtendedLinearSrgb);
            var rect = new Rect(0, 0, 32, 32);
            using (var session = backend.BeginGpuDraw(new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1), new(1, TimeSpan.Zero, TimeSpan.Zero)))
            {
                using var state = ((IShaderEffectLayerDrawingContext)session.Context).PushShaderEffect(new FunctionEffect(.75f), rect, rect, 1 << 20);
                session.Context.FillRectangle(rect, new MicroSugar.Mxui.Media.Color(255, 64, 128, 192));
            }
            var linear = GpuPixelProbe.Read(device, hdr!, GpuPixelFormat.Rgba16Float);
            for (int i = 0; i < 3; i++)
            {
                double value = .75 - .5 * (64 + 64 * i) / 255;
                double expected = Math.Pow((value + .055) / 1.055, 2.4);
                Assert.IsTrue(Math.Abs((double)BitConverter.ToHalf(linear, (16 * 32 + 16) * 8 + i * 2) - expected) < .01);
            }
        }
#endif
        var clipped = Draw(new MaskEffect(.75f, Input(128, 96, true)) { Padding = new Thickness(4) }, true);
        Assert.AreEqual((byte)0, clipped[3]);
        Assert.IsTrue(clipped.Where((_, i) => i % 4 == 3).Any(a => a > 0 && a < 255));
        // Compare a transformed shader layer against a pre-rendered, then transformed image.
        // A smooth ramp keeps interpolation error distinguishable from incorrect UV coordinates.
        var ramp = new byte[96 * 64 * 4];
        for (int i = 0; i < ramp.Length; i += 4)
        {
            ramp[i] = (byte)(2 * (i / 4 % 96));
            ramp[i + 1] = (byte)(3 * (i / 4 / 96));
            ramp[i + 2] = 140;
            ramp[i + 3] = 180;
        }
        var translucent = DrawingImage.FromRgba32(96, 64, ramp);
        var basis = new DrawingTransform[] { DrawingTransform.Rotation(Math.PI / 6), DrawingTransform.Rotation(Math.PI / 2),
            DrawingTransform.Skew(.27, -.12), DrawingTransform.Scaling(-1, 1) };
        foreach (var shader in new DrawingShaderEffect[] { new MaskEffect(.8f, translucent), new WaveEffect(.75f) })
        {
            var flat = Draw(shader, transform: DrawingTransform.Identity, content: translucent);
            var buffer = new byte[ramp.Length];
            for (int y = 0; y < 64; y++)
                Array.Copy(flat, y * W * 4, buffer, y * 96 * 4, 96 * 4);
            for (int i = 0; i < buffer.Length; i += 4)
            {
                int alpha = buffer[i + 3];
                if (alpha == 0) continue;
                for (int c = i; c < i + 3; c++) buffer[c] = (byte)Math.Min(255, (buffer[c] * 255 + alpha / 2) / alpha);
            }
            var baked = DrawingImage.FromRgba32(96, 64, buffer);
            foreach (var m in basis)
            {
                var matrix = new DrawingTransform(m.M11, m.M12, m.M21, m.M22,
                    128 - 48 * m.M11 - 32 * m.M21, 96 - 48 * m.M12 - 32 * m.M22);
                var actual = Draw(shader, transform: matrix, content: translucent);
                var expected = Draw(null, transform: matrix, content: baked);
                int max = 0, count = 0;
                for (int y = 6; y < 58; y++)
                for (int x = 6; x < 90; x++)
                {
                    var point = matrix.TransformPoint(new Point(x + .5, y + .5));
                    int offset = ((int)point.Y * W + (int)point.X) * 4;
                    for (int c = offset; c < offset + 4; c++) max = Math.Max(max, Math.Abs(actual[c] - expected[c]));
                    if (actual[offset + 3] > 0) count++;
                }
                Console.WriteLine($"{shader.Shader.Name} affine max={max} pixels={count}");
                Assert.IsTrue(count == 84 * 52 && max <= 3, shader.Shader.Name);
            }
        }
        foreach (string language in new[] { "HLSL", "Other" })
            for (int i = 0; i < 2; i++) Assert.IsTrue(original.SequenceEqual(Draw(new Broken(language))));
        Assert.AreEqual(1, samples.Count(s => s.Stage == "Effects.Shader.CompileFailed"));
        Assert.AreEqual(1, samples.Count(s => s.Stage == "Effects.Shader.MissingVariant"));
        Assert.IsTrue(original.SequenceEqual(Draw(first[0], budget: 16)));
    }
}
