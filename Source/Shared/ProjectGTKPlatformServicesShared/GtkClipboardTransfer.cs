namespace MicroSugar.Mxui.PlatformState;

// Native text selections may include their C-string terminator in the stream.
// Remove only that transport suffix; custom MIME payloads and embedded NULs
// remain byte-for-byte data. GTK3 additionally supplies an explicit byte count.
internal static class GtkClipboardTransfer
{
    internal static byte[] Read(string format, byte[] bytes, int length)
    {
        if (length < 0 || length > bytes.Length) throw new ArgumentOutOfRangeException(nameof(length));
        if (format == DataTransferPackage.Text || format == DataTransferPackage.Html ||
            format == DataTransferPackage.Rtf || format == "text/uri-list")
            while (length > 0 && bytes[length - 1] == 0) length--;
        if (length == bytes.Length) return bytes;
        var value = new byte[length];
        Array.Copy(bytes, value, length);
        return value;
    }
}
