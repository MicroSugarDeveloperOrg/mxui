using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Color matrix and component transfer types and the shared reference kernels, against
/// SVG 1.1 / Filter Effects 1.</summary>
[TestClass]
public class DrawingColorFiltersTests
{
    [TestMethod]
    public void SharedColorFilterSamplesMatchReferenceKernels()
    {
        const int size = ColorFilterPixelContract.Size;
        var pixels = new byte[size * size * 4];
        for (int y = 3; y < 13; y++)
        for (int x = 3; x < 13; x++)
        {
            int p = (y * size + x) * 4;
            bool edge = x is 3 or 12 || y is 3 or 12;
            pixels[p] = pixels[p + 2] = 255;
            pixels[p + 1] = edge ? (byte)0 : (byte)255;
            pixels[p + 3] = edge ? (byte)128 : (byte)255;
        }
        var input = DrawingImage.FromRgba32(size, size, pixels);
        for (int i = 0; i < ColorFilterPixelContract.Count; i++)
        {
            var space = (i & 2) == 0 ? DrawingColorInterpolation.Srgb : DrawingColorInterpolation.LinearRgb;
            var result = (i / 4) switch
            {
                0 => DrawingColorFilterKernels.Apply(input, DrawingColorMatrix.Brightness(.5), space),
                1 => DrawingColorFilterKernels.Apply(input, ColorFilterPixelContract.Transfer, space),
                _ => DrawingColorFilterKernels.Apply(input, ColorFilterPixelContract.Reveal, space)
            };
            var rgba = result.CopyRgba32Pixels();
            if ((i & 1) != 0)
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if (x < 2 || y < 2 || x >= 14 || y >= 14) Array.Clear(rgba, (y * size + x) * 4, 4);
            ColorFilterPixelContract.Check(rgba, i);
        }
    }

