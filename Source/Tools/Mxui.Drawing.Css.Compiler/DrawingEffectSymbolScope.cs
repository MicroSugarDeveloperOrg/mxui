using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>A build-time constructor or static factory for an application-defined drawing effect.</summary>
public sealed record DrawingEffectSymbol(string TypeName, IReadOnlyList<DrawingCssValueKind> Arguments,
    string? FactoryMethod = null);

internal static class DrawingEffectSymbolScope
{
    private static readonly AsyncLocal<IReadOnlyDictionary<string, DrawingEffectSymbol>?> CurrentValue = new();

    internal static IReadOnlyDictionary<string, DrawingEffectSymbol>? Current => CurrentValue.Value;

    internal static IDisposable Enter(IReadOnlyDictionary<string, DrawingEffectSymbol>? effects)
    {
        if (effects is null) return new Restore(CurrentValue.Value);
        foreach (var (name, symbol) in effects)
        {
            if (name is "opacity" or "clip" or "blur" or "drop-shadow" ||
                name.Length == 0 || !char.IsLetter(name[0]) ||
                name.Any(character => !char.IsLetterOrDigit(character) && character is not ('-' or '_')) ||
                !DrawingCssCompiler.IsValidQualifiedType(symbol.TypeName) ||
                symbol.FactoryMethod is not null && !DrawingCssCompiler.IsValidQualifiedType(symbol.FactoryMethod) ||
                symbol.Arguments is null || symbol.Arguments.Any(kind => kind is not
                    (DrawingCssValueKind.String or DrawingCssValueKind.Double or DrawingCssValueKind.Boolean or
                     DrawingCssValueKind.Color or DrawingCssValueKind.Opacity)))
                throw new FormatException($"Invalid drawing effect symbol '{name}'.");
        }
        var previous = CurrentValue.Value;
        CurrentValue.Value = effects;
        return new Restore(previous);
    }

    private sealed class Restore(IReadOnlyDictionary<string, DrawingEffectSymbol>? previous) : IDisposable
    {
        public void Dispose() => CurrentValue.Value = previous;
    }
}
