using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MicroSugar.Mxui.GTK.Native;

internal static class Utf8
{
    internal static string? Read(IntPtr value)
    {
        if (value == IntPtr.Zero) return null;
#if NETSTANDARD2_0
        int length = 0;
        while (Marshal.ReadByte(value, length) != 0) length = checked(length + 1);
        var bytes = new byte[length];
        Marshal.Copy(value, bytes, 0, length);
        return Encoding.UTF8.GetString(bytes);
#else
        return Marshal.PtrToStringUTF8(value);
#endif
    }

    // Use with fixed for the duration of a synchronous call taking a borrowed gchar*.
    internal static byte[] Terminated(string value)
    {
        if (value.IndexOf('\0') >= 0) throw new ArgumentException("Embedded NUL.", nameof(value));
        var bytes = new byte[checked(Encoding.UTF8.GetByteCount(value) + 1)];
        Encoding.UTF8.GetBytes(value, 0, value.Length, bytes, 0);
        return bytes;
    }
}
