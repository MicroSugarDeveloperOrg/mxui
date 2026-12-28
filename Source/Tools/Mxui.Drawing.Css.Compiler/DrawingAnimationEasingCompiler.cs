using System;
using System.Globalization;
using System.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal static class DrawingAnimationEasingCompiler
{
    private static readonly System.Collections.Generic.HashSet<string> NamedEasingNames = new(
        new[] { "Back", "Bounce", "Circular", "Cubic", "Elastic", "Exponential", "Quartic", "Quintic", "Sine" }
            .SelectMany(family => new[] { family + "EaseIn", family + "EaseOut", family + "EaseInOut" }), StringComparer.Ordinal);

    internal static (string Enum, string? Function) Compile(string value)
    {
        value = value.Trim();
        value = value switch {
            "ease-in" => "cubic-bezier(0.42,0,1,1)",
            "ease-out" => "cubic-bezier(0,0,0.58,1)",
            "ease-in-out" => "cubic-bezier(0.42,0,0.58,1)",
            "step-start" => "steps(1,start)", "step-end" => "steps(1,end)", _ => value };
        var name = value switch
        {
            "linear" or "LinearEasing" => "Linear", "ease-in" or "QuadraticEaseIn" => "EaseIn",
            "ease-out" or "QuadraticEaseOut" => "EaseOut", "ease-in-out" or "QuadraticEaseInOut" => "EaseInOut", _ => value
        };
        if (name is "Linear" or "EaseIn" or "EaseOut" or "EaseInOut") return (name, null);
        // Avalonia easing class names (Avalonia.Animation.Easings); Quadratic* keep the enum path above.
        if (NamedEasingNames.Contains(value))
            return ("Linear", "new global::MicroSugar.Mxui.Animations.NamedEasing(global::MicroSugar.Mxui.Animations.NamedEasingKind." + value + ")");
        // Avalonia KeySpline / SplineEasing text form: "x1,y1,x2,y2".
        if (value.IndexOf('(') < 0 && value.Count(c => c == ',') == 3) value = "cubic-bezier(" + value + ")";
        if (value == "ease") value = "cubic-bezier(0.25,0.1,0.25,1)";
        var open = value.IndexOf('(');
        if (open < 1 || !value.EndsWith(')')) throw new FormatException("Unsupported animation easing: " + value);
        var parts = value[(open + 1)..^1].Split(',').Select(v => v.Trim()).ToArray();
        double Number(int i)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !double.IsFinite(result))
                throw new FormatException("Easing requires finite numeric arguments.");
            return result;
        }
        var prefix = "new global::MicroSugar.Mxui.Animations.";
        var function = value[..open] switch
        {
            "cubic-bezier" or "CubicBezier" when parts.Length == 4 && Number(0) is >= 0 and <= 1 && Number(2) is >= 0 and <= 1 =>
                prefix + "CubicBezierEasing(" + string.Join(", ", parts.Select(DrawingCssValueCompiler.CompileNumber)) + ")",
            "spring" or "Spring" when parts.Length == 2 && Number(0) is > 0 and <= 100 && Number(1) is > 0 and <= 100 =>
                prefix + "SpringEasing(" + string.Join(", ", parts.Select(DrawingCssValueCompiler.CompileNumber)) + ")",
            "steps" or "Steps" when parts.Length is 1 or 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0 && (parts.Length == 1 || parts[1] is "start" or "end" or "jump-start" or "jump-end" or "jump-none" or "jump-both") && !(count == 1 && parts.Length == 2 && parts[1] == "jump-none") =>
                prefix + "CssStepsEasing(" + count.ToString(CultureInfo.InvariantCulture) + ", global::MicroSugar.Mxui.Animations.CssStepPosition." + (parts.Length == 1 ? "JumpEnd" : parts[1] switch { "start" or "jump-start" => "JumpStart", "jump-none" => "JumpNone", "jump-both" => "JumpBoth", _ => "JumpEnd" }) + ")",
            _ => throw new FormatException("Invalid easing arguments.")
        };
        return ("Linear", function);
    }
}