    [TestMethod]
    public void MatrixValidatesAndDefaultsToIdentity()
    {
        Assert.IsTrue(default(DrawingColorMatrix).IsIdentity);
        Assert.AreEqual(DrawingColorMatrix.Identity, new DrawingColorMatrix(DrawingColorMatrix.Identity.ToArray()));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingColorMatrix(new double[19]));
        var values = new double[20]; values[3] = double.NaN;
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingColorMatrix(values));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingColorMatrix.Identity[4, 0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingColorMatrix.Saturate(-1));
        Assert.IsTrue(DrawingColorMatrix.Saturate(1).Equals(DrawingColorMatrix.Identity, 1e-12));
        Assert.IsTrue(DrawingColorMatrix.HueRotate(0).Equals(DrawingColorMatrix.Identity, 1e-12));
        Assert.IsTrue(DrawingColorMatrix.Grayscale(0).Equals(DrawingColorMatrix.Identity, 1e-12));
        Assert.AreEqual(DrawingColorMatrix.Grayscale(1), DrawingColorMatrix.Grayscale(3), "amount above 1 acts as 1");
    }

    [TestMethod]
    public void FactoriesFollowTheFilterEffectsDefinitions()
    {
        // CSS grayscale(1) of pure red is its luminance.
        AssertColor(Color.FromArgb(255, 54, 54, 54), Apply(Colors.Red, DrawingColorMatrix.Grayscale(1)));
        AssertColor(Color.FromArgb(255, 0, 255, 255), Apply(Colors.Red, DrawingColorMatrix.Invert(1)));
        AssertColor(Color.FromArgb(128, 255, 0, 0), Apply(Colors.Red, DrawingColorMatrix.Opacity(.5)));
        AssertColor(Color.FromArgb(255, 128, 128, 128), Apply(Colors.White, DrawingColorMatrix.Brightness(.5)));
        AssertColor(Color.FromArgb(255, 128, 128, 128), Apply(Colors.Black, DrawingColorMatrix.Contrast(0)));
        // luminanceToAlpha: black with alpha = luminance (white -> 1).
        AssertColor(Color.FromArgb(255, 0, 0, 0), Apply(Colors.White, DrawingColorMatrix.LuminanceToAlpha), alphaOnly: true);
        // hue-rotate(180) of gray leaves it gray.
        AssertColor(Color.FromArgb(255, 100, 100, 100), Apply(Color.FromArgb(255, 100, 100, 100), DrawingColorMatrix.HueRotate(180)));
    }

    [TestMethod]
    public void ThenComposesWithoutIntermediateClamping()
    {
        var first = DrawingColorMatrix.Brightness(2);
        var second = DrawingColorMatrix.Brightness(.5);
        Assert.IsTrue(first.Then(second).Equals(DrawingColorMatrix.Identity, 1e-12));
        var a = DrawingColorMatrix.Sepia(.7); var b = DrawingColorMatrix.HueRotate(40).Then(DrawingColorMatrix.Contrast(1.3));
        var composed = a.Then(b);
        var rgba = new[] { .2, .5, .9, .8 };
        CollectionAssert.AreEqual(Round(Mul(b, Mul(a, rgba))), Round(Mul(composed, rgba)));
    }

    [TestMethod]
    public void TransferFunctionsFollowSvg()
    {
        var table = DrawingTransferFunction.Table(new[] { 0d, 1, 0 });
        Assert.AreEqual(0, table.Evaluate(0), 1e-12);
        Assert.AreEqual(.5, table.Evaluate(.25), 1e-12);
        Assert.AreEqual(1, table.Evaluate(.5), 1e-12);
        Assert.AreEqual(0, table.Evaluate(1), 1e-12);
        var discrete = DrawingTransferFunction.Discrete(new[] { .2, .4, .6, .8 });
        Assert.AreEqual(.2, discrete.Evaluate(.1), 1e-12);
        Assert.AreEqual(.6, discrete.Evaluate(.5), 1e-12);
        Assert.AreEqual(.8, discrete.Evaluate(1), 1e-12);
        Assert.AreEqual(1, DrawingTransferFunction.Linear(2, .2).Evaluate(.5), 1e-12, "clamped");
        Assert.AreEqual(.25 * Math.Pow(.5, 2) + .1, DrawingTransferFunction.Gamma(.25, 2, .1).Evaluate(.5), 1e-12);
        Assert.IsTrue(DrawingTransferFunction.Table(ReadOnlySpan<double>.Empty).IsIdentity, "an empty table is the identity");
        Assert.AreEqual(DrawingTransferFunction.Table(new[] { 0d, 1 }), DrawingTransferFunction.Table(new[] { 0d, 1 }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTransferFunction.Linear(double.PositiveInfinity, 0));
    }

    [TestMethod]
    public void KernelsHandleTransparencyAndLinearRgb()
    {
        var pixels = DrawingImage.FromRgba32(3, 1, new byte[]
        {
            200, 100, 50, 255,
            200, 100, 50, 128,
            0, 0, 0, 0,
        });
        // A matrix that does not touch transparent black keeps transparent pixels transparent.
        var inverted = DrawingColorFilterKernels.Apply(pixels, DrawingColorMatrix.Invert(1), DrawingColorInterpolation.Srgb).CopyRgba32Pixels();
        CollectionAssert.AreEqual(new byte[] { 55, 155, 205, 255, 55, 155, 205, 128, 0, 0, 0, 0 }, inverted);
        Assert.IsFalse(DrawingColorFilterKernels.AffectsTransparent(DrawingColorMatrix.Invert(1)));
        // An alpha offset makes transparent black visible.
        var flood = new double[20]; flood[4] = 1; flood[19] = 1;
        var matrix = new DrawingColorMatrix(flood);
        Assert.IsTrue(DrawingColorFilterKernels.AffectsTransparent(matrix));
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 },
            DrawingColorFilterKernels.Apply(pixels, matrix, DrawingColorInterpolation.Srgb).CopyRgba32Pixels().Skip(8).ToArray());
        // In linear RGB, a 50 % brightness of sRGB 200 is about sRGB 147, not 100.
        var linear = DrawingColorFilterKernels.Apply(pixels, DrawingColorMatrix.Brightness(.5), DrawingColorInterpolation.LinearRgb).CopyRgba32Pixels();
        Assert.AreEqual(147, linear[0], 1);
        var srgb = DrawingColorFilterKernels.Apply(pixels, DrawingColorMatrix.Brightness(.5), DrawingColorInterpolation.Srgb).CopyRgba32Pixels();
        Assert.AreEqual(100, srgb[0]);
        // Component transfer: the alpha function applies to alpha only, color functions in the chosen space.
        var transfer = new DrawingComponentTransfer(DrawingTransferFunction.Linear(.5, 0), DrawingTransferFunction.Identity,
            DrawingTransferFunction.Identity, DrawingTransferFunction.Discrete(new[] { 0d, 1 }));
        var transferred = DrawingColorFilterKernels.Apply(pixels, transfer, DrawingColorInterpolation.Srgb).CopyRgba32Pixels();
        CollectionAssert.AreEqual(new byte[] { 100, 100, 50, 255, 100, 100, 50, 255, 0, 0, 0, 0 }, transferred);
        Assert.IsTrue(DrawingColorFilterKernels.AffectsTransparent(new DrawingComponentTransfer(DrawingTransferFunction.Identity,
            DrawingTransferFunction.Identity, DrawingTransferFunction.Identity, DrawingTransferFunction.Linear(0, 1))));
    }

    [TestMethod]
    public void EffectsValidateArguments()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new DrawingColorMatrixEffect(DrawingColorMatrix.Identity, (DrawingColorInterpolation)7));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DrawingComponentTransferEffect(null!));
        var effect = new DrawingColorMatrixEffect(DrawingColorMatrix.Sepia(1));
        Assert.AreEqual(DrawingColorInterpolation.Srgb, effect.Interpolation, "element effects default to sRGB");
    }

    private static Color Apply(Color color, DrawingColorMatrix matrix)
    {
        var image = DrawingImage.FromRgba32(1, 1, new[] { color.R, color.G, color.B, color.A });
        var p = DrawingColorFilterKernels.Apply(image, matrix, DrawingColorInterpolation.Srgb).CopyRgba32Pixels();
        return Color.FromArgb(p[3], p[0], p[1], p[2]);
    }

    private static void AssertColor(Color expected, Color actual, bool alphaOnly = false)
    {
        Assert.AreEqual(expected.A, actual.A, 1, $"alpha {actual}");
        if (alphaOnly) return;
        Assert.AreEqual(expected.R, actual.R, 1, $"red {actual}");
        Assert.AreEqual(expected.G, actual.G, 1, $"green {actual}");
        Assert.AreEqual(expected.B, actual.B, 1, $"blue {actual}");
    }

    private static double[] Mul(DrawingColorMatrix m, double[] v)
    {
        var result = new double[4];
        for (var row = 0; row < 4; row++)
            result[row] = m[row, 0] * v[0] + m[row, 1] * v[1] + m[row, 2] * v[2] + m[row, 3] * v[3] + m[row, 4];
        return result;
    }

    private static double[] Round(double[] values) => values.Select(static v => Math.Round(v, 9)).ToArray();
}

internal static class DrawingColorMatrixTestExtensions
{
    internal static bool Equals(this DrawingColorMatrix left, DrawingColorMatrix right, double tolerance)
    {
        for (var row = 0; row < 4; row++)
        for (var column = 0; column < 5; column++)
            if (Math.Abs(left[row, column] - right[row, column]) > tolerance) return false;
        return true;
    }
}
