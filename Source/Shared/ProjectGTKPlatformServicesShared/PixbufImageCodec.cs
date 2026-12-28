using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
#if NET10_0_OR_GREATER
using Api = MicroSugar.Mxui.GTK4.PixbufAbi;
namespace MicroSugar.Mxui.GTK4;
#else
using Api = MicroSugar.Mxui.GTK.Native.Abi;
namespace MicroSugar.Mxui.GTK;
#endif

// No Gtk initialization or display. Each call owns its loader, including the
// size-prepared callback and the borrowed first frame.
internal sealed unsafe class PixbufImageCodec : PlatformImageCodec
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SizeCallback(IntPtr loader, int width, int height, IntPtr data);

    internal override PlatformImagePixels? Decode(byte[] encoded, PlatformImageRequest request)
    {
        if (encoded.Length == 0) return null;
        ExceptionDispatchInfo? rejected = null;
        SizeCallback size = (loader, width, height, _) =>
        {
            try { request.Accept(width, height); }
            catch (Exception error)
            {
                // Never unwind through a C callback. Minimize the rejected
                // allocation and propagate the original error on return.
                rejected = ExceptionDispatchInfo.Capture(error);
                Api.gdk_pixbuf_loader_set_size(loader, 1, 1);
            }
        };
        var loader = Api.gdk_pixbuf_loader_new();
        if (loader == IntPtr.Zero) throw new OutOfMemoryException();
        IntPtr error = default;
        try
        {
            fixed (byte* signal = "size-prepared\0"u8)
            {
                if (Api.g_signal_connect_data(loader, (IntPtr)signal, Marshal.GetFunctionPointerForDelegate(size),
                    IntPtr.Zero, IntPtr.Zero, 0) == UIntPtr.Zero)
                    throw new InvalidOperationException("Cannot check the image size.");
            }
            bool written;
            fixed (byte* data = encoded)
                written = Api.gdk_pixbuf_loader_write(loader, (IntPtr)data, (UIntPtr)encoded.Length, (IntPtr)(&error)) != 0;
            var closed = Api.gdk_pixbuf_loader_close(loader, written ? (IntPtr)(&error) : IntPtr.Zero);
            rejected?.Throw();
            if (!written || closed == 0)
            {
                // GDK_PIXBUF_ERROR_UNKNOWN_TYPE or UNSUPPORTED_OPERATION.
                if (error != IntPtr.Zero && Marshal.ReadInt32(error, 4) is 3 or 4) return null;
                throw Failure(error);
            }
            var pixbuf = Api.gdk_pixbuf_loader_get_pixbuf(loader);
            if (pixbuf == IntPtr.Zero) throw new InvalidDataException("Missing image pixels.");
            var width = Api.gdk_pixbuf_get_width(pixbuf);
            var height = Api.gdk_pixbuf_get_height(pixbuf);
            request.Accept(width, height);
            var channels = Api.gdk_pixbuf_get_n_channels(pixbuf);
            var stride = Api.gdk_pixbuf_get_rowstride(pixbuf);
            var source = (byte*)Api.gdk_pixbuf_get_pixels(pixbuf);
            var rgba = new byte[checked(width * height * 4)];
            for (int y = 0, at = 0; y < height; y++)
            {
                var row = source + y * stride;
                for (var x = 0; x < width; x++, row += channels)
                {
                    rgba[at++] = row[0]; rgba[at++] = row[1]; rgba[at++] = row[2];
                    rgba[at++] = channels == 4 ? row[3] : (byte)255;
                }
            }
            return new(rgba, width, height);
        }
        finally
        {
            if (error != IntPtr.Zero) Api.g_error_free(error);
            Api.g_object_unref(loader);
            GC.KeepAlive(size);
        }
    }

    private static Exception Failure(IntPtr error)
    {
        var message = error == IntPtr.Zero ? null : Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(error, 8));
        return error != IntPtr.Zero && Marshal.ReadInt32(error, 4) == 1
            ? new OutOfMemoryException(message) : new InvalidDataException(message ?? "Invalid image.");
    }

    internal override byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality)
    {
        var pixbuf = Api.gdk_pixbuf_new(0, 1, 8, width, height);
        if (pixbuf == IntPtr.Zero) throw new OutOfMemoryException();
        IntPtr buffer = default, error = default;
        try
        {
            var stride = Api.gdk_pixbuf_get_rowstride(pixbuf);
            var pixels = Api.gdk_pixbuf_get_pixels(pixbuf);
            for (var y = 0; y < height; y++)
                Marshal.Copy(rgba, y * width * 4, pixels + y * stride, width * 4);
            UIntPtr length = default;
            fixed (byte* format = "jpeg\0"u8, key = "quality\0"u8,
                value = System.Text.Encoding.ASCII.GetBytes(quality.ToString(CultureInfo.InvariantCulture) + "\0"))
            {
                var keys = stackalloc IntPtr[] { (IntPtr)key, IntPtr.Zero };
                var values = stackalloc IntPtr[] { (IntPtr)value, IntPtr.Zero };
                if (Api.gdk_pixbuf_save_to_bufferv(pixbuf, (IntPtr)(&buffer), (IntPtr)(&length), (IntPtr)format,
                    (IntPtr)keys, (IntPtr)values, (IntPtr)(&error)) == 0) throw Failure(error);
            }
            var bytes = new byte[checked((int)length.ToUInt64())];
            Marshal.Copy(buffer, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            if (error != IntPtr.Zero) Api.g_error_free(error);
            if (buffer != IntPtr.Zero) Api.g_free(buffer);
            Api.g_object_unref(pixbuf);
        }
    }
}
