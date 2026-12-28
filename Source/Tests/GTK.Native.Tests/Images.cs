using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    [LibraryImport("libgtk-3.so.0")] private static partial IntPtr gtk_image_get_pixbuf(IntPtr image);

    private static void Images()
    {
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAYAAACddGYaAAAAE0lEQVR4nGNkYmH7zwAFTAxIAAAXVAEPX+BTDgAAAABJRU5ErkJggg==");
        using var stream = new MemoryStream(bytes);
        using var image = new Image();
        var before = finalized;
        using (var pixels = new Pixbuf(stream))
        {
            Check(pixels.Width == 3 && pixels.Height == 2 && Marshal.ReadByte(pixels.Pixels) == 2, "stream pixels");
            Abi.g_object_weak_ref(pixels.Handle, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Finalized, IntPtr.Zero);
            image.Pixbuf = pixels;
            Check(gtk_image_get_pixbuf(image.Handle) == pixels.Handle, "image reference");
        }
        Check(stream.CanRead && finalized == before, "borrowed stream and retained pixbuf");
        image.Clear();
        Check(finalized == before + 1, "image release");
        var path = Path.Combine(Path.GetTempPath(), $"图标-{Guid.NewGuid():N}.png");
        try
        {
            File.WriteAllBytes(path, bytes);
            using var file = new Pixbuf(path);
            Check(file.Width == 3 && file.Height == 2, "file pixels");
            using var window = new Window();
            Pixbuf.SetWindowIcon(window.Handle, path);
            Abi.gtk_window_set_icon(window.Handle, file.Handle);
        }
        finally { File.Delete(path); }
        using var blank = new Pixbuf(7, 9);
        Check(blank.Rowstride >= 28 && blank.Height == 9, "preview stride");
        try { using var invalid = new Pixbuf(new MemoryStream(new byte[] { 1, 2, 3 })); throw new Exception("invalid stream accepted"); }
        catch (InvalidDataException) { }
        try { using var missing = new Pixbuf(path); throw new Exception("missing path accepted"); }
        catch (IOException) { }
        Console.WriteLine("Image file/stream, reference, icon, drag pixels and errors OK");
    }
}
