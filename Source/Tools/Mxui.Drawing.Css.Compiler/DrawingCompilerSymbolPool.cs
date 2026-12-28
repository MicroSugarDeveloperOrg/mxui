using System;
using System.Collections.Concurrent;
using System.Text.Json;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Shares the entries that the symbol tables of a project's pages have in common. Nearly all of a page's
/// tables describe the framework and the referenced controls; without sharing, a project holds one copy per page.
/// Entries are immutable. They are held weakly, so a long developer session keeps only what its pages still use.</summary>
internal sealed class DrawingCompilerSymbolPool
{
    private readonly ConcurrentDictionary<(string Table, string Contracts, string Name, string Text), WeakReference<object>> entries = new();
    private int sweepAt = 1 << 16;

    /// <summary>Returns the symbol for an entry with the same table, name, text and value contracts.</summary>
    internal T Share<T>(string table, string contracts, JsonProperty entry, Func<JsonProperty, T> read) where T : class
    {
        var key = (table, contracts, entry.Name, entry.Value.GetRawText());
        if (entries.TryGetValue(key, out var held) && held.TryGetTarget(out var existing)) return (T)existing;
        // Invalid entries throw here and are never stored.
        var created = read(entry);
        if (held is null)
        {
            var added = entries.GetOrAdd(key, static (_, value) => new WeakReference<object>(value), created);
            if (added.TryGetTarget(out existing)) return (T)existing;
            held = added;
        }
        held.SetTarget(created);
        if (entries.Count > sweepAt) Sweep();
        return created;
    }

    private void Sweep()
    {
        lock (entries)
        {
            if (entries.Count <= sweepAt) return;
            foreach (var entry in entries) if (!entry.Value.TryGetTarget(out _)) entries.TryRemove(entry);
            sweepAt = Math.Max(1 << 16, entries.Count * 2);
        }
    }
}
