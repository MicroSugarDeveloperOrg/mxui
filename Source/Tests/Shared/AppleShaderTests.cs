using Metal;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Metal;
using Microsoft.VisualStudio.TestTools.UnitTesting;
#if IOS
using iOS.Render.Tests;
#else
using macOS.Render.Tests;
#endif

internal static class AppleShaderTests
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

    private sealed class Broken() : DrawingShaderEffect(new DrawingShader("BadMetalTest", 0, 0,
        new Dictionary<string, string> { ["MSL"] = "invalid shader" }), [])
    {
        protected override DrawingShaderEffect WithValues(ReadOnlySpan<float> values) => this;
    }

    internal static void Run()
    {
        var device = MTLDevice.SystemDefault!;
        var source = Input(W, H, false);
        var mask = Input(W, H, true);
        using var backend = new MetalDrawingBackend(device, 64L << 20, a => a(), () => { }, ex => throw ex);
        var output = backend.CreateTarget(new Rect(0, 0, W, H));
        byte[] Draw(DrawingShaderEffect? effect, bool nested = false, DrawingTransform? transform = null, DrawingImage? input = null)
        {
            double scale = nested ? 1.5 : 1;
            var rect = new Rect(0, 0, W / scale, H / scale);
            var info = new RenderSurfaceInfo(new Size(rect.Width, rect.Height), W, H, scale, 1);
            using var frame = backend.Offscreen(output.Texture.Native);
            using (var drawing = backend.BeginDraw(info, new AppleMetalGlyphRasterizer(), new object()))
            {
                var context = (MetalDrawingSession)drawing.Context;
                if (nested) context.ClipPath(new DrawingPathBuilder().AddRoundedRectangle(rect, 24).Build());
                using var outer = nested ? context.PushShaderEffect(new GrayEffect(0.5f), rect, rect, 8 << 20) : null;
                if (transform is { } matrix) context.ConcatTransform(matrix);
                if (input is not null) rect = new Rect(0, 0, input.PixelWidth, input.PixelHeight);
                var padding = effect?.Padding ?? default;
                var layer = new Rect(-padding.Left, -padding.Top, rect.Width + padding.Left + padding.Right,
                    rect.Height + padding.Top + padding.Bottom);
                using var inner = effect is null ? null : context.PushShaderEffect(effect, rect, layer, 8 << 20);
                var image = input ?? source;
                context.DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight), rect);
            }
            var command = frame.PrepareExternalEncoding();
            using var buffer = device.CreateBuffer(W * H * 4, MTLResourceOptions.StorageModeShared)!;
            using (var blit = command.BlitCommandEncoder!)
            {
                blit.CopyFromTexture(backend.Root!.Texture.Native, 0, 0, new MTLOrigin(0,0,0),
                    new MTLSize(W,H,1), buffer, 0, W*4, W*H*4);
                blit.EndEncoding();
            }
            frame.Commit();
            Assert.AreEqual(MTLCommandBufferStatus.Completed, command.Status);
            var pixels = new byte[W * H * 4];
            System.Runtime.InteropServices.Marshal.Copy(buffer.Contents, pixels, 0, pixels.Length);
            for (int i = 0; i < pixels.Length; i += 4) (pixels[i],pixels[i+2]) = (pixels[i+2],pixels[i]);
            return pixels;
        }
        DrawingShaderEffect[] Cases(float a) => [new BlurEffect(a),new DissolveEffect(a, mask),new FunctionEffect(a),
            new GrayEffect(a),new MaskEffect(a, mask),new SplitEffect(a),new ThresholdEffect(a),new WaveEffect(a)];
        var first = Cases(.25f);
        var next = Cases(.75f);
        for (int i = 0; i < first.Length; i++)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            Assert.IsNull(backend.ShaderPipeline(first[i], out var pending));
            Assert.IsTrue(pending);
            Assert.IsTrue(SpinWait.SpinUntil(() => backend.ShaderPipeline(first[i]) != null, 5000));
            Console.WriteLine($"{first[i].GetType().Name} ready {timer.Elapsed.TotalMilliseconds:F2} ms");
            Assert.AreSame(backend.ShaderPipeline(first[i], out pending),backend.ShaderPipeline(next[i]));
            Assert.IsFalse(pending);
            var a = Draw(first[i]);
            var b = Draw(next[i]);
            Assert.IsFalse(a.SequenceEqual(b));
            var folder = Environment.GetEnvironmentVariable("MXUI_SHADER_OUTPUT");
            if (!string.IsNullOrEmpty(folder))
            {
                File.WriteAllBytes(Path.Combine(folder, first[i].GetType().Name+"25.rgba"),a);
                File.WriteAllBytes(Path.Combine(folder, first[i].GetType().Name+"75.rgba"),b);
            }
        }
        var clipped = Draw(new MaskEffect(.75f, Input(128,96,true)) { Padding = new Thickness(4) }, true);
        Assert.AreEqual((byte)0, clipped[3]);
        Assert.IsTrue(clipped.Where((_,i)=>i%4==3).Any(a=>a>0 && a<255));
        CheckTransforms((m, fx, img) => Draw(fx, transform: m, input: img));
        var broken = new Broken();
        var previous = Console.Error;
        using var diagnostics = new StringWriter();
        var sink = TextWriter.Synchronized(diagnostics);
        try
        {
            Console.SetError(sink);
            var original = Draw(broken);
            Assert.IsTrue(original.SequenceEqual(Draw(new GrayEffect(0))));
            string Messages() { lock (sink) return diagnostics.ToString(); }
            Assert.IsTrue(SpinWait.SpinUntil(() => Messages().Contains("Metal shader BadMetalTest:"), 5000));
            Assert.IsTrue(original.SequenceEqual(Draw(broken)));
            Assert.IsNull(backend.ShaderPipeline(broken, out var stillPending));
            Assert.IsFalse(stillPending, "A failed shader must not retain a snapshot painter.");
            Assert.AreEqual(2, Messages().Split("Metal shader BadMetalTest:").Length);
        }
        finally { Console.SetError(previous); }
        backend.ReleaseTarget(output);

        // A new backend for the same physical device must get its own program.
        using var recreated = new MetalDrawingBackend(device, 64L << 20, a => a(), () => { }, ex => throw ex);
        Assert.IsNull(recreated.ShaderPipeline(first[0]));
        Assert.IsTrue(SpinWait.SpinUntil(() => recreated.ShaderPipeline(first[0]) != null, 5000));
        Assert.AreNotSame(backend.ShaderPipeline(first[0]), recreated.ShaderPipeline(first[0]));
    }

    private static void CheckTransforms(Func<DrawingTransform, DrawingShaderEffect?, DrawingImage, byte[]> render)
    {
        const int w = 144, h = 112;
        static DrawingImage Gradient(bool mask)
        {
            var pixels = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                int x = i % w, y = i / w;
                pixels[4 * i] = (byte)(mask ? 20 + x + y / 2 : x + 32);
                pixels[4 * i + 1] = (byte)(y + 48);
                pixels[4 * i + 2] = (byte)(x / 2 + y);
                pixels[4 * i + 3] = 255;
            }
            return DrawingImage.FromRgba32(w, h, pixels);
        }

        var content = Gradient(false);
        DrawingShaderEffect[] effects = [new MaskEffect(.75f, Gradient(true)) { Padding = new Thickness(5) },
            new WaveEffect(.75f) { Padding = new Thickness(5) }];
        foreach (var effect in effects)
        {
            // Re-upload the untransformed reference as straight RGBA, not premultiplied RGBA.
            var reference = render(DrawingTransform.Identity, effect, content);
            var pixels = new byte[w * h * 4];
            for (int y = 0; y < h; y++) Array.Copy(reference, y * W * 4, pixels, y * w * 4, w * 4);
            for (int j = 0; j < pixels.Length; j += 4)
            {
                int alpha = pixels[j + 3];
                if (alpha == 0) continue;
                for (int c = 0; c < 3; c++)
                    pixels[j + c] = (byte)Math.Min(255, (pixels[j + c] * 255 + alpha / 2) / alpha);
            }
            var filtered = DrawingImage.FromRgba32(w, h, pixels);
            foreach (var (name, transform) in new[] {
                ("30", DrawingTransform.Rotation(Math.PI / 6)), ("90", new DrawingTransform(0, 1, -1, 0, 0, 0)),
                ("skew", DrawingTransform.Skew(.24, .08)), ("flip", DrawingTransform.Scaling(-1, 1)) })
            {
                var m = DrawingTransform.Translation(W / 2, H / 2).Concat(transform)
                    .Concat(DrawingTransform.Translation(-w / 2, -h / 2));
                var actual = render(m, effect, content);
                var expected = render(m, null, filtered);
                double det = m.M11 * m.M22 - m.M12 * m.M21;
                int max = 0, count = 0;
                for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    double a = x + .5 - m.OffsetX, b = y + .5 - m.OffsetY;
                    double u = (a * m.M22 - b * m.M21) / det, v = (b * m.M11 - a * m.M12) / det;
                    double sx = u + (effect is WaveEffect ? w * .035 * .75 * Math.Sin(v / h * 25) : 0);
                    // Same 1.5 pixel antialiasing exclusion as the GL and Skia probes.
                    if (Math.Min(Math.Min(u, w - u), Math.Min(v, h - v)) <= 1.5 || Math.Min(sx, w - sx) <= 1.5) continue;
                    count++;
                    int offset = 4 * (y * W + x);
                    for (int c = 0; c < 4; c++)
                        max = Math.Max(max, Math.Abs(actual[offset + c] - expected[offset + c]));
                }
                Console.WriteLine($"Affine {effect.GetType().Name} {name} count={count} max={max}");
                Assert.IsTrue(count > 14000 && max <= 3);
            }
        }
    }
}
