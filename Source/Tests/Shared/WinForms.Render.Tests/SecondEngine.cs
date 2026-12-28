using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

/// <summary>Cases with a parameter for the engine draw with GDI+ here. mxui-extensions compiles the same files with
/// MXUI_TEST_SKIA and its own half of this class, so each case also runs with Skia.</summary>
internal static partial class SecondEngine
{
#if MXUI_TEST_SKIA
    internal const bool On = true;
#else
    internal const bool On = false;
#endif

    internal static IRenderSurfaceRenderer UseSecondEngine(this IRenderSurfaceRenderer renderer)
    { IRenderSurfaceRenderer? result = null; Use(renderer, ref result); return result ?? throw Missing(); }
    internal static IDrawingSession CreateSession(int width, int height, double scaleX = 1, double scaleY = 1)
    { IDrawingSession? result = null; Create(width, height, scaleX, scaleY, ref result); return result ?? throw Missing(); }
    /// <summary>RGBA pixels of a session of the second engine, otherwise null.</summary>
    internal static byte[]? Pixels(IDrawingSession session) { byte[]? result = null; Read(session, ref result); return result; }

    static partial void Use(IRenderSurfaceRenderer renderer, ref IRenderSurfaceRenderer? result);
    static partial void Create(int width, int height, double scaleX, double scaleY, ref IDrawingSession? result);
    static partial void Read(IDrawingSession session, ref byte[]? result);
    private static InvalidOperationException Missing() => new("This test project has one engine only.");
}
