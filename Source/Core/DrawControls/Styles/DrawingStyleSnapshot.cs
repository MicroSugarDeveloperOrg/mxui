using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

// Development-time snapshot reuse only. Unknown values, executable factories and
// animations deliberately fail comparison, even when their object identity agrees:
// a metadata update can change their code without changing that identity.
internal static class DrawingStyleSnapshot
{
    internal static bool TryReuse(DrawingStyleSheet current, DrawingStyleSheet next)
    {
        if (current.Rules.Count != next.Rules.Count || !SameVariables(current.Variables, next.Variables) ||
            !CanKeepSource(current, next)) return false;
        for (var i = 0; i < current.Rules.Count; i++)
        {
            var left = current.Rules[i]; var right = next.Rules[i];
            if (left.Animations.Count != 0 || right.Animations.Count != 0 || left.CssMotion is not null || right.CssMotion is not null ||
                left.Priority != right.Priority || left.UseSelectorSpecificity != right.UseSelectorSpecificity ||
                !left.Selector.HasSameStructure(right.Selector) || !SameVariables(left.Variables, right.Variables) ||
                left.Setters.Count != right.Setters.Count || !CanKeepSource(left, right)) return false;
            for (var j = 0; j < left.Setters.Count; j++)
                if (!ReferenceEquals(left.Setters[j].Property, right.Setters[j].Property) ||
                    !SameValue(left.Setters[j].Value, right.Setters[j].Value) ||
                    !CanKeepSource(left.Setters[j], right.Setters[j])) return false;
        }
        // Formatting-only edits still update inspector/IDE declaration locations.
        CopySource(current, next);
        for (var i = 0; i < current.Rules.Count; i++)
        {
            CopySource(current.Rules[i], next.Rules[i]);
            for (var j = 0; j < current.Rules[i].Setters.Count; j++)
                CopySource(current.Rules[i].Setters[j], next.Rules[i].Setters[j]);
        }
        return true;
    }

    private static bool SameVariables(IReadOnlyList<DrawingStyleVariable> left, IReadOnlyList<DrawingStyleVariable> right)
    {
        if (left.Count != right.Count) return false;
        for (var i = 0; i < left.Count; i++)
            if (left[i].Name != right[i].Name || !SameValue(left[i].Value, right[i].Value)) return false;
        return true;
    }

    internal static bool SameValue(object? left, object? right)
    {
        if (left is null || right is null) return left is null && right is null;
        if (left.GetType() != right.GetType()) return false;
        return left switch
        {
            string or bool or byte or sbyte or short or ushort or int or uint or long or ulong or
                float or double or decimal or char or Enum or Type or Color or Thickness or CornerRadius or
                GridLength or Point or Size or Rect or SolidColorBrush or LinearGradientBrush or RadialGradientBrush => left.Equals(right),
            DrawingStyleResourceReference resource => resource.Converter is null &&
                ((DrawingStyleResourceReference)right).Converter is null &&
                SameValue(resource.Key, ((DrawingStyleResourceReference)right).Key),
            DrawingStyleVariableReference variable => right is DrawingStyleVariableReference next && variable.Name == next.Name &&
                variable.HasFallback == next.HasFallback && (!variable.HasFallback || SameValue(variable.Fallback, next.Fallback)),
            DrawingStyleLiteral literal => SameValue(literal.Value, ((DrawingStyleLiteral)right).Value),
            // These sealed compiler declarations contain data, not caller code.
            // Their inputs still go through the conservative whitelist recursively.
            DrawingCssBackgroundPart part => right is DrawingCssBackgroundPart next && part.IsImage == next.IsImage &&
                part.IsShorthand == next.IsShorthand && SameValue(part.Input, next.Input),
            DrawingCssBackground => ReferenceEquals(left, DrawingCssBackground.Instance) && ReferenceEquals(right, DrawingCssBackground.Instance),
            _ => false
        };
    }

    private static bool CanKeepSource(object current, object next)
        => DrawingSourceMap.Get(current) is null || DrawingSourceMap.Get(next) is not null;
    private static void CopySource(object current, object next)
    { if (DrawingSourceMap.Get(next) is { } source) DrawingSourceMap.Set(current, source); }
}
