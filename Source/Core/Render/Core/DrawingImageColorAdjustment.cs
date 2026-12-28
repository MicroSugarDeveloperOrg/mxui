using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable sRGB image adjustments. Original decoded pixels remain shared and unchanged.</summary>
public sealed class DrawingImageColorAdjustment
{
    private readonly double[] _matrix = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0 };
    private readonly ConditionalWeakTable<DrawingImage, DrawingImage> _images = new();
    public double Brightness { get; }
    public double Contrast { get; }
    public double Saturation { get; }
    public double HueRotation { get; }
    public double Grayscale { get; }
    public double Sepia { get; }
    public double Invert { get; }
    public bool IsIdentity => Brightness == 1 && Contrast == 1 && Saturation == 1 && HueRotation % 360 == 0 && Grayscale == 0 && Sepia == 0 && Invert == 0;
    public DrawingImageColorAdjustment(double brightness = 1, double contrast = 1, double saturation = 1,
        double hueRotation = 0, double grayscale = 0, double sepia = 0, double invert = 0)
    {
        Brightness = Range(brightness, 0, 10, nameof(brightness)); Contrast = Range(contrast, 0, 10, nameof(contrast));
        Saturation = Range(saturation, 0, 10, nameof(saturation)); HueRotation = Range(hueRotation, -double.MaxValue, double.MaxValue, nameof(hueRotation)) % 360;
        Grayscale = Range(grayscale, 0, 1, nameof(grayscale)); Sepia = Range(sepia, 0, 1, nameof(sepia)); Invert = Range(invert, 0, 1, nameof(invert));
        Compose(new[] { brightness, 0, 0, 0, 0, brightness, 0, 0, 0, 0, brightness, 0 });
        var offset = (1 - contrast) * 127.5;
        Compose(new[] { contrast, 0, 0, offset, 0, contrast, 0, offset, 0, 0, contrast, offset });
        Saturate(saturation);
        var radians = HueRotation * Math.PI / 180; var c = Math.Cos(radians); var s = Math.Sin(radians);
        Compose(new[] { .213 + c * .787 - s * .213, .715 - c * .715 - s * .715, .072 - c * .072 + s * .928, 0,
            .213 - c * .213 + s * .143, .715 + c * .285 + s * .140, .072 - c * .072 - s * .283, 0,
            .213 - c * .213 - s * .787, .715 - c * .715 + s * .715, .072 + c * .928 + s * .072, 0 });
        Saturate(1 - grayscale);
        Compose(new[] { 1 - sepia + sepia * .393, sepia * .769, sepia * .189, 0,
            sepia * .349, 1 - sepia + sepia * .686, sepia * .168, 0,
            sepia * .272, sepia * .534, 1 - sepia + sepia * .131, 0 });
        var invertScale = 1 - 2 * invert; var invertOffset = 255 * invert;
        Compose(new[] { invertScale, 0, 0, invertOffset, 0, invertScale, 0, invertOffset, 0, 0, invertScale, invertOffset });
    }
    private static double Range(double value, double min, double max, string name)
    { if (double.IsNaN(value) || double.IsInfinity(value) || value < min || value > max) throw new ArgumentOutOfRangeException(name); return value; }
    private void Saturate(double amount)
    {
        var a = 1 - amount;
        Compose(new[] { .213 * a + amount, .715 * a, .072 * a, 0, .213 * a, .715 * a + amount, .072 * a, 0, .213 * a, .715 * a, .072 * a + amount, 0 });
    }
    private void Compose(double[] after)
    {
        var result = new double[12];
        for (var row = 0; row < 3; row++)
        for (var col = 0; col < 4; col++)
        {
            for (var k = 0; k < 3; k++) result[row * 4 + col] += after[row * 4 + k] * _matrix[k * 4 + col];
            if (col == 3) result[row * 4 + col] += after[row * 4 + 3];
        }
        Array.Copy(result, _matrix, 12);
    }
    /// <summary>One derived snapshot per decoded image and adjustment instance; weak keys follow decoded-image lifetime.</summary>
    public DrawingImage Apply(DrawingImage source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        return IsIdentity ? source : _images.GetValue(source, ConvertPixels);
    }
    private DrawingImage ConvertPixels(DrawingImage source)
    {
        var input = source.PixelsForReadOnlyUse; var output = new byte[input.Length]; var m = _matrix;
        for (var i = 0; i < input.Length; i += 4)
        {
            var r = input[i]; var g = input[i + 1]; var b = input[i + 2];
            output[i] = Channel(r * m[0] + g * m[1] + b * m[2] + m[3]);
            output[i + 1] = Channel(r * m[4] + g * m[5] + b * m[6] + m[7]);
            output[i + 2] = Channel(r * m[8] + g * m[9] + b * m[10] + m[11]);
            output[i + 3] = input[i + 3];
        }
        return DrawingImage.FromOwnedRgba32(source.PixelWidth, source.PixelHeight, output);
    }
    private static byte Channel(double value) => (byte)Math.Max(0, Math.Min(255, Math.Round(value)));
}
