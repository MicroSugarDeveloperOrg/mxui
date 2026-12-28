using System;
using System.Collections.Generic;
using System.Linq;
using MicroSugar.Mxui.Drawing.Syntax;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal static class DrawingCssKeyframesCompiler
{
    internal static IReadOnlyDictionary<string, IReadOnlyList<CssMotionSyntax.Frame>> Extract(ref string source)
        => CssMotionSyntax.Extract(ref source).GroupBy(d => d.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Last().Frames, StringComparer.Ordinal);
}
