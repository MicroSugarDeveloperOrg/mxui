extern alias WinUIBridge;

using Microsoft.Graphics.Canvas;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Rendering;
using BridgeSession = WinUIBridge::MicroSugar.Mxui.Rendering.Win2D.Win2DRasterDrawingSession;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class WinUIRasterMatteTests
{
    [TestMethod]
    public void SoftwareBridgeCompositesAlphaMatteInsideContentLayer()
    {
        using var device = new CanvasDevice(forceSoftwareRenderer: true);
        using var target = new CanvasRenderTarget(device, 16, 8, 96);
        var info = new RenderSurfaceInfo(new Size(16, 8), 16, 8, 1, 1, 1);
        using (var session = new BridgeSession(device, info, new object(), target: target))
        {
            var layers = (IBlendLayerDrawingContext)session.Context;
            using (layers.PushBlendLayer(1, DrawingBlendMode.SourceOver, null, 4096))
            {
                session.Context.FillRectangle(new Rect(0, 0, 16, 8), Media.Colors.Red);
                using (layers.PushBlendLayer(1, DrawingBlendMode.DestinationIn, null, 4096))
                    session.Context.FillRectangle(new Rect(8, 0, 8, 8), Media.Colors.Black);
            }
        }
        var pixels = target.GetPixelColors();
        Assert.AreEqual((byte)255, pixels[4 * 16 + 12].R);
        Assert.AreEqual((byte)0, pixels[4 * 16 + 4].A);
    }
}
