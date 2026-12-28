using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>
/// Lowers standard XAML page-transition objects in a <c>PageTransition</c> property element to Mxui's page-transition
/// properties at build time: <c>&lt;CrossFade Duration/&gt;</c> becomes <c>PageTransition=Fade</c> + <c>TransitionDuration</c>,
/// <c>&lt;PageSlide Duration Orientation/&gt;</c> becomes <c>PageTransition=Slide</c> + <c>TransitionDuration</c> +
/// <c>SlideEffect</c> (Horizontal = FromRight, Vertical = FromBottom). Anything else is a build error with a reason.
/// </summary>
internal static class DrawingXamlPageTransitionCompiler
{
    internal static bool TryCompileProperty(XElement propertyElement, XElement owner, DrawingXamlObjectSymbol symbol,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties, HashSet<string> seen, string variable, List<string> lines)
    {
        if (propertyElement.Name.LocalName != owner.Name.LocalName + ".PageTransition" || !propertyElement.HasElements ||
            !symbol.Properties.Contains("PageTransition") || !properties.TryGetValue("PageTransition", out var transition) ||
            transition.ValueKind != DrawingCssValueKind.PageTransition) return false;
        if (propertyElement.Elements().Count() != 1 || propertyElement.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
            throw new FormatException("PageTransition requires exactly one page transition object.");
        var value = propertyElement.Elements().Single();
        // Standard CompositePageTransition: Mxui's Slide already fades while it slides, so CrossFade + PageSlide is one Slide; a
        // composite of a single transition is that transition.
        if (value.Name.LocalName == "CompositePageTransition")
        {
            var parts = value.Elements().SelectMany(child => child.Name.LocalName.EndsWith(".PageTransitions", StringComparison.Ordinal) ? child.Elements() : new[] { child }).ToArray();
            var slide = parts.FirstOrDefault(part => part.Name.LocalName == "PageSlide");
            if (parts.Length == 0 || parts.Length > 2 || parts.Length == 2 && (slide is null || !parts.Any(part => part.Name.LocalName == "CrossFade")))
                throw new FormatException("CompositePageTransition supports one transition, or CrossFade with PageSlide (Mxui's Slide fades as it slides).");
            value = slide ?? parts[0];
        }
        var kind = value.Name.LocalName;
        var allowed = kind switch
        {
            "CrossFade" => new[] { "Duration" },
            "PageSlide" => new[] { "Duration", "Orientation" },
            "Rotate3DTransition" => new[] { "Duration", "Orientation", "Depth" },
            _ => throw new FormatException($"Unsupported page transition object: '{kind}'. Supported: CrossFade, PageSlide, Rotate3DTransition, CompositePageTransition."),
        };
        if (value.HasElements) throw new FormatException($"{kind} cannot contain elements.");
        foreach (var attribute in value.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
            if (!allowed.Contains(attribute.Name.LocalName))
                throw new FormatException($"{kind}.{attribute.Name.LocalName} is not supported (supported: {string.Join(", ", allowed)}).");

        // Rotate3DTransition: a flip on its axis (Depth is a perspective distance, which composition visuals do not have).
        Set("PageTransition", kind switch
        {
            "CrossFade" => "Fade",
            "Rotate3DTransition" => (value.Attribute("Orientation")?.Value ?? "Horizontal") switch
            {
                "Horizontal" => "Flip", "Vertical" => "FlipVertical",
                var other => throw new FormatException($"Invalid Rotate3DTransition.Orientation: '{other}'. Use Horizontal or Vertical.")
            },
            _ => "Slide"
        });
        if (value.Attribute("Duration")?.Value is { } duration) Set("TransitionDuration", duration);
        if (kind == "PageSlide")
            Set("SlideEffect", (value.Attribute("Orientation")?.Value ?? "Horizontal") switch
            {
                "Horizontal" => "FromRight",
                "Vertical" => "FromBottom",
                var other => throw new FormatException($"Invalid PageSlide.Orientation: '{other}'. Use Horizontal or Vertical."),
            });
        return true;

        void Set(string name, string text)
        {
            if (!symbol.Properties.Contains(name) || !properties.TryGetValue(name, out var property))
                throw new FormatException($"{symbol.TypeName} has no '{name}' property for {kind}.");
            property = property.ForOwner(symbol.TypeName);
            if (!seen.Add(name)) throw new FormatException($"Duplicate XAML property: '{name}' (also set by <{kind}>).");
            lines.Add($"{variable}.SetValue({property.FieldName}, {DrawingXamlValueCompiler.CompileLiteral(text, property.ValueKind, stringAttribute: false)});");
        }
    }
}
