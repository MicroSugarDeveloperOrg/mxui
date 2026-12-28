using System;
using System.IO;
using MicroSugar.Mxui.GTK.Native;

internal static unsafe partial class Program
{
    private static void SettingsAndMetadata()
    {
        using var settings = new Settings();
        Check(settings.DoubleClickTime > 0 && settings.DoubleClickDistance >= 0, "double-click settings");
        Check(settings.TitlebarDoubleClick != null, "titlebar action");
        var path = Path.Combine(Path.GetTempPath(), $"mxui-{Guid.NewGuid():N}-元数据.txt");
        try
        {
            FileMetadata.Read(path, out var size, out var mime);
            Check(size == null && mime == null, "absent target");
            File.WriteAllBytes(path, Array.Empty<byte>());
            FileMetadata.Read(path, out size, out _);
            Check(size == 0, "empty file");
            File.WriteAllBytes(path, new byte[] { 65, 66, 67 });
            FileMetadata.Read(path, out size, out mime);
            Check(size == 3 && mime == "text/plain", "file metadata");
            FileMetadata.Read(Path.GetTempPath(), out size, out mime);
            Check(size == null && mime == null, "directory");
        }
        finally { File.Delete(path); }
        Console.WriteLine("GTK settings and GIO file metadata OK");
    }
}
