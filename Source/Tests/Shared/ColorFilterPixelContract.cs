using System;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Render into a fresh transparent 16x16, 1x target. Read back top-down straight RGBA.
/// Expected values are checked against DrawingColorFilterKernels in Core.ContractTests.</summary>
internal static class ColorFilterPixelContract
{
    internal const int Size = 16;
    internal const int Count = 12;
    internal static readonly DrawingColorMatrix Reveal = new(new double[]
    {
        .5,0,0,0,.25, 0,.5,0,0,.25, 0,0,.5,0,.25, 0,0,0,.5,.5
    });
    internal static readonly DrawingComponentTransfer Transfer = new(
        DrawingTransferFunction.Linear(.5, .25), DrawingTransferFunction.Table(new double[] { .25, .75 }),
        DrawingTransferFunction.Gamma(.5, 2, .25), DrawingTransferFunction.Identity);

    // Low bit: bounded. Next bit: linear. Remaining bits: brightness, transfer, alpha bias.
    internal static void Draw(IDrawingContext context, int index)
    {
        var layer = context as IColorFilterLayerDrawingContext ??
            throw new InvalidOperationException(context.GetType().Name + " lacks color filters.");
        Rect? bounds = (index & 1) == 0 ? null : new Rect(2, 2, 12, 12);
        var space = (index & 2) == 0 ? DrawingColorInterpolation.Srgb : DrawingColorInterpolation.LinearRgb;
        const long budget = 16L << 20;
        using var state = (index / 4) switch
        {
            0 => layer.PushColorMatrix(DrawingColorMatrix.Brightness(.5), space, bounds, budget),
            1 => layer.PushComponentTransfer(Transfer, space, bounds, budget),
            2 => layer.PushColorMatrix(Reveal, space, bounds, budget),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
        // Hard pixel boundaries isolate the filter from analytic corner antialiasing.
        using (context.Save())
        {
            context.ClipRectangle(new Rect(3, 3, 10, 10));
            context.FillRectangle(new Rect(0, 0, Size, Size), Color.FromArgb(128, 255, 0, 255));
        }
        using (context.Save())
        {
            context.ClipRectangle(new Rect(4, 4, 8, 8));
            context.FillRectangle(new Rect(0, 0, Size, Size), Colors.White);
        }
    }

    internal static void Run(Func<Action<IDrawingContext>, DrawingImage> render)
    {
        for (int i = 0; i < Count; i++)
        {
            var image = render(c => Draw(c, i));
            if (image.PixelWidth != Size || image.PixelHeight != Size) throw new InvalidOperationException("Expected 16x16.");
            Check(image.CopyRgba32Pixels(), i);
        }
    }

    internal static void Check(byte[] rgba, int index)
    {
        if (rgba.Length != Size * Size * 4) throw new ArgumentException(nameof(rgba));
        bool linear = (index & 2) != 0, reveal = index >= 8;
        int high = index < 4 ? (linear ? 188 : 128) : (linear ? 225 : 191);
        int low = index < 4 ? 0 : (linear ? 137 : 64);
        int interior = 0, edge = 0;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            int inset = Math.Min(Math.Min(x, y), Size - 1 - Math.Max(x, y));
            bool visible = inset >= 3 || reveal && ((index & 1) == 0 || inset >= 2);
            int r = inset >= 3 ? high : visible ? low : 0;
            int g = inset >= 4 ? high : visible ? low : 0;
            int a = inset >= 4 ? 255 : inset == 3 ? (reveal ? 192 : 128) : visible ? 128 : 0;
            int p = (y * Size + x) * 4;
            int delta = Math.Max(Math.Max(Math.Abs(rgba[p] - r), Math.Abs(rgba[p + 1] - g)),
                Math.Max(Math.Abs(rgba[p + 2] - r), Math.Abs(rgba[p + 3] - a)));
            if (inset == 3) edge = Math.Max(edge, delta);
            else interior = Math.Max(interior, delta);
        }
        string result = $"C34 case={index} max={interior} semi-transparent edge={edge}";
        Console.WriteLine(result);
        if (edge > 2 || interior > 2) throw new InvalidOperationException(result);
    }
}
