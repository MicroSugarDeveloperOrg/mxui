using MicroSugar.Mxui.HarmonyOS.Native;

namespace MicroSugar.Mxui.HarmonyOS;

public sealed unsafe partial class NativeOhosArkUINodeBackend
{
    private readonly Dictionary<nint, nint> _images = new(); // node -> drawable descriptor

    private void ClearImage(nint handle)
    {
        Reset(handle, NaImageSrc);
        if (_images.Remove(handle, out var descriptor)) Abi.OH_ArkUI_DrawableDescriptor_Dispose(descriptor);
    }

    public void SetImage(nint handle, nint pixelMap)
    {
        ClearImage(handle);
        if (pixelMap == 0 || handle == 0 || _setAttribute == null) return;
        var descriptor = Abi.OH_ArkUI_DrawableDescriptor_CreateFromPixelMap(pixelMap);
        if (descriptor == 0) return;
        ArkUIAttributeItem item = new() { Object = (void*)descriptor };
        if (_setAttribute(handle, NaImageSrc, &item) == 0) _images.Add(handle, descriptor);
        else Abi.OH_ArkUI_DrawableDescriptor_Dispose(descriptor);
    }
}
