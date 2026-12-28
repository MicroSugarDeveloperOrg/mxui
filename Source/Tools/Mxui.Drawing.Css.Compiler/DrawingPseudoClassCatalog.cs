using System;
using System.Collections.Generic;
using System.Threading;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time catalog of declared pseudo-classes ([DrawingPseudoClasses], merged along base types by
/// type discovery). Selector compilation warns (MXUI2001) about states a typed compound does not declare.
/// No runtime reflection is involved: the catalog only exists while the compiler runs.</summary>
internal static class DrawingPseudoClassCatalog
{
    private static readonly AsyncLocal<IReadOnlyDictionary<string, string[]>?> Current = new();

    internal static IDisposable Enter(IReadOnlyDictionary<string, string[]>? catalog)
    {
        var previous = Current.Value;
        Current.Value = catalog;
        return new Restore(() => Current.Value = previous);
    }

    /// <summary>Warns when <paramref name="state"/> is not declared for <paramref name="typeName"/>.
    /// Types unknown to the catalog are not checked.</summary>
    internal static void Check(string? typeName, string state, string selector)
    {
        if (typeName is null || Current.Value is not { } catalog) return;
        var key = typeName.StartsWith("global::", StringComparison.Ordinal) ? typeName["global::".Length..] : typeName;
        if (!catalog.TryGetValue(key, out var declared) || Array.IndexOf(declared, state) >= 0) return;
        var simple = key[(key.LastIndexOf('.') + 1)..];
        DrawingCompilerDiagnostics.Warn(DrawingCompilerDiagnostics.UndeclaredPseudoClass,
            $"Selector '{selector}' uses ':{state}', which {simple} does not declare. Declared: {string.Join(", ", declared)}. " +
            "Check the spelling or add [DrawingPseudoClasses] to the control.");
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        private bool _done;
        public void Dispose() { if (_done) return; _done = true; restore(); }
    }
}

/// <summary>Build-time Avalonia template part aliases ([DrawingTemplatePart(AvaloniaName = ...)]). Template
/// x:Name values and <c>/template/ #name</c> selectors are rewritten to the Mxui part name, so generated code
/// and runtime lookups only ever see Mxui names (no runtime mapping, NativeAOT-safe).</summary>
internal static class DrawingTemplatePartAliases
{
    private static readonly AsyncLocal<IReadOnlyDictionary<string, Dictionary<string, string>>?> Current = new();

    internal static IDisposable Enter(IReadOnlyDictionary<string, Dictionary<string, string>>? aliases)
    {
        var previous = Current.Value;
        Current.Value = aliases;
        return new Restore(() => Current.Value = previous);
    }

    /// <summary>Mxui part name for <paramref name="name"/> on <paramref name="typeName"/>, or the name unchanged.</summary>
    internal static string Resolve(string? typeName, string name)
    {
        if (typeName is null || Current.Value is not { } catalog) return name;
        var key = typeName.StartsWith("global::", StringComparison.Ordinal) ? typeName["global::".Length..] : typeName;
        return catalog.TryGetValue(key, out var aliases) && aliases.TryGetValue(name, out var mxui) ? mxui : name;
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        private bool _done;
        public void Dispose() { if (_done) return; _done = true; restore(); }
    }
}
