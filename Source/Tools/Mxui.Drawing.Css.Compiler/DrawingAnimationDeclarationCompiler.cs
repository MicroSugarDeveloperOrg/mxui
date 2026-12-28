using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time-only compiler for the bounded inline keyframe syntax.</summary>
internal static class DrawingAnimationDeclarationCompiler
{
    internal static string CompileCss(string propertyName, string value,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties)
    {
        if (!value.StartsWith("keyframes(", StringComparison.Ordinal) || !value.EndsWith(')'))
            throw new FormatException("Animation must use keyframes(duration, position=value, ...).");
        var parts = Split(value["keyframes(".Length..^1]);
        if (parts.Count < 3) throw new FormatException("Animation needs a duration and at least two keyframes.");
        var duration = parts[0];
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        var frames = new List<(string Position, string Value)>();
        foreach (var part in parts.Skip(1))
        {
            var equal = part.IndexOf('=');
            if (equal < 1) throw new FormatException("Animation argument needs '='.");
            var name = part[..equal].Trim();
            var argument = part[(equal + 1)..].Trim();
            if (name.EndsWith('%')) frames.Add((name, argument));
            else if (name is "delay" or "repeat" or "reverse" or "easing")
            {
                if (!options.TryAdd(name, argument)) throw new FormatException($"Duplicate animation option '{name}'.");
            }
            else throw new FormatException($"Unknown animation option or keyframe '{name}'.");
        }
        return Compile(propertyName, duration, options.GetValueOrDefault("delay", "0ms"),
            options.GetValueOrDefault("repeat", "1"), options.GetValueOrDefault("reverse", "false"),
            options.GetValueOrDefault("easing", "Linear"), frames, properties);
    }

