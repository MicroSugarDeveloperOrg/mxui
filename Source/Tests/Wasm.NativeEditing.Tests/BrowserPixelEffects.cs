using MicroSugar.Mxui;
using MicroSugar.Mxui.ContractTests;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

// ?text=canvas|webgl2|skia&pixels at device scale 1. A second effect reads back
// the composited result before the browser can discard the drawing buffer.
internal sealed class BrowserPixelEffects : DrawingElement
{
    protected override Size MeasureOverride(Size available) => new(16, 16);

    protected override void OnDraw(IDrawingContext context)
    {
        try
        {
            var layer = (IPixelEffectLayerDrawingContext)context;
            for (int index = 0; index < PixelEffectPixelContract.Count; index++)
            {
                using var saved = context.Save();
                var check = new Check(index);
                using (layer.PushPixelEffect(check, new Rect(0, 0, 16, 16), 16L << 20))
                    PixelEffectPixelContract.Draw(context, index);
                Assert.IsTrue(check.Verified);
            }
            Console.WriteLine("C35_PASS " + context.GetType().FullName);
        }
        catch (Exception error)
        {
            Console.WriteLine("C35_FAIL " + error);
            throw;
        }
    }

    private sealed class Check(int index) : DrawingPixelEffect
    {
        internal bool Verified { get; private set; }

        protected override void Process(DrawingPixelEffectContext context)
        {
            var rgba = new byte[16 * 16 * 4];
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                int from = (y * context.PixelWidth + x) * 4, to = (y * 16 + x) * 4;
                int alpha = rgba[to + 3] = context.Source[from + 3];
                if (alpha == 0) continue;
                for (int c = 0; c < 3; c++)
                    rgba[to + c] = (byte)Math.Min(255, (context.Source[from + c] * 255 + alpha / 2) / alpha);
            }
            PixelEffectPixelContract.Check(rgba, index);
            Verified = true;
        }
    }
}
