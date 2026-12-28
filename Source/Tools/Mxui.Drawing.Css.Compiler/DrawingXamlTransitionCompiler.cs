using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time transition declarations. Property references become static fields, never runtime names.</summary>
internal static class DrawingXamlTransitionCompiler
{
    private const string Prefix = "global::MicroSugar.Mxui.DrawControls.";
    private static readonly AsyncLocal<(IReadOnlyDictionary<string, DrawingCssPropertySymbol>? Properties,
        IReadOnlyDictionary<string, string>? Types)> Context = new();
    internal static IReadOnlyDictionary<string, string>? CurrentTypes => Context.Value.Types;
    internal static IDisposable Enter(IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, string>? types = null)
    {
        var previous = Context.Value;
        if (types is not null && previous.Types is not null)
        {
            var combined = new Dictionary<string, string>(previous.Types, StringComparer.Ordinal);
            foreach (var type in types) combined[type.Key] = type.Value;
            types = combined;
        }
        Context.Value = (properties, types ?? previous.Types);
        return new Restore(() => Context.Value = previous);
    }
    private sealed class Restore(Action restore) : IDisposable { public void Dispose() => restore(); }
    private static bool IsNamespace(string ns) => ns is "urn:mxui:drawing" or "urn:mxui:drawing-resources" or
        "urn:mxui:drawing-theme" or "urn:mxui:drawing-style" ||
        DrawingXamlGridCompiler.IsMappedNamespace(ns, "MicroSugar.Mxui.DrawControls");
    internal static bool IsCollection(XName name) => name.LocalName == "Transitions" && IsNamespace(name.NamespaceName);
    internal static string Compile(XElement collection, bool allowKey)
    {
        if (!IsCollection(collection.Name)) throw new FormatException("A Transitions property requires a Transitions collection.");
        if (collection.Attributes().Any(a => !a.IsNamespaceDeclaration &&
            !(allowKey && a.Name == XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Key")))
            throw new FormatException("Transitions accepts no attributes except a resource x:Key.");
        DrawingXamlStyleCompiler.RequireWhitespaceOnly(collection);
        return "new " + Prefix + "Transitions { " + string.Join(", ", collection.Elements().Select(Declaration)) + " }";
    }
    private static string Declaration(XElement element)
    {
        try
        {
            if (DrawingXamlTransitionScope.TryGet(element.Name, out var custom))
                return CustomDeclaration(element, custom);

            var expected = element.Name.LocalName switch
            {
                "DoubleTransition" or "SpringTransition" or "FloatTransition" => DrawingCssValueKind.Double,
                "IntegerTransition" => DrawingCssValueKind.Integer,
                "BrushTransition" => DrawingCssValueKind.Brush,
                "ThicknessTransition" => DrawingCssValueKind.Thickness,
                "CornerRadiusTransition" => DrawingCssValueKind.CornerRadius,
                "DrawingTransformTransition" or "TransformOperationsTransition" => DrawingCssValueKind.Transform,
                "BoolTransition" => DrawingCssValueKind.Boolean,
                "ColorTransition" => DrawingCssValueKind.Color,
                "PointTransition" or "VectorTransition" => DrawingCssValueKind.Point,
                "BoxShadowsTransition" => DrawingCssValueKind.BoxShadow,
                "SizeTransition" => DrawingCssValueKind.Size,
                "RelativePointTransition" => DrawingCssValueKind.RelativePoint,
                "EffectTransition" or "EffectsTransition" => DrawingCssValueKind.Effects,
                _ => throw new FormatException("Unsupported transition type: " + element.Name.LocalName)
            };
            if (!IsNamespace(element.Name.NamespaceName) || element.HasElements ||
                element.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None ||
                    a.Name.LocalName is not ("Property" or "Duration" or "Delay" or "Easing" or "DurationResourceKey") &&
                    !(element.Name.LocalName == "SpringTransition" && a.Name.LocalName is ("Frequency" or "DampingRatio" or "PositionTolerance" or "VelocityTolerance")))))
                throw new FormatException("A transition has an unsupported attribute, namespace or child element.");
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(element);
            var name = element.Attribute("Property")?.Value.Trim() ?? throw new FormatException("A transition requires Property.");
            var properties = Context.Value.Properties ?? throw new FormatException("No static property catalog is available for Transitions.");
            string? owner = null;
            if (name.LastIndexOf('.') is var dot && dot >= 0)
            {
                var typeName = name[..dot]; name = name[(dot + 1)..];
                if (Context.Value.Types is not { } types || !XamlNamespaceMappings.TryResolveType(element, typeName, types, out owner))
                    throw new FormatException("Unknown transition property owner: " + typeName);
            }
            if (!properties.TryGetValue(name, out var property)) throw new FormatException("Unknown transition property: " + name);
            if (owner is not null) property = property.ForOwner(owner);
            if (property.IsNullable && expected is not DrawingCssValueKind.Brush)
                throw new FormatException("This transition requires a non-nullable value property: " + name);
            if (!DrawingCssCompiler.EquivalentKind(property.ValueKind, expected) ||
                !DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
                throw new FormatException("Transition type does not match its target property: " + name);
            var physical = element.Name.LocalName == "SpringTransition";
            if (physical && element.Attribute("Easing") is not null) throw new FormatException("SpringTransition uses physical frequency/damping, not Easing.");
            var duration = physical && element.Attribute("Duration") is null ? TimeSpan.FromSeconds(10).Ticks : Time(element, "Duration");
            var delay = Time(element, "Delay");
            var spring = "";
            if (physical)
                foreach (var parameter in new[] { ("Frequency", .001, 1000d), ("DampingRatio", 0d, 1000d),
                    ("PositionTolerance", 1e-12, 1e6), ("VelocityTolerance", 1e-12, 1e6) })
                    if (element.Attribute(parameter.Item1) is { } attribute)
                    {
                        if (!double.TryParse(attribute.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                            double.IsNaN(value) || double.IsInfinity(value) || value < parameter.Item2 || value > parameter.Item3)
                            throw new FormatException("Invalid spring parameter: " + parameter.Item1);
                        spring += ", " + parameter.Item1 + " = " + value.ToString("R", CultureInfo.InvariantCulture) + "d";
                    }
            var durationKey = element.Attribute("DurationResourceKey")?.Value;
            if (durationKey is not null && (string.IsNullOrWhiteSpace(durationKey) || durationKey.StartsWith('{')))
                throw new FormatException("DurationResourceKey requires a literal resource key.");
            if (duration > long.MaxValue - delay) throw new FormatException("Transition duration plus delay overflows TimeSpan.");
            var easing = element.Attribute("Easing")?.Value.Trim() ?? "LinearEasing";
            var curve = DrawingAnimationEasingCompiler.Compile(easing);
            // Avalonia's TransformOperationsTransition animates RenderTransform; Mxui's transform transition does the same.
            // Single-precision and vector transitions map to the double and point transitions (Mxui values are double and Point).
            var transitionType = element.Name.LocalName switch
            {
                "TransformOperationsTransition" => "DrawingTransformTransition",
                "FloatTransition" => "DoubleTransition",
                "VectorTransition" => "PointTransition",
                "EffectTransition" => "EffectsTransition",
                var other => other,
            };
            return "new " + Prefix + transitionType + " { Property = " + property.FieldName +
                ", Duration = global::System.TimeSpan.FromTicks(" + duration.ToString(CultureInfo.InvariantCulture) + "L), Delay = global::System.TimeSpan.FromTicks(" +
                delay.ToString(CultureInfo.InvariantCulture) + "L), Easing = " + Prefix + "DrawingEasing." + curve.Enum + (curve.Function is null ? "" : ", EasingFunction = " + curve.Function) +
                spring + (durationKey is null ? "" : ", DurationResourceKey = " + DrawingCssCompiler.Quote(durationKey)) + " }";
        }
        catch (FormatException error)
        { throw DrawingXamlObjectCompiler.WithLocation(element, error, "XAML", "<" + element.Name.LocalName + ">", DrawingCompilerDiagnostics.Property); }
    }
    private static string CustomDeclaration(XElement element, CustomTransitionSpec custom)
    {
        if (element.HasElements)
            throw new FormatException("A transition does not accept child elements.");
        DrawingXamlStyleCompiler.RequireWhitespaceOnly(element);

        var name = element.Attribute("Property")?.Value.Trim() ?? throw new FormatException("A transition requires Property.");
        var properties = Context.Value.Properties ?? throw new FormatException("No static property catalog is available for Transitions.");
        string? owner = null;
        if (name.LastIndexOf('.') is var dot && dot >= 0)
        {
            var typeName = name[..dot]; name = name[(dot + 1)..];
            if (Context.Value.Types is not { } types || !XamlNamespaceMappings.TryResolveType(element, typeName, types, out owner))
                throw new FormatException("Unknown transition property owner: " + typeName);
        }
        if (!properties.TryGetValue(name, out var property)) throw new FormatException("Unknown transition property: " + name);
        if (owner is not null) property = property.ForOwner(owner);
        if (property.IsNullable && custom.ValueKind is not DrawingCssValueKind.Brush)
            throw new FormatException("This transition requires a non-nullable value property: " + name);
        if (!DrawingCssCompiler.EquivalentKind(property.ValueKind, custom.ValueKind) ||
            !DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
            throw new FormatException("Transition type does not match its target property: " + name);

        var assignments = new List<string> { "Property = " + property.FieldName };
        var hasDuration = false;
        var hasDelay = false;
        long duration = 0, delay = 0;

        foreach (var attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration) continue;
            if (attribute.Name.Namespace != XNamespace.None)
                throw new FormatException("A transition has an unsupported attribute namespace.");
            var attrName = attribute.Name.LocalName;
            if (attrName == "Property") continue;
            if (attrName == "Duration")
            {
                duration = Time(element, "Duration");
                hasDuration = true;
                continue;
            }
            if (attrName == "Delay")
            {
                delay = Time(element, "Delay");
                hasDelay = true;
                continue;
            }
            if (attrName == "Easing") continue;
            if (attrName == "DurationResourceKey")
            {
                var dk = attribute.Value;
                if (string.IsNullOrWhiteSpace(dk) || dk.StartsWith('{'))
                    throw new FormatException("DurationResourceKey requires a literal resource key.");
                continue;
            }
            if (!custom.Properties.TryGetValue(attrName, out var propSpec))
                throw new FormatException($"Unsupported transition attribute '{attrName}' on '{custom.TypeName}'.");
            assignments.Add(attrName + " = " + DrawingXamlTransitionScope.CompilePropertyValue(attrName, propSpec, attribute.Value));
        }

        if (hasDuration && hasDelay && duration > long.MaxValue - delay)
            throw new FormatException("Transition duration plus delay overflows TimeSpan.");
        if (hasDuration)
            assignments.Add("Duration = global::System.TimeSpan.FromTicks(" + duration.ToString(CultureInfo.InvariantCulture) + "L)");
        if (hasDelay)
            assignments.Add("Delay = global::System.TimeSpan.FromTicks(" + delay.ToString(CultureInfo.InvariantCulture) + "L)");
        if (element.Attribute("Easing") is { } easingAttr)
        {
            var curve = DrawingAnimationEasingCompiler.Compile(easingAttr.Value.Trim());
            assignments.Add("Easing = " + Prefix + "DrawingEasing." + curve.Enum);
            if (curve.Function is not null)
                assignments.Add("EasingFunction = " + curve.Function);
        }
        if (element.Attribute("DurationResourceKey") is { } durationKeyAttr)
            assignments.Add("DurationResourceKey = " + DrawingCssCompiler.Quote(durationKeyAttr.Value));

        return "new " + DrawingXamlTransitionScope.Qualify(custom.TypeName) + " { " + string.Join(", ", assignments) + " }";
    }
    private static long Time(XElement element, string name)
    {
        var raw = element.Attribute(name)?.Value.Trim() ?? "0";
        if (!TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out var value) || value < TimeSpan.Zero)
            throw new FormatException("Transition " + name + " requires a non-negative TimeSpan.");
        return value.Ticks;
    }
}
