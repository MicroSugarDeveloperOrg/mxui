using System;
using System.Threading;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

// Build-only context. A legacy symbols-only invocation has no complete reference
// graph, so its templates retain the conservative runtime refresh behavior.
internal static class DrawingTemplateCodeDependencies
{
    private static readonly AsyncLocal<string[]?> Current = new();
    internal static string[]? Assemblies => Current.Value;
    internal static IDisposable Enter(string[]? assemblies)
    {
        var previous = Current.Value;
        Current.Value = assemblies;
        return new Lease(() => Current.Value = previous);
    }
    private sealed class Lease(Action restore) : IDisposable
    { public void Dispose() => restore(); }
}
