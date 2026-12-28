using System.Runtime.InteropServices;
#if MXUI_GLES
using MicroSugar.Mxui.Rendering.OpenGLES;
#else
using MicroSugar.Mxui.Rendering.OpenGL;
#endif
using Microsoft.VisualStudio.TestTools.UnitTesting;

#if MXUI_SKIA_GPU_TEST
namespace MicroSugar.Mxui.SkiaGpu.Tests;
#elif MXUI_GLES
namespace MicroSugar.Mxui.OpenGles.Tests;
#else
namespace MicroSugar.Mxui.OpenGl.Tests;
#endif

// Test-only offscreen framebuffer and WGL context. No 3D dependency, swap or GTK
// integration claim. Readback is confined to these assertions, never production.
internal sealed unsafe class WglTestContext : IDisposable
{
    private readonly System.Windows.Forms.Form _window = new() { ShowInTaskbar = false };
    private nint _dc, _context;
    private nint _library;
    internal nint GetProcAddress(string name)
    {
        var address = wglGetProcAddress(name);
        if (address == 0 || address == 1 || address == 2 || address == 3 || address == -1)
            NativeLibrary.TryGetExport(_library, name, out address);
        return address;
    }
    internal GlApi Gl { get; }
    internal uint Framebuffer, Texture;
    internal const int Width = 128, Height = 128;
    internal WglTestContext()
    {
        try
        {
            _dc = GetDC(_window.Handle);
            var format = new PixelFormat { Size = 40, Version = 1, Flags = 0x25, ColorBits = 32, AlphaBits = 8, DepthBits = 24, StencilBits = 8 };
            var index = ChoosePixelFormat(_dc, ref format);
            if (index == 0 || !SetPixelFormat(_dc, index, ref format)) Assert.Inconclusive("Hardware WGL pixel format unavailable.");
            _context = wglCreateContext(_dc);
            if (_context == 0 || !wglMakeCurrent(_dc, _context)) Assert.Inconclusive("Hardware WGL context unavailable.");
            // Let the production device enforce the same hardware and version checks.
            _library = NativeLibrary.Load("opengl32.dll");
#if MXUI_GLES
            // Real driver ES profile, not a desktop context with a fabricated
            // version string. The production backend validates GL_VERSION.
            var createAddress = GetProcAddress("wglCreateContextAttribsARB");
            if (createAddress == 0) Assert.Inconclusive("Driver cannot create a WGL ES profile.");
            int[] attributes = [0x2091, 3, 0x2092, 0, 0x9126, 4, 0];
            nint es;
            fixed (int* p = attributes) es = ((delegate* unmanaged<nint, nint, int*, nint>)createAddress)(_dc, 0, p);
            if (es == 0) Assert.Inconclusive("Driver has no ES 3 WGL profile.");
            wglMakeCurrent(0, 0); wglDeleteContext(_context); _context = es;
            if (!wglMakeCurrent(_dc, _context)) Assert.Inconclusive("Cannot make the ES profile current.");
#endif
            using (var check = new OpenGlDrawingBackend(GetProcAddress)) Console.WriteLine("GPU 2D pixel tests: " + check.Renderer);
            Gl = new(GetProcAddress);
            fixed (uint* texture = &Texture) Gl.GenTextures(1, texture);
            Gl.BindTexture(0x0de1, Texture); Gl.TexParameteri(0x0de1, 0x2801, 0x2600); Gl.TexParameteri(0x0de1, 0x2800, 0x2600);
            Gl.TexImage2D(0x0de1, 0, 0x8058, Width, Height, 0, 0x1908, 0x1401, null);
            fixed (uint* framebuffer = &Framebuffer) Gl.GenFramebuffers(1, framebuffer);
            Gl.BindFramebuffer(0x8d40, Framebuffer); Gl.FramebufferTexture2D(0x8d40, 0x8ce0, 0x0de1, Texture, 0);
            Assert.AreEqual(0x8cd5u, Gl.CheckFramebufferStatus(0x8d40)); Gl.Viewport(0, 0, Width, Height); Gl.CheckError();
        }
        catch (NotSupportedException error) { Dispose(); Assert.Inconclusive(error.Message); throw; }
        catch { Dispose(); throw; }
    }
    internal void ResizeTarget(int width, int height)
    {
        Gl.BindTexture(0x0de1, Texture);
        Gl.TexImage2D(0x0de1, 0, 0x8058, width, height, 0, 0x1908, 0x1401, null);
        Gl.Viewport(0, 0, width, height); Gl.CheckError();
    }
    internal byte[] Read(int physicalHeight = Height)
    {
        Gl.BindFramebuffer(0x8d40, Framebuffer); Gl.PixelStorei(0x0d05, 1);
        var pixels = new byte[Width * Height * 4];
        fixed (byte* p = pixels) glReadPixels(0, physicalHeight - Height, Width, Height, 0x1908, 0x1401, p);
        Gl.CheckError(); return pixels;
    }
    internal static byte[] Pixel(byte[] pixels, int x, int y)
        => pixels.AsSpan(((Height - 1 - y) * Width + x) * 4, 4).ToArray();
    public void Dispose()
    {
        if (Gl is not null)
        {
            fixed (uint* framebuffer = &Framebuffer) Gl.DeleteFramebuffers(1, framebuffer);
            fixed (uint* texture = &Texture) Gl.DeleteTextures(1, texture);
            Gl.Dispose();
        }
        wglMakeCurrent(0, 0); if (_context != 0) wglDeleteContext(_context); _context = 0;
        if (_dc != 0) ReleaseDC(_window.Handle, _dc); _dc = 0; _window.Dispose();
        if (_library != 0) NativeLibrary.Free(_library); _library = 0;
    }
    [StructLayout(LayoutKind.Sequential)] private struct PixelFormat
    { public ushort Size, Version; public uint Flags; public byte PixelType, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift, AlphaBits, AlphaShift, AccumBits, AccumRedBits, AccumGreenBits, AccumBlueBits, AccumAlphaBits, DepthBits, StencilBits, AuxBuffers, LayerType, Reserved; public uint LayerMask, VisibleMask, DamageMask; }
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(nint dc, ref PixelFormat p);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetPixelFormat(nint dc, int format, ref PixelFormat p);
    [DllImport("opengl32.dll")] private static extern nint wglCreateContext(nint dc);
    [DllImport("opengl32.dll")] private static extern nint wglGetProcAddress(string name);
    [DllImport("opengl32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool wglMakeCurrent(nint dc, nint context);
    [DllImport("opengl32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool wglDeleteContext(nint context);
    [DllImport("opengl32.dll")] private static extern void glReadPixels(int x, int y, int width, int height, uint format, uint type, void* data);
}
