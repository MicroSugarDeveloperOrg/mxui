using MicroSugar.Mxui;
using MicroSugar.Mxui.ContractTests;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

// ?text=canvas|webgl2|skia&colorFilters at device scale 1. Uses a pixel-effect capture layer
// around each ColorFilterPixelContract case to read back the composited 16x16 result before
// the browser discards the drawing buffer, and checks argument validation.
internal sealed class BrowserColorFilters : DrawingElement
{
    protected override Size MeasureOverride(Size available) => new(ColorFilterPixelContract.Size, ColorFilterPixelContract.Size);

    protected override void OnDraw(IDrawingContext context)
    {
        try
        {
            var colorFilters = context as IColorFilterLayerDrawingContext
                ?? throw new InvalidOperationException(context.GetType().FullName + " lacks IColorFilterLayerDrawingContext.");
            var pixels = (IPixelEffectLayerDrawingContext)context;
            var full = new Rect(0, 0, ColorFilterPixelContract.Size, ColorFilterPixelContract.Size);

            // Argument validation
            var grayscale = DrawingColorMatrix.Grayscale(1.0);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushColorMatrix(grayscale, (DrawingColorInterpolation)99, full, 1 << 20));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushColorMatrix(grayscale, DrawingColorInterpolation.Srgb, full, 0));
            Assert.ThrowsExactly<ArgumentNullException>(() => colorFilters.PushComponentTransfer(null!, DrawingColorInterpolation.Srgb, full, 1 << 20));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushComponentTransfer(ColorFilterPixelContract.Transfer, (DrawingColorInterpolation)99, full, 1 << 20));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushComponentTransfer(ColorFilterPixelContract.Transfer, DrawingColorInterpolation.Srgb, full, -1));

            for (int index = 0; index < ColorFilterPixelContract.Count; index++)
            {
                using var saved = context.Save();
                var check = new Check(index);
                using (pixels.PushPixelEffect(check, full, 16L << 20))
                    ColorFilterPixelContract.Draw(context, index);
                Assert.IsTrue(check.Verified);
            }
            Console.WriteLine("C462_COLORFILTER_PASS " + context.GetType().FullName);
        }
        catch (Exception error)
        {
            Console.WriteLine("C462_COLORFILTER_FAIL " + error);
            throw;
        }
    }

    private sealed class Check(int index) : DrawingPixelEffect
    {
        internal bool Verified { get; private set; }

        protected override void Process(DrawingPixelEffectContext context)
        {
            const int size = ColorFilterPixelContract.Size;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int from = (y * context.PixelWidth + x) * 4, to = (y * size + x) * 4;
                int alpha = rgba[to + 3] = context.Source[from + 3];
                if (alpha == 0) continue;
                for (int c = 0; c < 3; c++)
                    rgba[to + c] = (byte)Math.Min(255, (context.Source[from + c] * 255 + alpha / 2) / alpha);
            }
            ColorFilterPixelContract.Check(rgba, index);
            Verified = true;
        }
    }
}
