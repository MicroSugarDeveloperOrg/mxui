using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

public sealed partial class MxuiTypeDiscovery
{
    // The catalog of all controls and properties takes most of a compilation, and an edit of a markup file does not
    // change it. A project keeps it next to its other intermediate files. The key holds everything it was read from:
    // the declarations of the project, every reference and this compiler.
    private string? catalogFile, catalogKey;

    internal void UseCatalogFile(string file, string context)
    {
        catalogFile = file;
        catalogKey = DrawingCompilerDriver.SymbolSignature(Declarations(context).Append(typeof(MxuiTypeDiscovery).Module.ModuleVersionId.ToString())
            .Concat(File.ReadLines(context).Where(line => line.StartsWith("F|", StringComparison.Ordinal)).Select(line => RootName(line[(line.LastIndexOf('|') + 1)..])))
            .Concat(File.ReadLines(context).Where(line => line.StartsWith("R|", StringComparison.Ordinal) || line.StartsWith("A|", StringComparison.Ordinal))
                .Select(line => new FileInfo(line[2..])).Select(input => input.Exists ? $"{input.FullName}|{input.Length}|{input.LastWriteTimeUtc.Ticks}" : input.FullName)));
    }

    // The root element of a markup file decides the type of the factory that the catalog lists for it.
    private static string RootName(string file)
    {
        using var reader = System.Xml.XmlReader.Create(file);
        reader.MoveToContent();
        return file + "|" + reader.LocalName;
    }

    private JsonElement? LoadBaseCatalog()
    {
        if (catalogFile is null || !File.Exists(catalogFile)) return null;
        try
        {
            using var stream = File.OpenRead(catalogFile);
            using var document = JsonDocument.Parse(stream);
            var root = document.RootElement;
            if (root.GetProperty("key").GetString() != catalogKey) return null;
            baseKinds = root.GetProperty("kinds").EnumerateObject().ToDictionary(entry => entry.Name, entry => (DrawingCssValueKind)entry.Value.GetInt32(), StringComparer.Ordinal);
            baseAmbiguousNames = root.GetProperty("ambiguous").EnumerateArray().Select(name => name.GetString()!).ToArray();
            batchBaseKey = root.GetProperty("catalogKey").GetString();
            return root.GetProperty("catalog").Clone();
        }
        // An unreadable file only costs the time to build the catalog again.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    private void SaveBaseCatalog(JsonElement catalog)
    {
        if (catalogFile is null) return;
        var temporary = catalogFile + "." + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        try
        {
            using (var stream = File.Create(temporary))
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WriteString("key", catalogKey); writer.WriteString("catalogKey", batchBaseKey);
                writer.WriteStartObject("kinds"); foreach (var (name, kind) in baseKinds!) writer.WriteNumber(name, (int)kind); writer.WriteEndObject();
                writer.WriteStartArray("ambiguous"); foreach (var name in baseAmbiguousNames!) writer.WriteStringValue(name); writer.WriteEndArray();
                writer.WritePropertyName("catalog"); catalog.WriteTo(writer);
                writer.WriteEndObject();
            }
            File.Move(temporary, catalogFile, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { try { File.Delete(temporary); } catch (IOException) { } }
    }
}
