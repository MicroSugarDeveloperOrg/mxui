using System;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Every back end has to give a pixel effect the same input and show its output in the same place. Render into a
/// fresh transparent 16x16 pixel target and read back top-down straight RGBA.</summary>
internal static class PixelEffectPixelContract
{
    internal const int Size = 16;
    internal const int Count = 4; // bounded or not, scale 1 or 2

    /// <summary>Moves the picture 3 units to the left and gives it another color, so order, position, premultiplication and scale all show.</summary>
    private sealed class Shift : DrawingPixelEffect
    {
        public override Rect GetSourceBounds(Rect bounds) => new(bounds.X - 3, bounds.Y, bounds.Width + 6, bounds.Height);
        protected override void Process(DrawingPixelEffectContext context)
        {
            var move = (int)Math.Round(3 * context.Scale);
            for (var y = 0; y < context.PixelHeight; y++)
            for (var x = 0; x + move < context.PixelWidth; x++)
            {
                var from = (y * context.PixelWidth + x + move) * 4; var to = (y * context.PixelWidth + x) * 4;
                context.Destination[to] = (byte)(context.Source[from] / 2);
                context.Destination[to + 1] = context.Source[from + 2];
                context.Destination[to + 2] = context.Source[from + 1];
                context.Destination[to + 3] = context.Source[from + 3];
            }
        }
    }

    internal static void Draw(IDrawingContext context, int index)
    {
        var layer = context as IPixelEffectLayerDrawingContext ?? throw new InvalidOperationException(context.GetType().Name + " lacks pixel effects.");
        var scale = (index & 2) == 0 ? 1 : 2; var unit = 1d / scale;
        if (scale == 2) context.ConcatTransform(DrawingTransform.Scaling(2, 2));
        var effect = new Shift(); var ink = new Rect(7 * unit, 4 * unit, 6 * unit, 8 * unit);
        Rect? bounds = (index & 1) == 0 ? null : effect.GetSourceBounds(ink);
        using var state = layer.PushPixelEffect(effect, bounds, 16L << 20);
        Fill(ink, Color.FromArgb(128, 200, 0, 100));
        Fill(new Rect(9 * unit, 6 * unit, 2 * unit, 4 * unit), Color.FromArgb(255, 200, 40, 100));

        void Fill(Rect area, Color color)
        {
            using var saved = context.Save();
            context.ClipRectangle(area); context.FillRectangle(new Rect(0, 0, Size, Size), color);
        }
    }

    internal static void Run(Func<Action<IDrawingContext>, DrawingImage> render)
    {
        for (var i = 0; i < Count; i++)
        {
            var image = render(context => Draw(context, i));
            if (image.PixelWidth != Size || image.PixelHeight != Size) throw new InvalidOperationException("Expected 16x16.");
            Check(image.CopyRgba32Pixels(), i);
        }
    }

    internal static void Check(byte[] rgba, int index)
    {
        var shift = (index & 2) == 0 ? 3 : 6;
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var from = x + shift; var inside = from is >= 7 and < 13 && y is >= 4 and < 12; var core = from is >= 9 and < 11 && y is >= 6 and < 10;
            var (r, g, b, a) = core ? (100, 100, 40, 255) : inside ? (100, 100, 0, 128) : (0, 0, 0, 0);
            var p = (y * Size + x) * 4;
            // Two roundings of premultiplied half-transparent colors.
            var delta = Math.Max(Math.Max(Math.Abs(rgba[p] - r), Math.Abs(rgba[p + 1] - g)), Math.Max(Math.Abs(rgba[p + 2] - b), Math.Abs(rgba[p + 3] - a)));
            if (delta > 3) throw new InvalidOperationException($"C35 case={index} at {x},{y}: expected {r},{g},{b},{a}, was {rgba[p]},{rgba[p + 1]},{rgba[p + 2]},{rgba[p + 3]}.");
        }
    }
}
