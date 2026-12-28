using System.Drawing;
using System.Drawing.Imaging;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Rendering;

public sealed partial class WinFormsRenderSurfaceHost : IRenderSurfaceRasterFrameFeature
{
    RasterFrameChannelOrder IRenderSurfaceRasterFrameFeature.ChannelOrder => RasterFrameChannelOrder.Bgra32;

    bool IRenderSurfaceRasterFrameFeature.TryPresentRasterFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        CheckThread();
        if (_graphics is null || _drawingSession is not null || !ReferenceEquals(Info, info) ||
            pixels == IntPtr.Zero || rowBytes < (long)info.PixelWidth * 4 || rowBytes % 4 != 0)
            return false;

        using var bitmap = new Bitmap(info.PixelWidth, info.PixelHeight, rowBytes, PixelFormat.Format32bppPArgb, pixels);
        using var drawing = (WinFormsDrawingSession)BeginDraw();
        drawing.DrawBorrowedRasterFrame(bitmap);
        return true;
    }
}
