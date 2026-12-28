using System.Runtime.InteropServices;
using global::Android.Graphics;
using Java.Interop;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Android.Rendering;

internal sealed class AndroidRasterFrameBuffer : IDisposable
{
    private Bitmap? _bitmap;

    internal unsafe Bitmap? TryCopy(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        if ((long)info.PixelWidth * info.PixelHeight > AndroidSoftwareFrameBuffer.MaximumBytes / 4)
        {
            Dispose();
            return null;
        }

        if (_bitmap is not { } bitmap || bitmap.Width != info.PixelWidth || bitmap.Height != info.PixelHeight)
        {
            Dispose();
            bitmap = _bitmap = Bitmap.CreateBitmap(info.PixelWidth, info.PixelHeight, Bitmap.Config.Argb8888!)
                ?? throw new InvalidOperationException("Cannot allocate an Android raster frame.");
        }

        var rowLength = checked(info.PixelWidth * 4);
        var targetStride = bitmap.RowBytes;
        var env = JniEnvironment.EnvironmentPointer;
        var peer = bitmap.PeerReference.Handle;
        if (LockPixels(env, peer, out var storage) != 0) return null;
        try
        {
            // The NDK exposes ARGB_8888 bitmaps as premultiplied RGBA bytes.
            var source = (byte*)pixels;
            var target = (byte*)storage;
            for (var y = 0; y < info.PixelHeight; y++)
            {
                Buffer.MemoryCopy(source, target, targetStride, rowLength);
                source += rowBytes;
                target += targetStride;
            }
        }
        finally
        {
            if (UnlockPixels(env, peer) != 0)
                throw new InvalidOperationException("Android failed to release the raster bitmap pixels.");
        }
        return bitmap;
    }

    public void Dispose()
    {
        var bitmap = _bitmap;
        _bitmap = null;
        bitmap?.Dispose();
    }

    [DllImport("libjnigraphics.so", EntryPoint = "AndroidBitmap_lockPixels")]
    private static extern int LockPixels(IntPtr env, IntPtr bitmap, out IntPtr pixels);

    [DllImport("libjnigraphics.so", EntryPoint = "AndroidBitmap_unlockPixels")]
    private static extern int UnlockPixels(IntPtr env, IntPtr bitmap);
}
