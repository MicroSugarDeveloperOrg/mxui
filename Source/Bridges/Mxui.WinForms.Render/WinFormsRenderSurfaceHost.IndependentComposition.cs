using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.NativeWindows;

namespace MicroSugar.Mxui.WinForms.Rendering;

public sealed partial class WinFormsRenderSurfaceHost
{
    private WindowsIndependentCompositionFeature? _independentComposition;
    private long _independentFailedGeneration = -1;
    private IRenderSurfaceIndependentCompositionFeature? GetIndependentComposition()
    {
        CheckThread();
        if (_disposed || _disposing || !IsAvailable || !IsVisible || !_control.IsHandleCreated || !WindowsIndependentCompositionFeature.IsAvailable) return null;
        if (_independentComposition?.IsDisposed == true) _independentComposition = null;
        if (_independentComposition is not null) return _independentComposition;
        if (_independentFailedGeneration == Info.Generation) return null;
        try
        {
            return _independentComposition = new(this, _control.Handle, PaintIndependentPixels, action =>
            { if (!_disposed && !_disposing && _control.IsHandleCreated) _control.BeginInvoke(action); }, feature =>
            {
                if (!ReferenceEquals(_independentComposition, feature)) return;
                _independentComposition = null; feature.Dispose();
            });
        }
        catch (Exception error) when (error is COMException or NotSupportedException or DllNotFoundException or EntryPointNotFoundException)
        { _independentFailedGeneration = Info.Generation; return null; }
    }
    private byte[] PaintIndependentPixels(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        if ((_gpuDrawing as Mxui.Rendering.Composition.ICompositionLayerPixels)?.PaintLayer(info, painter) is { } drawn) return drawn;
        using var bitmap = new Bitmap(info.PixelWidth, info.PixelHeight, PixelFormat.Format32bppPArgb);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
        using (var session = new WinFormsDrawingSession(graphics, info, _layoutOwner, () => { }, _effectCache, _imageCache, _pathCache))
        { graphics.Clear(System.Drawing.Color.Transparent); painter(session.Context); }
        var pixels = new byte[checked(info.PixelWidth * info.PixelHeight * 4)];
        var data = bitmap.LockBits(new Rectangle(0, 0, info.PixelWidth, info.PixelHeight), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try { for (var y = 0; y < info.PixelHeight; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * info.PixelWidth * 4, info.PixelWidth * 4); }
        finally { bitmap.UnlockBits(data); }
        return pixels;
    }
}
