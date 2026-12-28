using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>A registered, reflection-free factory for a shared non-drawing resource.</summary>
public sealed record DrawingXamlFactoryResourceSymbol(string TypeName, string FactoryMethod, bool RequiresResourceScope = false);

internal static class DrawingXamlFactoryResource
{
    internal static IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? Current => CurrentValue.Value;
    private static readonly XNamespace DrawingNs = DrawingXamlObjectCompiler.XmlNamespace;
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly AsyncLocal<IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>?> CurrentValue = new();

    internal static IDisposable Enter(IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? factories)
    {
        var previous = CurrentValue.Value;
        CurrentValue.Value = factories;
        return new Restore(previous);
    }

    internal static bool TryCompile(XElement entry,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        out (string Identity, string KeyExpression, string ValueExpression) result, string resourceScope = "resources", string? resourceOwner = null)
    {
        result = default;
        if (DrawingXamlConverterScope.TryResource(entry, out var converter))
        {
            var key = entry.Attribute(XamlNs + "Key") ?? throw new FormatException("A converter resource requires x:Key.");
            var (converterIdentity, expression) = CompileKey(entry, key.Value, objects);
            result = (converterIdentity, expression, converter);
            return true;
        }
        if (entry.Name != DrawingNs + "FactoryResource") return false;
        if (entry.HasElements || entry.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)) ||
            entry.Attributes().Count(attribute => !attribute.IsNamespaceDeclaration) != 2 ||
            entry.Attribute(XamlNs + "Key") is not { } keyAttribute ||
            entry.Attribute("Factory") is not { } factoryAttribute)
            throw new FormatException("FactoryResource requires only x:Key and Factory attributes and no content.");
        var alias = factoryAttribute.Value.Trim();
        if (CurrentValue.Value is null || !CurrentValue.Value.TryGetValue(alias, out var symbol) ||
            !DrawingCssCompiler.IsValidQualifiedType(symbol.TypeName) ||
            !DrawingCssCompiler.IsValidQualifiedType(symbol.FactoryMethod))
            throw new FormatException($"Unknown or invalid factory resource symbol: '{alias}'.");
        var (identity, keyExpression) = CompileKey(entry, keyAttribute.Value, objects);
        var scopeArgument = resourceOwner is not null && symbol.TypeName is
            "global::MicroSugar.Mxui.DrawControls.DrawingDataTemplate" or "global::MicroSugar.Mxui.DrawControls.DrawingItemsPanelTemplate"
            ? resourceOwner : resourceScope;
        result = (identity, keyExpression, symbol.RequiresResourceScope
            ? $"{symbol.FactoryMethod}({scopeArgument})"
            : $"((global::System.Func<{symbol.TypeName}>){symbol.FactoryMethod})()");
        return true;
    }

    internal static (string Identity, string Expression) CompileKey(XElement entry, string raw,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects)
    {
        var key = DrawingXamlResourceKeys.Compile(raw, entry, objects.ToDictionary(pair => pair.Key, pair => pair.Value.TypeName));
        return (key.Identity, key.Expression);
    }

    private sealed class Restore(IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? previous) : IDisposable
    {
        public void Dispose() => CurrentValue.Value = previous;
    }
}