    internal static string Compile(string propertyName, string duration, string delay,
        string repeat, string reverse, string easing, IReadOnlyList<(string Position, string Value)> frames,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties, IReadOnlyList<string?>? segmentEasings = null, bool iterationsPerLeg = false, bool reverseDirection = false, double activeFraction = 1)
    {
        // 3D flip: an angle of the element's Rotate3DTransform (XAML Rotate3DTransform.AngleY / (Rotate3DTransform.AngleY),
        // CSS animation-rotate-y). Values are degrees ("deg" optional); emitted as DrawingStyleAnimation.ForProjection.
        var projectionAngle = ProjectionAngle(propertyName);
        if (projectionAngle is not null)
            frames = frames.Select(frame => (frame.Position, frame.Value.EndsWith("deg", StringComparison.Ordinal) ? frame.Value[..^3].Trim() : frame.Value)).ToArray();
        DrawingCssPropertySymbol? property;
        if (projectionAngle is not null) property = new("global::MicroSugar.Mxui.Rendering.Rotate3DTransform." + projectionAngle + "Property", DrawingCssValueKind.Double);
        else if (!properties.TryGetValue(propertyName, out property) ||
            !DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
            throw new FormatException($"Unknown or invalid animation property '{propertyName}'.");
        if (property.IsReadOnly)
            throw new FormatException($"Cannot animate read-only property '{propertyName}'.");
        if (property.ValueKind is not (DrawingCssValueKind.Double or DrawingCssValueKind.Opacity or
            DrawingCssValueKind.Color or DrawingCssValueKind.Brush or DrawingCssValueKind.Transform or DrawingCssValueKind.Thickness or DrawingCssValueKind.CornerRadius or DrawingCssValueKind.Point or DrawingCssValueKind.Size or DrawingCssValueKind.Integer or DrawingCssValueKind.Boolean))
            throw new FormatException("This property does not have a built-in animation interpolator.");
        var durationCode = CompileTime(duration, positive: true);
        var delayCode = CompileTime(delay, positive: false);
        if (repeat is "Forever" or "Infinite" or "infinite") repeat = "0";
        if (!int.TryParse(repeat, NumberStyles.None, CultureInfo.InvariantCulture, out var repeatCount) || repeatCount < 0)
            throw new FormatException("Animation repeat count must be a non-negative integer or Forever.");
        if (reverse is not ("true" or "false")) throw new FormatException("Animation reverse must be true or false.");
        var curve = DrawingAnimationEasingCompiler.Compile(easing);
        if (activeFraction < 1 && !(curve.Enum == "Linear" && curve.Function is null))
            curve = (curve.Enum, "new global::MicroSugar.Mxui.Animations.IterationGapEasing(" + CompileSegmentEasing(easing) + ", " + activeFraction.ToString("R", CultureInfo.InvariantCulture) + "d)");
        if (frames.Count < 2 || frames.Count > 256)
            throw new FormatException("Animation needs between two and 256 keyframes.");
        if (segmentEasings is not null && segmentEasings.Count != frames.Count)
            throw new FormatException("Segment easing count must match keyframe count.");
        var positions = frames.Select(frame => ParsePosition(frame.Position)).ToArray();
        if (positions[0] != 0 || positions[^1] != 1 ||
            positions.Zip(positions.Skip(1), (left, right) => left >= right).Any(invalid => invalid))
            throw new FormatException("Keyframes must start at 0%, end at 100%, and strictly increase.");
        var kind = property.ValueKind;
        var isColor = kind is DrawingCssValueKind.Color or DrawingCssValueKind.Brush;
        if (kind == DrawingCssValueKind.Transform)
        {
            var matrices = frames.Select(frame => DrawingCssValueCompiler.ParseTransformComponents(frame.Value)).ToArray();
            for (var index = 1; index < matrices.Length; index++)
                ValidateTransformSegment(matrices[index - 1], matrices[index]);
        }
        var valueType = isColor ? "global::MicroSugar.Mxui.Media.Color" :
            kind == DrawingCssValueKind.Transform ? "global::MicroSugar.Mxui.Rendering.DrawingTransform" : DrawingCssCompiler.ScalarType(kind);
        var values = frames.Select((frame, index) =>
        {
            var literal = kind switch
            {
                DrawingCssValueKind.Double => DrawingCssValueCompiler.CompileNumber(frame.Value),
                DrawingCssValueKind.Opacity => DrawingCssValueCompiler.CompileOpacity(frame.Value),
                DrawingCssValueKind.Color or DrawingCssValueKind.Brush => DrawingCssValueCompiler.CompileColor(frame.Value, false),
                DrawingCssValueKind.Transform => DrawingCssValueCompiler.CompileTransform(frame.Value),
                _ => DrawingCssCompiler.CompileLiteral(frame.Value, kind, stringAttribute: true)
            };
            var segment = segmentEasings?[index];
            var extra = segment is null ? "" : ", " + CompileSegmentEasing(segment);
            return $"new global::MicroSugar.Mxui.DrawControls.DrawingKeyframe<{valueType}>({positions[index].ToString("R", CultureInfo.InvariantCulture)}d, {literal}{extra})";
        });
        var timeline = isColor ? "DrawingColorKeyframeTimeline" :
            kind == DrawingCssValueKind.Transform ? "DrawingTransformKeyframeTimeline" : "DrawingDoubleKeyframeTimeline";
        var factory = isColor ? "ForColor" :
            kind == DrawingCssValueKind.Transform ? "ForTransform" : projectionAngle is not null ? "ForProjection" : "ForDouble";
        var prefix = "global::MicroSugar.Mxui.DrawControls.";
        var generic = kind is DrawingCssValueKind.Thickness or DrawingCssValueKind.CornerRadius or DrawingCssValueKind.Point or DrawingCssValueKind.Size or DrawingCssValueKind.Integer or DrawingCssValueKind.Boolean;
        if (generic)
        {
            var interpolator = kind == DrawingCssValueKind.Boolean ? "Discrete<bool>" : kind.ToString();
            return $"{prefix}DrawingStyleAnimation.ForValue({property.FieldName}, new {prefix}DrawingKeyframeTimeline<{valueType}>(new {prefix}DrawingKeyframe<{valueType}>[] {{ {string.Join(", ", values)} }}, " +
                $"{durationCode}, {prefix}DrawingInterpolators.{interpolator}, delay: {delayCode}, repeatCount: {repeatCount}, autoReverse: {reverse}, easing: {prefix}DrawingEasing.{curve.Enum}" +
                (curve.Function is null ? "" : ", easingFunction: " + curve.Function) + (iterationsPerLeg ? ", iterationsPerLeg: true" : "") + (reverseDirection ? ", reverseDirection: true" : "") + "))";
        }
        return $"{prefix}DrawingStyleAnimation.{factory}({property.FieldName}, " +
            $"new {prefix}{timeline}(new {prefix}DrawingKeyframe<{valueType}>[] {{ {string.Join(", ", values)} }}, " +
            $"{durationCode}, {delayCode}, {repeatCount}, {reverse}, {prefix}DrawingEasing.{curve.Enum}" + (curve.Function is null ? "" : ", easingFunction: " + curve.Function) + (iterationsPerLeg ? ", iterationsPerLeg: true" : "") + (reverseDirection ? ", reverseDirection: true" : "") + "))";
    }

    private static string? ProjectionAngle(string name) => name.Trim() switch
    {
        "Rotate3DTransform.AngleX" or "(Rotate3DTransform.AngleX)" or "rotate-x" => "AngleX",
        "Rotate3DTransform.AngleY" or "(Rotate3DTransform.AngleY)" or "rotate-y" => "AngleY",
        _ => null
    };

    private static string CompileSegmentEasing(string value)
    {
        var curve = DrawingAnimationEasingCompiler.Compile(value);
        return curve.Function ?? "new global::MicroSugar.Mxui.Animations.QuadraticEasing(global::MicroSugar.Mxui.Animations.QuadraticEasingMode." + curve.Enum + ")";
    }

    private static double ParsePosition(string value)
    {
        if (!value.EndsWith('%') || !double.TryParse(value[..^1], NumberStyles.Float,
                CultureInfo.InvariantCulture, out var percent) || !double.IsFinite(percent) ||
            percent < 0 || percent > 100)
            throw new FormatException("Keyframe position must be between 0% and 100%.");
        return percent / 100;
    }

    private static void ValidateTransformSegment(double[] from, double[] to)
    {
        var d11 = to[0] - from[0]; var d12 = to[1] - from[1];
        var d21 = to[2] - from[2]; var d22 = to[3] - from[3];
        var c0 = from[0] * from[3] - from[1] * from[2];
        var c1 = from[0] * d22 + d11 * from[3] - from[1] * d21 - d12 * from[2];
        var c2 = d11 * d22 - d12 * d21;
        var end = c0 + c1 + c2;
        if (!double.IsFinite(d11) || !double.IsFinite(d12) || !double.IsFinite(d21) ||
            !double.IsFinite(d22) || !double.IsFinite(to[4] - from[4]) ||
            !double.IsFinite(to[5] - from[5]) || !double.IsFinite(c0) ||
            !double.IsFinite(c1) || !double.IsFinite(c2) || !double.IsFinite(end) ||
            end == 0 || Math.Sign(c0) != Math.Sign(end))
            throw new FormatException("Adjacent transform keyframes cross a singular matrix.");
        if (c2 == 0) return;
        var vertex = -c1 / (2 * c2);
        if (vertex is > 0 and < 1)
        {
            var determinant = c0 + vertex * (c1 + vertex * c2);
            if (!double.IsFinite(determinant) || determinant == 0 || Math.Sign(c0) != Math.Sign(determinant))
                throw new FormatException("Adjacent transform keyframes cross a singular matrix.");
        }
    }

    /// <summary>Parses the same time forms as animation Duration/Delay ("0:0:0.3", "300ms", "1.5s").</summary>
    internal static TimeSpan ParseTime(string value)
    {
        value = value.Trim();
        if (value.Contains(':') && TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var span) && span >= TimeSpan.Zero) return span;
        var factor = value.EndsWith("ms", StringComparison.Ordinal) ? 1d :
            value.EndsWith('s') ? 1000d : throw new FormatException("Animation time needs ms, s or h:m:s.");
        var token = factor == 1 ? value[..^2] : value[..^1];
        if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var time) || !double.IsFinite(time) || time < 0 ||
            time * factor > TimeSpan.MaxValue.TotalMilliseconds)
            throw new FormatException("Animation time is out of range.");
        return TimeSpan.FromMilliseconds(time * factor);
    }

    private static string CompileTime(string value, bool positive)
    {
        if (value.Contains(':') && TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out var span) && span >= TimeSpan.Zero && (!positive || span > TimeSpan.Zero))
            return "global::System.TimeSpan.FromTicks(" + span.Ticks.ToString(CultureInfo.InvariantCulture) + "L)";
        var factor = value.EndsWith("ms", StringComparison.Ordinal) ? 1d :
            value.EndsWith('s') ? 1000d : throw new FormatException("Animation time needs ms or s.");
        var token = factor == 1 ? value[..^2] : value[..^1];
        if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var time) ||
            !double.IsFinite(time) || time < 0 || positive && time == 0 ||
            !double.IsFinite(time * factor) || time * factor > TimeSpan.MaxValue.TotalMilliseconds)
            throw new FormatException("Animation time is out of range.");
        TimeSpan resolved;
        try { resolved = TimeSpan.FromMilliseconds(time * factor); }
        catch (OverflowException) { throw new FormatException("Animation time is out of range."); }
        if (positive && resolved.Ticks == 0)
            throw new FormatException("Animation duration is below clock resolution.");
        return $"global::System.TimeSpan.FromMilliseconds({(time * factor).ToString("R", CultureInfo.InvariantCulture)}d)";
    }

    private static IReadOnlyList<string> Split(string value)
    {
        var parts = new List<string>();
        var start = 0;
        var depth = 0;
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '(') depth++;
            else if (value[index] == ')' && --depth < 0) throw new FormatException("Unbalanced animation value.");
            else if (value[index] == ',' && depth == 0)
            {
                parts.Add(value[start..index].Trim());
                start = index + 1;
            }
        }
        if (depth != 0) throw new FormatException("Unbalanced animation value.");
        parts.Add(value[start..].Trim());
        if (parts.Any(string.IsNullOrEmpty)) throw new FormatException("Empty animation argument.");
        return parts;
    }
}
