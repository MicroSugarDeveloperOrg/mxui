using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.WinForms.Rendering;
using Brushes = MicroSugar.Mxui.Media.Brushes;
using Colors = MicroSugar.Mxui.Media.Colors;
using Size = MicroSugar.Mxui.Size;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class DrawingDpiRoundTripRasterTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, DataRow(SecondEngine.On, false), DataRow(SecondEngine.On, true)]
    public void ReturningToADensityRestoresTextCornersEffectsAndShadowPixels(bool skia, bool dark)
    {
        using var surface = new Surface(skia, dark);
        var reference = new Dictionary<double, byte[]>();
        // The same scene, renderer, layout owner, path cache, and effect cache stay live.
        // Density changes do NOT imply a graphics-device/generation change.
        foreach (var dpi in new[] { 1d, 1.25d, 1.5d, 2d, 1.5d, 1d, 2d, 1.25d })
        {
            surface.Resize(dpi); surface.Paint(); surface.Paint();
            Assert.AreEqual(new Size(1100, 800), surface.Scene.LayoutRect.Size);
            var pixels = surface.Pixels();
            if (reference.TryGetValue(dpi, out var expected))
            {
                if (!expected.AsSpan().SequenceEqual(pixels))
                {
                    SaveDensityMismatch(surface, expected, pixels, skia, dark, dpi);
                    Assert.Fail("Returning to the same density changed static text/chrome/effect pixels: " + dpi);
                }
            }
            else reference.Add(dpi, pixels);
        }
        var enabled = surface.Pixels();
        surface.Scene.RoundedCornersEnabled = false; surface.Scene.EffectsEnabled = false; surface.Paint();
        Assert.IsFalse(enabled.AsSpan().SequenceEqual(surface.Pixels()), "The appearance switches must actually change the rendered ink.");
        surface.Scene.RoundedCornersEnabled = true; surface.Scene.EffectsEnabled = true; surface.Paint(); surface.Paint();
        var restored = surface.Pixels();
        if (!enabled.AsSpan().SequenceEqual(restored))
        {
            var prefix = Path.Combine(TestContext.TestRunResultsDirectory!, $"{(skia ? "skia" : "gdi")}-{dark}-gates");
            surface.Bitmap.Save(prefix + "-actual.png", ImageFormat.Png); TestContext.AddResultFile(prefix + "-actual.png");
            using var expectedBitmap = new Bitmap(surface.Bitmap.Width, surface.Bitmap.Height, PixelFormat.Format32bppPArgb);
            var data = expectedBitmap.LockBits(new Rectangle(0, 0, expectedBitmap.Width, expectedBitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { for (var row = 0; row < expectedBitmap.Height; row++) Marshal.Copy(enabled, row * expectedBitmap.Width * 4, data.Scan0 + row * data.Stride, expectedBitmap.Width * 4); }
            finally { expectedBitmap.UnlockBits(data); }
            expectedBitmap.Save(prefix + "-expected.png", ImageFormat.Png); TestContext.AddResultFile(prefix + "-expected.png");
            var count = 0; var left = surface.Bitmap.Width; var top = surface.Bitmap.Height; var right = 0; var bottom = 0; var maximum = 0;
            for (var index = 0; index < enabled.Length; index += 4)
            {
                var changed = false;
                for (var channel = 0; channel < 4; channel++) { var difference = Math.Abs(enabled[index + channel] - restored[index + channel]); maximum = Math.Max(maximum, difference); changed |= difference != 0; }
                if (!changed) continue;
                count++; var x = index / 4 % surface.Bitmap.Width; var y = index / 4 / surface.Bitmap.Width;
                left = Math.Min(left, x); top = Math.Min(top, y); right = Math.Max(right, x); bottom = Math.Max(bottom, y);
            }
            Assert.Fail($"Re-enabling appearance changed {count} pixels, maximum channel delta {maximum}, bounds {left},{top}-{right},{bottom}.");
        }
        TestContext.WriteLine($"{(skia ? "Skia" : "GDI")}, {(dark ? "dark" : "light")}: 100/125/150/200% density round trip; unchanged 1100x800 DIP viewport; exact byte equality on return, including appearance gate restoration. Offscreen pixels, not display FPS.");
    }

    private void SaveDensityMismatch(Surface surface, byte[] expected, byte[] actual, bool skia, bool dark, double dpi)
    {
        var prefix = Path.Combine(TestContext.TestRunResultsDirectory!, $"{(skia ? "skia" : "gdi")}-{dark}-dpi{dpi}");
        var returnedPath = prefix + "-return.png";
        surface.Bitmap.Save(returnedPath, ImageFormat.Png);
        TestContext.AddResultFile(returnedPath);

        var width = surface.Bitmap.Width;
        var height = surface.Bitmap.Height;
        var firstPath = prefix + "-first.png";
        using var first = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        var data = first.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            for (var row = 0; row < height; row++)
                Marshal.Copy(expected, row * width * 4, data.Scan0 + row * data.Stride, width * 4);
        }
        finally { first.UnlockBits(data); }
        first.Save(firstPath, ImageFormat.Png);
        TestContext.AddResultFile(firstPath);

        var changedPixels = 0;
        var left = width;
        var top = height;
        var right = -1;
        var bottom = -1;
        var channelMaxima = new int[4];
        for (var offset = 0; offset < expected.Length; offset += 4)
        {
            var changed = false;
            for (var channel = 0; channel < 4; channel++)
            {
                var delta = Math.Abs(expected[offset + channel] - actual[offset + channel]);
                channelMaxima[channel] = Math.Max(channelMaxima[channel], delta);
                changed |= delta != 0;
            }
            if (!changed) continue;
            var x = offset / 4 % width;
            var y = offset / 4 / width;
            changedPixels++;
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x);
            bottom = Math.Max(bottom, y);
        }

        var summary = FormattableString.Invariant(
            $"{(skia ? "Skia" : "GDI")} {(dark ? "dark" : "light")} at {dpi * 100:0}%, {width}x{height}. {changedPixels} physical pixels differ. Inclusive bounds {left},{top}-{right},{bottom}. Maximum premultiplied BGRA channel deltas {string.Join(",", channelMaxima)}.");
        var summaryPath = prefix + "-diff.txt";
        File.WriteAllText(summaryPath, summary + Environment.NewLine);
        TestContext.AddResultFile(summaryPath);
        TestContext.WriteLine(summary);
    }

    private sealed class Surface : IDisposable, IRenderSurface, IDrawingSurfaceFeature
    {
        public DrawingScene Scene { get; } = new(null);
        public Bitmap Bitmap { get; private set; } = null!;
        public RenderSurfaceInfo Info { get; private set; } = null!;
        public bool IsAvailable => true;
        private Graphics _graphics = null!;
        private readonly object _layoutOwner = new();
        private readonly GdiPathCache _paths = new();
        private readonly DrawingRasterEffectCache _effects = new();
        private readonly IRenderSurfaceRenderer _renderer;
        private long _frame;
        public Surface(bool skia, bool dark)
        {
            Scene.Background = dark ? Brushes.Black : Brushes.White;
            var text = new DrawingStack { Spacing = 12 };
            text.Children.Add(new DrawingTextBlock { Theme = null, Text = "Aa 中文 · DPI round trip", FontSize = 18,
                FontFamily = MicroSugar.Mxui.Typography.FontFamily.System, Foreground = dark ? Brushes.White : Brushes.Black });
            text.Children.Add(new DrawingTextBlock { Theme = null, Text = "文字、圆角、内外阴影与滤镜", FontSize = 14,
                FontFamily = MicroSugar.Mxui.Typography.FontFamily.System, Foreground = dark ? Brushes.White : Brushes.Black });
            Scene.Content = new DrawingBorder { Theme = null, Width = 360, Height = 160, Margin = new Thickness(48), Padding = new Thickness(20),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(18),
                ClipToBounds = false, BorderThickness = 1, BorderBrush = Brushes.Blue, Background = dark ? Brushes.DarkGray : Brushes.LightGray,
                Effects = new DrawingEffectChain(new DrawingOpacityEffect(.85)),
                BoxShadow = new(new DrawingBoxShadow(4, 6, 12, color: Colors.Blue), new DrawingBoxShadow(0, 2, 8, 0, Colors.Black, true)),
                Child = text };
            _renderer = skia ? Scene.CreateRenderer().UseSecondEngine() : Scene.CreateRenderer();
            Allocate(1); _renderer.Attach(this); _renderer.Resize(Info); Scene.OnLoaded();
        }
        private void Allocate(double dpi)
        {
            Info = new(new Size(1100, 800), (int)(1100 * dpi), (int)(800 * dpi), dpi, 1);
            Bitmap = new(Info.PixelWidth, Info.PixelHeight, PixelFormat.Format32bppPArgb);
            _graphics = Graphics.FromImage(Bitmap);
        }
        public void Resize(double dpi)
        { _graphics.Dispose(); Bitmap.Dispose(); Allocate(dpi); _renderer.Resize(Info); }
        public void Paint() => _renderer.Render(new(++_frame, TimeSpan.Zero, TimeSpan.Zero));
        public byte[] Pixels()
        {
            var pixels = new byte[checked(Bitmap.Width * Bitmap.Height * 4)];
            var data = Bitmap.LockBits(new Rectangle(0, 0, Bitmap.Width, Bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try { for (var row = 0; row < Bitmap.Height; row++) Marshal.Copy(data.Scan0 + row * data.Stride, pixels, row * Bitmap.Width * 4, Bitmap.Width * 4); }
            finally { Bitmap.UnlockBits(data); }
            return pixels;
        }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw()
        {
            // This fixture requests complete frames, without a retained-damage
            // contract. Match the native software host's background erase instead
            // of accumulating AA coverage along the transparent bitmap perimeter.
            _graphics.Clear(Color.Transparent);
            return new WinFormsDrawingSession(_graphics, Info, _layoutOwner, () => { }, _effects, pathCache: _paths);
        }
        public void Dispose()
        { _renderer.Detach(); Scene.Dispose(); _paths.Dispose(); _graphics.Dispose(); Bitmap.Dispose(); }
    }
}
