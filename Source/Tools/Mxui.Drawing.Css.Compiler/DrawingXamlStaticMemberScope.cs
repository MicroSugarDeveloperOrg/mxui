using System;
using System.Collections.Generic;
using System.Threading;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal static class DrawingXamlStaticMemberScope
{
    private static readonly AsyncLocal<IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>?> CurrentValue = new();

    internal static IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? Current => CurrentValue.Value;

    internal static IDisposable Enter(IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? members)
    {
        var previous = CurrentValue.Value;
        CurrentValue.Value = members;
        return new Restore(previous);
    }

    private sealed class Restore(IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? previous) : IDisposable
    {
        public void Dispose() => CurrentValue.Value = previous;
    }
}
