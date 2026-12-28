using Microsoft.Graphics.Canvas;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;
namespace MicroSugar.Mxui.WinUI.Rendering.Interop;
// Caller holds CanvasDevice.Lock and releases the returned ID3D11Texture2D reference.
internal static unsafe class CanvasNativeTexture
{
    internal static nint Acquire(CanvasRenderTarget target)
    {
        var inspectable = WinRT.MarshalInspectable<CanvasRenderTarget>.FromManaged(target);
        nint wrapper = 0, bitmap = 0, surface = 0;
        try
        {
            wrapper = QI(inspectable, new Guid("5f10688d-ea55-4d55-a3b0-4ddb55c0c20a"));
            var bitmapId = new Guid("a898a84c-3873-4588-b08b-ebbf978df041"); // ID2D1Bitmap1
            HR(((delegate* unmanaged[Stdcall]<nint, nint, float, Guid*, nint*, int>)Table(wrapper)[3])(wrapper, 0, 96, &bitmapId, &bitmap));
            HR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Table(bitmap)[13])(bitmap, &surface));
            return QI(surface, TextureId);
        }
        finally { Release(ref surface); Release(ref bitmap); Release(ref wrapper); Release(ref inspectable); }
    }

}
