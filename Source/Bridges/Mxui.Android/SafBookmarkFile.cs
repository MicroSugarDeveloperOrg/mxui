using System.IO;
using System.Text.Json;

namespace MicroSugar.Mxui.Android;

internal sealed class SafBookmarkFile(string file) : ISafBookmarkStore
{
    public SafBookmarkRegistry Read()
    {
        try
        {
            using var stream = File.OpenRead(file);
            return JsonSerializer.Deserialize(stream, SafBookmarkJsonContext.Default.SafBookmarkRegistry)
                ?? throw new InvalidDataException("Empty SAF bookmark registry.");
        }
        catch (FileNotFoundException) { return new(); }
    }

    public void Write(SafBookmarkRegistry registry)
    {
        // A sibling staging file keeps the replacement on the same volume. The registry gate
        // serializes writers, and readers can ignore an incomplete staging file after restart.
        var staging = file + ".new";
        try
        {
            using (var stream = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, registry, SafBookmarkJsonContext.Default.SafBookmarkRegistry);
                stream.Flush(flushToDisk: true);
            }
            File.Move(staging, file, overwrite: true);
        }
        finally
        {
            if (File.Exists(staging)) File.Delete(staging);
        }
    }
}
