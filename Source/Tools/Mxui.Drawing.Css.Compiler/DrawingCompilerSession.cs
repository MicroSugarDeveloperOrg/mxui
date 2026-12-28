using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Developer-tool-only, serialized compiler session. Never loaded by the application.
/// Retains one project's Roslyn metadata while scalar markup/style values change.</summary>
public sealed class DrawingCompilerSession : IDisposable
{
    private readonly object gate = new();
    private readonly Dictionary<string, MxuiTypeDiscovery> discoveries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DrawingCompilerSymbols> symbols = new(StringComparer.OrdinalIgnoreCase);
    private readonly DrawingCompilerSymbolPool pool = new();
    private string? signature, requests;
    private bool disposed;

    public int CompileBatch(string manifest, IReadOnlyCollection<string>? changedInputs = null)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            try
            {
                var records = File.ReadAllLines(manifest);
                var next = Signature(records);
                if (signature != next)
                {
                    discoveries.Clear(); symbols.Clear(); signature = next;
                    changedInputs = null; // A type/reference change can affect every factory, including untouched XML.
                }
                // Which files are compiled does not affect discovery. A new request has no output yet, though.
                var compiled = records.Where(IsRequest).ToArray();
                var listed = string.Join('\n', compiled);
                if (requests != listed)
                {
                    requests = listed; changedInputs = null;
                    var outputs = compiled.Select(record => record[2..].Split('|')).Where(fields => fields.Length == 6)
                        .Select(fields => Path.GetFullPath(fields[2])).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var retired in symbols.Keys.Where(output => !outputs.Contains(output)).ToArray()) symbols.Remove(retired);
                }
                return DrawingCompilerDriver.RunBatch(manifest, discoveries, changedInputs, writeOnlyWhenDifferent: true, symbolCache: symbols, symbolPool: pool);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or FormatException)
            {
                DrawingCompilerDiagnostics.Report(error, manifest);
                return 1;
            }
        }
    }

    private static bool IsRequest(string record) => record.StartsWith("S|", StringComparison.Ordinal);
    private static string Signature(string[] records)
    {
        var result = new StringBuilder();
        foreach (var record in records)
        {
            if (IsRequest(record)) continue;
            result.AppendLine(record);
            if (!record.StartsWith("T|", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(record[2..])) continue;
            foreach (var entry in File.ReadAllLines(record[2..]))
            {
                result.AppendLine(entry);
                if (entry.StartsWith("R|", StringComparison.Ordinal) || entry.StartsWith("S|", StringComparison.Ordinal))
                {
                    var file = new FileInfo(entry[2..]);
                    result.Append(file.Exists ? file.Length : -1).Append('|').Append(file.LastWriteTimeUtc.Ticks).AppendLine();
                }
                // Discovery consumes XAML root declarations, not scalar property values.
                // Changes to a class, namespace or template/resource kind retire the cache.
                var xaml = entry.StartsWith("X|", StringComparison.Ordinal) ? entry[2..] :
                    entry.StartsWith("F|", StringComparison.Ordinal) ? entry.Split('|').Last() : null;
                if (xaml is null) continue;
                using var reader = XmlReader.Create(xaml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                reader.MoveToContent();
                result.Append(reader.NamespaceURI).Append('|').Append(reader.LocalName).Append('|')
                    .Append(reader.GetAttribute("Class", "http://schemas.microsoft.com/winfx/2006/xaml")).AppendLine();
            }
        }
        return result.ToString();
    }

    public void Dispose()
    {
        lock (gate) { disposed = true; discoveries.Clear(); symbols.Clear(); signature = requests = null; }
    }
}
