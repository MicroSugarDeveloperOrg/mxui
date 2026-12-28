using System.Globalization;
using System.Xml.Linq;

namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>
/// Translates Avalonia <c>&lt;Transitions&gt;</c> setters and <c>&lt;Style.Animations&gt;</c> blocks into
/// compile-time <c>urn:mxui:drawing-style</c> motion declarations using library motion presets when supplied.
/// </summary>
internal static class TransitionTranslator
{
    private static readonly XNamespace StyleNs = "urn:mxui:drawing-style";
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    internal static XElement? FromSetter(string file, XElement setter, string targetType, LibraryMap map,
        MxuiInventory inventory, ConversionReport report, LibraryMap.PartRule? part, string targetPropertyName)
    {
        var collection = setter.Elements().SingleOrDefault(e => e.Name.LocalName == "Transitions")
            ?? setter.Elements().SingleOrDefault(e => e.Name.LocalName == "Setter.Value")?.Elements().SingleOrDefault(e => e.Name.LocalName == "Transitions");
        if (collection is null)
        {
            report.Dropped(file, setter, targetPropertyName, "Transitions setter requires a <Transitions> collection");
            return null;
        }
        var items = new List<XElement>();
        foreach (var element in collection.Elements())
        {
            if (TranslateItem(file, element, targetType, map, inventory, report, part) is { } translated)
                items.Add(translated);
        }
        return items.Count == 0 ? null : new XElement(StyleNs + "Transitions", items);
    }

    internal static List<XElement> FromAnimations(string file, IEnumerable<XElement> styleAnimationsSections, string targetType,
        LibraryMap map, MxuiInventory inventory, ConversionReport report, LibraryMap.PartRule? part,
        Func<string, XElement, string, string, string?> convertValue)
    {
        var result = new List<XElement>();
        foreach (var section in styleAnimationsSections)
        {
            foreach (var animation in section.Elements().Where(e => e.Name.LocalName == "Animation"))
            {
                if (TranslateAnimation(file, animation, targetType, map, inventory, report, part, convertValue) is { } translated)
                    result.Add(translated);
            }
        }
        return result;
    }

