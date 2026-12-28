using System.IO;
using System.Runtime.InteropServices;
namespace MicroSugar.Mxui.PlatformState;
internal static class GtkExternalOpen
{
    internal static ExternalOpenResult Open(ExternalOpenRequest request)
    {
        if (request.Kind != ExternalOpenKind.Uri && !PickedFileStorage.IsFullyQualifiedPath(request.Target))
            return new(ExternalOpenStatus.Failed, "A fully qualified local path is required.");
        var uri = request.Kind == ExternalOpenKind.Uri ? request.Target : new System.Uri(request.Target).AbsoluteUri;
        var utf8 = System.Text.Encoding.UTF8.GetBytes(uri + "\0");
        nint error;
        var windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        var accepted = windows ? Windows.Launch(utf8, 0, out error) : Linux.Launch(utf8, 0, out error);
        if (error == 0) return new(accepted != 0 ? ExternalOpenStatus.Accepted : ExternalOpenStatus.NoHandler);
        try
        {
            var native = Marshal.PtrToStructure<Error>(error);
            return new(ExternalOpenStatus.Failed, ReadUtf8(native.Message));
        }
        finally { if (windows) Windows.Free(error); else Linux.Free(error); }
    }
    static string? ReadUtf8(nint pointer)
    {
        if (pointer == 0) return null;
        var length = 0;
        while (length < 65536 && Marshal.ReadByte(pointer, length) != 0) length++;
        var bytes = new byte[length]; Marshal.Copy(pointer, bytes, 0, length);
        return System.Text.Encoding.UTF8.GetString(bytes);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Error { public uint Domain; public int Code; public nint Message; }
    private static class Windows
    {
        [DllImport("libgio-2.0-0.dll", EntryPoint="g_app_info_launch_default_for_uri", CallingConvention=CallingConvention.Cdecl)]
        internal static extern int Launch([In] byte[] uri, nint context, out nint error);
        [DllImport("libglib-2.0-0.dll", EntryPoint="g_error_free", CallingConvention=CallingConvention.Cdecl)]
        internal static extern void Free(nint error);
    }
    private static class Linux
    {
        [DllImport("libgio-2.0.so.0", EntryPoint="g_app_info_launch_default_for_uri", CallingConvention=CallingConvention.Cdecl)]
        internal static extern int Launch([In] byte[] uri, nint context, out nint error);
        [DllImport("libglib-2.0.so.0", EntryPoint="g_error_free", CallingConvention=CallingConvention.Cdecl)]
        internal static extern void Free(nint error);
    }
}
