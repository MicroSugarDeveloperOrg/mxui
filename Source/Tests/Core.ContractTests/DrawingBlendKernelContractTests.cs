using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>CPU blend kernel (GDI+ blend layers): premultiplied Porter-Duff and separable blend formulas.</summary>
[TestClass]
public class DrawingBlendKernelContractTests
{
    private static byte[] Px(byte b, byte g, byte r, byte a) => [b, g, r, a];

    [TestMethod]
    public void PorterDuffAndSeparableModes()
    {
        // Multiply: opaque yellow (r,g,b = 255,255,0) under opaque cyan (0,255,255) gives green.
        var destination = Px(0, 255, 255, 255);
        DrawingBlendKernel.Composite(destination, 4, Px(255, 255, 0, 255), 4, 1, 1, DrawingBlendMode.Multiply, 1);
        CollectionAssert.AreEqual(Px(0, 255, 0, 255), destination);

        // DestinationIn keeps the destination scaled by the source alpha (premultiplied).
        destination = Px(0, 0, 200, 200);
        DrawingBlendKernel.Composite(destination, 4, Px(0, 0, 0, 128), 4, 1, 1, DrawingBlendMode.DestinationIn, 1);
        CollectionAssert.AreEqual(Px(0, 0, 100, 100), destination);

        // Source-over with layer opacity: half-transparent blue over opaque white.
        destination = Px(255, 255, 255, 255);
        DrawingBlendKernel.Composite(destination, 4, Px(255, 0, 0, 255), 4, 1, 1, DrawingBlendMode.SourceOver, .5);
        CollectionAssert.AreEqual(Px(255, 128, 128, 255), destination);

        // Screen against a transparent destination is just the source.
        destination = Px(0, 0, 0, 0);
        DrawingBlendKernel.Composite(destination, 4, Px(10, 20, 30, 255), 4, 1, 1, DrawingBlendMode.Screen, 1);
        CollectionAssert.AreEqual(Px(10, 20, 30, 255), destination);

        Assert.IsFalse(DrawingBlendKernel.Supports(DrawingBlendMode.Hue), "Non-separable modes are not provided on the CPU path.");
    }

    [TestMethod]
    public void FullOpacityCoverageModesMatchTheFloatFormulaForEveryByte()
    {
        // Track mattes and opacity masks composite DestinationIn / DestinationOut at opacity 1 through a lookup table;
        // every (source alpha, destination byte) pair must give the bytes of the general float path.
        foreach (var mode in new[] { DrawingBlendMode.DestinationIn, DrawingBlendMode.DestinationOut })
        {
            var destination = new byte[256 * 256 * 4]; var source = new byte[destination.Length];
            for (var a = 0; a < 256; a++)
                for (var c = 0; c < 256; c++)
                {
                    var i = (a * 256 + c) * 4;
                    destination[i] = destination[i + 1] = destination[i + 2] = destination[i + 3] = (byte)c;
                    source[i] = (byte)(c * 7); source[i + 1] = (byte)(c * 13); source[i + 2] = (byte)a; source[i + 3] = (byte)a;
                }
            // A stride wider than the row checks that padding bytes are left alone.
            var stride = 256 * 4 + 8;
            var padded = new byte[stride * 256]; var paddedSource = new byte[stride * 256];
            for (var row = 0; row < 256; row++)
            {
                Array.Copy(destination, row * 1024, padded, row * stride, 1024);
                Array.Copy(source, row * 1024, paddedSource, row * stride, 1024);
                padded.AsSpan(row * stride + 1024, 8).Fill(0x5a);
            }
            DrawingBlendKernel.Composite(padded, stride, paddedSource, stride, 256, 256, mode, 1);
            for (var a = 0; a < 256; a++)
                for (var c = 0; c < 256; c++)
                {
                    var sa = a / 255f * 1f;
                    var factor = mode == DrawingBlendMode.DestinationIn ? sa : 1 - sa;
                    var expected = (byte)Math.Round(Math.Max(0, Math.Min(1, 0 * (source[(a * 256 + c) * 4] / 255f) + factor * (c / 255f))) * 255, MidpointRounding.AwayFromZero);
                    var i = a * stride + c * 4;
                    for (var k = 0; k < 4; k++) Assert.AreEqual(expected, padded[i + k], $"{mode} alpha {a} byte {c}");
                }
            for (var row = 0; row < 256; row++)
                Assert.IsTrue(padded.AsSpan(row * stride + 1024, 8).IndexOfAnyExcept((byte)0x5a) < 0, "row padding untouched");
        }
    }
}