    private static XElement? TranslateAnimation(string file, XElement animation, string targetType, LibraryMap map,
        MxuiInventory inventory, ConversionReport report, LibraryMap.PartRule? part,
        Func<string, XElement, string, string, string?> convertValue)
    {
        var duration = ((string?)animation.Attribute("Duration"))?.Trim();
        if (string.IsNullOrEmpty(duration))
        {
            report.Drop(file, animation, "Animation without Duration");
            return null;
        }
        var frames = new List<XElement>();
        foreach (var frame in animation.Elements().Where(e => e.Name.LocalName is "KeyFrame" or "Keyframe"))
        {
            var convertedSetters = new List<XElement>();
            foreach (var setter in frame.Elements().Where(e => e.Name.LocalName == "Setter"))
            {
                var rawProperty = ((string?)setter.Attribute("Property"))?.Trim() ?? "";
                var rawValue = (string?)setter.Attribute("Value");
                if (string.IsNullOrEmpty(rawProperty) || rawValue is null)
                {
                    report.Dropped(file, setter, rawProperty, "animation setter without Property/Value");
                    continue;
                }
                if (TryRewriteKeyframeSetter(rawProperty, rawValue, out var rewrittenProp, out var rewrittenValue))
                {
                    rawProperty = rewrittenProp;
                    rawValue = rewrittenValue;
                }
                var mappedProperty = ResolveTargetProperty(targetType, rawProperty, map, part, report, file, setter);
                if (mappedProperty is null || !inventory.HasProperty(targetType, mappedProperty))
                {
                    report.Dropped(file, setter, rawProperty, $"animation property {targetType}.{mappedProperty ?? rawProperty} has no Mxui counterpart");
                    continue;
                }
                var convertedValue = convertValue(file, setter, rawValue, mappedProperty);
                if (convertedValue is null) continue;
                convertedSetters.Add(new XElement(StyleNs + "Setter",
                    new XAttribute("Property", mappedProperty),
                    new XAttribute("Value", convertedValue)));
                report.Converted();
            }
            if (convertedSetters.Count == 0) continue;
            var kf = new XElement(StyleNs + "KeyFrame", convertedSetters);
            CopyKeyFrameAttributes(frame, kf, map);
            frames.Add(kf);
        }
        if (frames.Count == 0) return null;
        var outAnimation = new XElement(StyleNs + "Animation", frames);
        foreach (var attr in animation.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None))
        {
            var value = attr.Name.LocalName == "Easing" ? ResolveEasing(attr.Value.Trim(), map) ?? attr.Value.Trim() : attr.Value.Trim();
            outAnimation.SetAttributeValue(attr.Name.LocalName, value);
        }
        return outAnimation;
    }

    private static void CopyKeyFrameAttributes(XElement source, XElement target, LibraryMap map)
    {
        foreach (var attr in source.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None))
        {
            var value = attr.Name.LocalName is "Easing" or "KeySpline"
                ? ResolveEasing(attr.Value.Trim(), map) ?? attr.Value.Trim()
                : attr.Value.Trim();
            target.SetAttributeValue(attr.Name.LocalName, value);
        }
    }

    private static bool TryRewriteKeyframeSetter(string property, string value, out string rewrittenProperty, out string rewrittenValue)
    {
        if (property == "RotateTransform.Angle" && double.TryParse(value.Trim(), NumberStyles.Float, Invariant, out var angle))
        {
            rewrittenProperty = "RenderTransform";
            rewrittenValue = $"rotate({angle.ToString("0.####", Invariant)}deg)";
            return true;
        }
        if (property == "ScaleTransform.ScaleX" && double.TryParse(value.Trim(), NumberStyles.Float, Invariant, out var sx))
        {
            rewrittenProperty = "RenderTransform";
            rewrittenValue = $"scale({sx.ToString("0.####", Invariant)}, 1)";
            return true;
        }
        if (property == "ScaleTransform.ScaleY" && double.TryParse(value.Trim(), NumberStyles.Float, Invariant, out var sy))
        {
            rewrittenProperty = "RenderTransform";
            rewrittenValue = $"scale(1, {sy.ToString("0.####", Invariant)})";
            return true;
        }
        rewrittenProperty = property;
        rewrittenValue = value;
        return false;
    }

    private static XElement? TranslateItem(string file, XElement element, string targetType, LibraryMap map,
        MxuiInventory inventory, ConversionReport report, LibraryMap.PartRule? part)
    {
        var sourceName = element.Name.LocalName;
        var sourceProperty = ((string?)element.Attribute("Property"))?.Trim();
        if (string.IsNullOrEmpty(sourceProperty))
        {
            report.Dropped(file, element, "Transition", "transition without Property");
            return null;
        }
        var targetProperty = ResolveTargetProperty(targetType, sourceProperty, map, part, report, file, element);
        if (targetProperty is null) return null;

        var isSpringTag = sourceName.StartsWith("Spring", StringComparison.Ordinal);
        var isArcTag = sourceName.StartsWith("Arc", StringComparison.Ordinal);
        var mxTransitionName = NormalizeTransitionName(sourceName);
        if (mxTransitionName is null)
        {
            report.Dropped(file, element, $"Transition {sourceProperty}", $"unsupported transition type {sourceName}");
            return null;
        }
        if (!inventory.HasProperty(targetType, targetProperty))
        {
            report.Dropped(file, element, $"Transition {sourceProperty}", $"no Mxui property {targetType}.{targetProperty}");
            return null;
        }
        if (!IsPropertyCompatible(mxTransitionName, inventory, targetType, targetProperty))
        {
            report.Dropped(file, element, $"Transition {sourceProperty}", $"{targetType}.{targetProperty} type does not match {mxTransitionName}");
            return null;
        }

        // Native SpringTransition applies to scalar double properties and supports physical Frequency + DampingRatio.
        if (isSpringTag && mxTransitionName == "DoubleTransition")
        {
            var (freq, damping) = ResolvePhysicalSpring(element, map);
            var springEl = new XElement(StyleNs + "SpringTransition",
                new XAttribute("Property", targetProperty),
                new XAttribute("Frequency", freq.ToString("0.###", Invariant)),
                new XAttribute("DampingRatio", damping.ToString("0.###", Invariant)));
            if ((string?)element.Attribute("Delay") is { } springDelay)
                springEl.SetAttributeValue("Delay", NormalizeDuration(springDelay));
            report.Converted();
            return springEl;
        }

        var duration = ((string?)element.Attribute("Duration"))?.Trim();
        var delay = ((string?)element.Attribute("Delay"))?.Trim();
        var easing = ResolveEasing(((string?)element.Attribute("Easing"))?.Trim(), map);

        if (isSpringTag)
        {
            var springName = ((string?)element.Attribute("Spring"))?.Trim()
                ?? DefaultSpringFor(sourceName);
            if (map.MotionSprings.TryGetValue(springName, out var preset))
            {
                duration ??= preset.Duration;
                easing ??= preset.Easing;
            }
            else if (TrySpringFromVisual(element, out var visualDuration, out var bounce))
            {
                duration ??= FormatSeconds(Math.Max(0.18, visualDuration * 1.25));
                easing ??= bounce > 0.01 ? "0.22,1.18,0.36,1" : "0.22,1,0.36,1";
            }
            duration ??= "0:0:0.35";
            easing ??= "0.22,1.18,0.36,1";
        }
        else if (isArcTag || element.Attribute("Tween") is not null)
        {
            var tweenName = ((string?)element.Attribute("Tween"))?.Trim() ?? "Fast";
            if (map.MotionTweens.TryGetValue(tweenName, out var preset) || map.MotionTweens.TryGetValue("", out preset))
            {
                duration ??= preset.Duration;
                easing ??= preset.Easing;
            }
            duration ??= "0:0:0.16";
            easing ??= "0.22,1,0.36,1";
        }
        else
        {
            duration ??= "0:0:0.16";
        }

        var result = new XElement(StyleNs + mxTransitionName,
            new XAttribute("Property", targetProperty),
            new XAttribute("Duration", NormalizeDuration(duration)));
        if (!string.IsNullOrEmpty(delay))
            result.SetAttributeValue("Delay", NormalizeDuration(delay));
        if (!string.IsNullOrEmpty(easing))
            result.SetAttributeValue("Easing", easing);
        report.Converted();
        return result;
    }

    private static (double Frequency, double DampingRatio) ResolvePhysicalSpring(XElement element, LibraryMap map)
    {
        if (TrySpringFromVisual(element, out var visualDuration, out var bounce))
        {
            var freq = Math.Clamp(1.0 / (1.2 * visualDuration), 0.1, 100.0);
            var zeta = Math.Clamp(1.0 - bounce, 0.05, 1.0);
            return (freq, zeta);
        }
        var springName = ((string?)element.Attribute("Spring"))?.Trim() ?? "Smooth";
        if (map.MotionSprings.TryGetValue(springName, out var preset) &&
            preset.Frequency is { } f && preset.DampingRatio is { } d)
            return (f, d);
        return springName switch
        {
            "Snappy" => (3.205, 0.88),
            "Morph" => (1.984, 0.84),
            "Responsive" => (3.629, 0.833),
            "Gentle" => (2.935, 0.922),
            "Quick" => (3.333, 1.0),
            "Settle" => (2.525, 1.0),
            _ => (2.083, 1.0)
        };
    }

    private static bool TrySpringFromVisual(XElement element, out double visualDuration, out double bounce)
    {
        visualDuration = 0.4;
        bounce = 0.0;
        var hasVisual = false;
        if ((string?)element.Attribute("VisualDuration") is { } vd &&
            double.TryParse(vd.Trim(), NumberStyles.Float, Invariant, out var parsedVd) && parsedVd > 0)
        {
            visualDuration = parsedVd;
            hasVisual = true;
        }
        if ((string?)element.Attribute("Bounce") is { } b &&
            double.TryParse(b.Trim(), NumberStyles.Float, Invariant, out var parsedBounce))
        {
            bounce = parsedBounce;
            hasVisual = true;
        }
        return hasVisual;
    }

    private static string DefaultSpringFor(string sourceName) => sourceName switch
    {
        "SpringTransformOperationsTransition" => "Snappy",
        "SpringCornerRadiusTransition" or "SpringPointTransition" or "SpringSizeTransition" => "Morph",
        _ => "Smooth"
    };

    private static string? ResolveTargetProperty(string targetType, string sourceProperty, LibraryMap map,
        LibraryMap.PartRule? part, ConversionReport report, string file, XElement element)
    {
        if (part is not null)
        {
            if (part.Properties.TryGetValue(sourceProperty, out var mapped)) return mapped;
            report.Dropped(file, element, $"Transition {sourceProperty}", "template part property has no Mxui counterpart");
            return null;
        }
        if (map.PropertyRenames.GetValueOrDefault(targetType)?.GetValueOrDefault(sourceProperty) is { } renames)
        {
            if (renames.Length == 0)
            {
                report.Dropped(file, element, $"Transition {sourceProperty}", $"intentionally not mapped on {targetType} (map)");
                return null;
            }
            return renames[0];
        }
        if (sourceProperty == "Effect") return "Effects";
        return sourceProperty;
    }

    private static string? NormalizeTransitionName(string sourceName) => sourceName switch
    {
        "ArcBrushTransition" or "BrushTransition" => "BrushTransition",
        "ArcDoubleTransition" or "DoubleTransition" or "FloatTransition" or "SpringDoubleTransition" => "DoubleTransition",
        "ArcBoxShadowsTransition" or "BoxShadowsTransition" => "BoxShadowsTransition",
        "ArcTransformOperationsTransition" or "TransformOperationsTransition" or "SpringTransformOperationsTransition" => "TransformOperationsTransition",
        "ArcThicknessTransition" or "ThicknessTransition" or "SpringThicknessTransition" => "ThicknessTransition",
        "ArcCornerRadiusTransition" or "CornerRadiusTransition" or "SpringCornerRadiusTransition" => "CornerRadiusTransition",
        "ArcColorTransition" or "ColorTransition" => "ColorTransition",
        "ArcPointTransition" or "PointTransition" or "VectorTransition" or "SpringPointTransition" or "SpringVectorTransition" => "PointTransition",
        "ArcSizeTransition" or "SizeTransition" or "SpringSizeTransition" => "SizeTransition",
        "ArcEffectTransition" or "EffectTransition" or "EffectsTransition" => "EffectsTransition",
        "RelativePointTransition" => "RelativePointTransition",
        "BoolTransition" => "BoolTransition",
        "IntegerTransition" => "IntegerTransition",
        _ => null
    };

    private static bool IsPropertyCompatible(string mxTransitionName, MxuiInventory inventory, string targetType, string targetProperty)
    {
        var valueType = inventory.PropertyValueType(targetType, targetProperty);
        if (valueType is null) return false;
        // DrawingXamlTransitionCompiler allows nullable targets only on Brush properties.
        if (mxTransitionName != "BrushTransition" && inventory.IsPropertyNullable(targetType, targetProperty))
            return false;
        return mxTransitionName switch
        {
            "BrushTransition" => valueType == "Brush",
            "DoubleTransition" => valueType == "double",
            "IntegerTransition" => valueType == "int",
            "BoolTransition" => valueType == "bool",
            "ThicknessTransition" => valueType == "Thickness",
            "CornerRadiusTransition" => valueType == "CornerRadius",
            "TransformOperationsTransition" => valueType == "DrawingTransform",
            "BoxShadowsTransition" => valueType == "DrawingBoxShadowCollection",
            "ColorTransition" => valueType == "Color",
            "PointTransition" => valueType == "Point",
            "SizeTransition" => valueType == "Size",
            "RelativePointTransition" => valueType == "RelativePoint",
            "EffectsTransition" => valueType == "IDrawingEffectChain",
            _ => false
        };
    }

    private static string? ResolveEasing(string? raw, LibraryMap map)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        if (map.StaticEasings.TryGetValue(raw, out var mapped)) return mapped;
        return raw;
    }

    private static string NormalizeDuration(string raw)
    {
        raw = raw.Trim();
        if (raw.EndsWith("ms", StringComparison.OrdinalIgnoreCase) &&
            double.TryParse(raw[..^2], NumberStyles.Float, Invariant, out var ms))
            return FormatSeconds(ms / 1000.0);
        return raw;
    }

    private static string FormatSeconds(double seconds)
        => $"0:0:{seconds.ToString("0.###", Invariant)}";
}
