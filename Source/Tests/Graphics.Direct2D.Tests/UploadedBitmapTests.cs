using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Rendering.Direct3D11;
using TerraFX.Interop.DirectX;

namespace MicroSugar.Mxui.Graphics.Tests;

/// <summary>A shadow lost four pixels, because its bitmap was a render target created with initial data.</summary>
[TestClass]
public sealed unsafe class UploadedBitmapTests
{
    [TestMethod]
    [DataRow(488, 168)] [DataRow(438, 118)] [DataRow(33, 17)]
    public void UploadedImagesAreNoRenderTargetsAndKeepEveryPixel(int width, int height)
    {
        using var graphics = new Direct3D11Device();
        using var device = new D2DDevice(graphics);
        var pixels = new byte[width * height * 4];
        for (var index = 0; index < pixels.Length; index++) pixels[index] = (byte)(1 + index % 251); // No zero, so that a lost texel shows.
        for (var round = 0; round < 20; round++)
        {
            using var bitmap = device.CreateBitmap(width, height, pixels);
            Assert.AreEqual(D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_NONE, bitmap.Bitmap->GetOptions());
            CollectionAssert.AreEqual(pixels, bitmap.ReadPixels());
        }
    }

    [TestMethod]
    public void EmptyBitmapsStayRenderTargets()
    {
        using var graphics = new Direct3D11Device();
        using var device = new D2DDevice(graphics);
        using var bitmap = device.CreateBitmap(16, 16);
        Assert.AreEqual(D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_TARGET, bitmap.Bitmap->GetOptions());
    }
}
