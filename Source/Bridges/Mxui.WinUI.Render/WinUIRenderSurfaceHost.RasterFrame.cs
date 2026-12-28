using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinUI.Rendering;

public sealed partial class WinUIRenderSurfaceHost : IRenderSurfaceRasterFrameFeature
{
    RasterFrameChannelOrder IRenderSurfaceRasterFrameFeature.ChannelOrder => RasterFrameChannelOrder.Bgra32;

    bool IRenderSurfaceRasterFrameFeature.TryPresentRasterFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        CheckThread();
        if (_disposed || !_drawing || !IsAvailable || _drawingSession is not null ||
            !_enableDrawing || _gpuDrawing is not null || !ReferenceEquals(Info, info) ||
            pixels == IntPtr.Zero || info.PixelWidth <= 0 || info.PixelHeight <= 0 ||
            rowBytes < (long)info.PixelWidth * 4)
            return false;

        var bitmap = WinUIDrawingSession.CopyBorrowedRasterFrame(info, pixels, rowBytes);
        using var session = (WinUIDrawingSession)BeginDraw();
        session.DrawRasterFrame(bitmap, info);
        return true;
    }
}
