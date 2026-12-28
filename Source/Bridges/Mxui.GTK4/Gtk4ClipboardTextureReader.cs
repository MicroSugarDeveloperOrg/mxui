using System.Runtime.InteropServices;
namespace MicroSugar.Mxui.GTK4;

/// <summary>The missing GirCore async wrapper, using the stable GTK4 ABI and explicit GObject ownership.</summary>
internal static class Gtk4ClipboardTextureReader
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Ready(nint source, nint result, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Read(nint clipboard, nint cancellable, Ready callback, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate nint Finish(nint clipboard, nint result, out nint error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Dimension(nint texture);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Download(nint texture, [Out] byte[] pixels, nuint stride);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Release(nint value);
    sealed class Api
    {
        static T Export<T>(nint library, string symbol) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, symbol));
        readonly nint _gtk = NativeLibrary.Load(OperatingSystem.IsWindows() ? "libgtk-4-1.dll" : "libgtk-4.so.1");
        readonly nint _glib = NativeLibrary.Load(OperatingSystem.IsWindows() ? "libglib-2.0-0.dll" : "libglib-2.0.so.0");
        readonly nint _gobject = NativeLibrary.Load(OperatingSystem.IsWindows() ? "libgobject-2.0-0.dll" : "libgobject-2.0.so.0");
        internal readonly Read Start; internal readonly Finish End; internal readonly Dimension Width, Height;
        internal readonly Download Pixels; internal readonly Release Unref, FreeError;
        internal Api()
        { Start = Export<Read>(_gtk, "gdk_clipboard_read_texture_async"); End = Export<Finish>(_gtk, "gdk_clipboard_read_texture_finish");
          Width = Export<Dimension>(_gtk, "gdk_texture_get_width"); Height = Export<Dimension>(_gtk, "gdk_texture_get_height");
          Pixels = Export<Download>(_gtk, "gdk_texture_download"); Unref = Export<Release>(_gobject, "g_object_unref"); FreeError = Export<Release>(_glib, "g_error_free"); }
    }
    // Modules/delegates live for the process; each operation frees its callback GCHandle and returned texture/error.
    static readonly Lazy<Api> Native = new(() => new());
    static readonly Ready Callback = Completed;
    internal static Task<ClipboardImage?> ReadAsync(nint clipboard)
    {
        var completion = new TaskCompletionSource<ClipboardImage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handle = GCHandle.Alloc(completion);
        try { Native.Value.Start(clipboard, 0, Callback, GCHandle.ToIntPtr(handle)); }
        catch { handle.Free(); throw; }
        return completion.Task;
    }
    static void Completed(nint source, nint result, nint data)
    {
        var handle = GCHandle.FromIntPtr(data); var completion = (TaskCompletionSource<ClipboardImage?>)handle.Target!;
        nint texture = 0, error = 0;
        ClipboardImage? image = null;
        try
        {
            var api = Native.Value; texture = api.End(source, result, out error);
            if (texture != 0 && error == 0)
            {
                var width = api.Width(texture); var height = api.Height(texture);
                var length = checked(width * height * 4);
                if (width > 0 && height > 0 && length <= 64 * 1024 * 1024)
                {
                    var pixels = new byte[length]; api.Pixels(texture, pixels, checked((nuint)width * 4));
                    Unpremultiply(pixels, BitConverter.IsLittleEndian);
                    image = new(width, height, pixels);
                }
            }
        }
        catch { /* A native async callback must never let a managed exception cross the ABI. */ }
        finally
        {
            try { if (texture != 0) Native.Value.Unref(texture); } catch { }
            try { if (error != 0) Native.Value.FreeError(error); } catch { }
            handle.Free(); completion.TrySetResult(image);
        }
    }
    internal static void Unpremultiply(byte[] pixels, bool littleEndian)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + (littleEndian ? 3 : 0)];
            var r = pixels[i + (littleEndian ? 2 : 1)]; var g = pixels[i + (littleEndian ? 1 : 2)]; var b = pixels[i + (littleEndian ? 0 : 3)];
            pixels[i] = a == 0 ? (byte)0 : (byte)Math.Min(255, (r * 255 + a / 2) / a);
            pixels[i + 1] = a == 0 ? (byte)0 : (byte)Math.Min(255, (g * 255 + a / 2) / a);
            pixels[i + 2] = a == 0 ? (byte)0 : (byte)Math.Min(255, (b * 255 + a / 2) / a); pixels[i + 3] = a;
        }
    }
}
