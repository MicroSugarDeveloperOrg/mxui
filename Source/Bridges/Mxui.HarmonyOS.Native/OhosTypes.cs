using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.HarmonyOS.Native;

/// <summary>ArkUI_NativeAPIVariantKind (arkui/native_interface.h, API 12+).</summary>
internal enum ArkUINativeApiVariantKind : int
{
    NativeNode = 0,
    NativeDialog = 1,
    NativeGesture = 2,
    NativeAnimate = 3,
    NativeNodeEvent = 4,
}

/// <summary>OH_Drawing_ColorFormat (native_drawing/drawing_types.h).</summary>
internal enum OhosColorFormat : int
{
    Unknown = 0,
    Alpha8 = 1,
    Rgb565 = 2,
    Argb4444 = 3,
    Rgba8888 = 4,
    Bgra8888 = 5,
}

/// <summary>OH_Drawing_AlphaFormat (native_drawing/drawing_types.h).</summary>
internal enum OhosAlphaFormat : int
{
    Unknown = 0,
    Opaque = 1,
    Premul = 2,
    Unpremul = 3,
}

/// <summary>NativeDisplayManager_Rotation (window_manager/oh_display_info.h).</summary>
internal enum OhosNativeDisplayRotation : int
{
    Rotation0 = 0,
    Rotation90 = 1,
    Rotation180 = 2,
    Rotation270 = 3,
}

/// <summary>NativeDisplayManager_FoldDisplayMode (window_manager/oh_display_info.h).</summary>
internal enum OhosFoldDisplayMode : int
{
    Unknown = 0,
    Full = 1,
    Main = 2,
    Sub = 3,
    Coordination = 4,
}

/// <summary>OH_Drawing_BitmapFormat (native_drawing/drawing_bitmap.h).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct OhosDrawingBitmapFormat
{
    public OhosColorFormat ColorFormat;
    public OhosAlphaFormat AlphaFormat;
}

/// <summary>Region.Rect element passed inside OHNativeWindow FlushBuffer Region.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct OhosNativeWindowRect
{
    public int X;
    public int Y;
    public uint W;
    public uint H;
}

/// <summary>Region passed by value to OH_NativeWindow_NativeWindowFlushBuffer.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct OhosNativeWindowRegion
{
    public OhosNativeWindowRect* Rects;
    public int RectNumber;
}

internal static class OhosEglConstants
{
    public const nint DefaultDisplay = 0;
    public const nint NoDisplay = 0;
    public const nint NoContext = 0;
    public const nint NoSurface = 0;

    public const int None = 0x3038;
    public const int ContextLost = 0x300E;
    public const int RenderableType = 0x3040;
    public const int OpenGlEs3Bit = 0x0040;
    public const int SurfaceType = 0x3033;
    public const int WindowBit = 0x0004;
    public const int PbufferBit = 0x0001;
    public const int RedSize = 0x3024;
    public const int GreenSize = 0x3023;
    public const int BlueSize = 0x3022;
    public const int AlphaSize = 0x3021;
    public const int DepthSize = 0x3025;
    public const int StencilSize = 0x3026;
    public const int ContextClientVersion = 0x3098;
    public const int Width = 0x3057;
    public const int Height = 0x3056;
    public const int Draw = 0x3059;
    public const int Read = 0x305A;
    public const int Extensions = 0x3055;
}
