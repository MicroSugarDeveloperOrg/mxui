using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.ColorSyntax;

internal static partial class CssColorSyntax
{
    // One tokenizer is shared by compile-time color expressions and absolute Color.Parse.
    internal static IReadOnlyList<(string Text, int Offset)> SplitArguments(string body)
    {
        var result = new List<(string, int)>();
        var level = 0; var start = 0; char quote = '\0';
        for (var index = 0; index <= body.Length; index++)
        {
            if (index < body.Length)
            {
                var ch = body[index];
                if (quote != '\0')
                { if (ch == '\\') index++; else if (ch == quote) quote = '\0'; continue; }
                if (ch is '\'' or '"') { quote = ch; continue; }
                if (ch == '(') { level++; continue; }
                if (ch == ')') { if (--level < 0) throw new CssColorException("Unexpected closing parenthesis.", index); continue; }
                if (ch != ',' || level != 0) continue;
            }
            var text = body.Substring(start, index - start);
            var trim = text.Length - text.TrimStart().Length;
            result.Add((text.Trim(), start + trim)); start = index + 1;
        }
        if (level != 0 || quote != '\0') throw new CssColorException("Unclosed CSS value.", body.Length);
        return result;
    }

    internal static (string Color, double? Percent) MixOperand(string text)
    {
        var match = Regex.Match(text, @"^(.*\S)\s+([+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?)%$", RegexOptions.Singleline);
        if (!match.Success) return (text, null);
        var percent = Unit(match.Groups[2].Value, 1) / 100;
        if (percent < 0 || percent > 1) throw new CssColorException("color-mix weights must be between 0% and 100%.");
        return (match.Groups[1].Value.Trim(), percent);
    }

    internal static void ValidateMixSpace(string space)
    {
        _ = Interpolation(space);
    }
    private static readonly Dictionary<string, (string Space, string Hue)> Interpolations = CreateInterpolations();
    private static Dictionary<string, (string Space, string Hue)> CreateInterpolations()
    {
        var result = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var space in new[] { "srgb", "srgb-linear", "oklab", "lab", "lch", "oklch", "hsl", "hwb", "xyz", "xyz-d50", "xyz-d65" })
        {
            result.Add(space, (space, "shorter"));
            if (space is "hsl" or "hwb" or "lch" or "oklch")
                foreach (var hue in new[] { "shorter", "longer", "increasing", "decreasing" }) result.Add(space + " " + hue + " hue", (space, hue));
        }
        return result;
    }
    internal static (string Space, string Hue) Interpolation(string text)
    {
        // Public enum-driven mixing hits these fixed metadata keys without
        // allocating a tokenizer for every gradient lookup-table entry.
        if (Interpolations.TryGetValue(text, out var result)) return result;
        var normalized = Regex.Replace(text.Trim(), @"\s+", " ");
        if (Interpolations.TryGetValue(normalized, out result)) return result;
        throw new CssColorException("Unsupported CSS interpolation space or hue method; hue methods require a polar space.");
    }

    internal static (double First, double Second, double Alpha) MixWeights(double? first, double? second)
    {
        var p = first ?? (second.HasValue ? 1 - second.Value : .5);
        var q = second ?? (first.HasValue ? 1 - first.Value : .5);
        var sum = p + q;
        if (double.IsNaN(sum) || double.IsInfinity(sum) || p < 0 || p > 1 || q < 0 || q > 1 || sum <= 0)
            throw new CssColorException("color-mix needs finite weights in [0%, 100%] with a nonzero sum.");
        return (p / sum, q / sum, Math.Min(1, sum));
    }

    private static ParsedColor ParseMix(string body, int offset, int depth)
    {
        var parts = SplitArguments(body);
        if (parts.Count != 3) throw new CssColorException("color-mix requires an interpolation space and two colors.", offset);
        var space = parts[0].Text.ToLowerInvariant();
        if (!space.StartsWith("in ", StringComparison.Ordinal)) throw new CssColorException("color-mix requires 'in <color-space>'.", offset);
        space = space.Substring(3).Trim(); ValidateMixSpace(space);
        var first = MixOperand(parts[1].Text); var second = MixOperand(parts[2].Text);
        if (Regex.IsMatch(first.Color + " " + second.Color, @"\bnone\b", RegexOptions.IgnoreCase))
            throw new CssColorException("Missing-channel interpolation (none) is not supported in color-mix operands.", offset);
        ParsedColor Read(string color, int location)
        { try { return ParsePrecise(color, depth); } catch (CssColorException error) { throw new CssColorException(error.Message, location + error.Offset); } }
        return Mix(space, Read(first.Color, offset + parts[1].Offset), first.Percent,
            Read(second.Color, offset + parts[2].Offset), second.Percent);
    }

    private static ParsedColor Mix(string space, ParsedColor first, double? firstWeight, ParsedColor second, double? secondWeight)
    {
        var interpolation = Interpolation(space);
        space = interpolation.Space;
        var weights = MixWeights(firstWeight, secondWeight);
        var p = weights.First * first.Alpha; var q = weights.Second * second.Alpha;
        var alpha = p + q;
        if (alpha <= 0) return new(new V3(0, 0, 0), 0);
        var a = ToInterpolation(space, first.Rgb); var b = ToInterpolation(space, second.Rgb);
        var result = a.Scale(p).Add(b.Scale(q)).Scale(1 / alpha);
        if (space is "hsl" or "hwb" or "lch" or "oklch")
        {
            // The hue is the third coordinate here and is never alpha-premultiplied.
            var ah = PowerlessHue(space, a) ? double.NaN : a.Z;
            var bh = PowerlessHue(space, b) ? double.NaN : b.Z;
            if (double.IsNaN(ah)) ah = double.IsNaN(bh) ? 0 : bh;
            if (double.IsNaN(bh)) bh = ah;
            var difference = bh - ah;
            switch (interpolation.Hue)
            {
                case "shorter": if (difference > 180) ah += 360; else if (difference < -180) bh += 360; break;
                case "longer": if (difference > 0 && difference < 180) ah += 360; else if (difference > -180 && difference <= 0) bh += 360; break;
                case "increasing": if (bh < ah) bh += 360; break;
                case "decreasing": if (ah < bh) ah += 360; break;
            }
            result = new(result.X, result.Y, (ah * weights.First + bh * weights.Second) % 360);
        }
        result = FromInterpolation(space, result);
        return new(result, alpha * weights.Alpha);
    }

    private static V3 ToInterpolation(string space, V3 rgb)
    {
        if (space == "srgb") return rgb;
        if (space == "srgb-linear") return Decode(rgb);
        if (space is "oklab" or "oklch")
        { var lab = LinearToOk(Decode(rgb)); return space == "oklab" ? lab : ToPolar(lab); }
        if (space is "hsl" or "hwb")
        {
            var maximum = Math.Max(rgb.X, Math.Max(rgb.Y, rgb.Z)); var minimum = Math.Min(rgb.X, Math.Min(rgb.Y, rgb.Z));
            var delta = maximum - minimum; var light = (maximum + minimum) / 2;
            var saturation = light == 0 || light == 1 ? 0 : delta / (1 - Math.Abs(2 * light - 1));
            var hue = delta == 0 ? 0 : maximum == rgb.X ? (rgb.Y - rgb.Z) / delta : maximum == rgb.Y ? (rgb.Z - rgb.X) / delta + 2 : (rgb.X - rgb.Y) / delta + 4;
            hue = (hue * 60 + 360) % 360;
            if (saturation < 0) { saturation = -saturation; hue = (hue + 180) % 360; }
            return space == "hsl" ? new(saturation, light, hue) : new(minimum, 1 - maximum, hue);
        }
        var xyz = Decode(rgb).Matrix(.4123907992659595, .357584339383878, .1804807884018343,
            .2126390058715104, .715168678767756, .0721923153607337, .0193308187155918, .119194779794626, .9505321522496607);
        if (space is "xyz" or "xyz-d65") return xyz;
        var d50 = xyz.Matrix(1.0479298208405488, .0229467933410191, -.0501922295431356,
            .0296278156881593, .990434484573249, -.0170738250293851, -.0092430581525912, .0150551448965779, .7518742814281371);
        if (space == "xyz-d50") return d50;
        double Curve(double value) => value > 216d / 24389 ? Math.Pow(value, 1d / 3) : value * 841 / 108 + 4d / 29;
        var x = Curve(d50.X / .9642956764295677); var y = Curve(d50.Y); var z = Curve(d50.Z / .8251046025104601);
        var result = new V3(116 * y - 16, 500 * (x - y), 200 * (y - z));
        return space == "lch" ? ToPolar(result) : result;
    }
    private static V3 ToPolar(V3 lab) => new(lab.X, Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z), (Math.Atan2(lab.Z, lab.Y) * 180 / Math.PI + 360) % 360);
    private static V3 FromInterpolation(string space, V3 value)
    {
        if (space == "srgb") return value;
        if (space == "srgb-linear") return Encode(value);
        if (space == "hsl") return Hsl((value.Z + 360) % 360, value.X, value.Y);
        if (space == "hwb")
            return value.X + value.Y >= 1 ? new(value.X / (value.X + value.Y), value.X / (value.X + value.Y), value.X / (value.X + value.Y)) :
                Hsl((value.Z + 360) % 360, 1, .5).Scale(1 - value.X - value.Y).Add(new(value.X, value.X, value.X));
        if (space is "lch" or "oklch") value = new(value.X, value.Y * Math.Cos(value.Z * Math.PI / 180), value.Y * Math.Sin(value.Z * Math.PI / 180));
        if (space is "oklab" or "oklch") return Encode(OkToLinear(value));
        if (space is "xyz" or "xyz-d65") return XyzToSrgb(value);
        return XyzToSrgb(D50ToD65(space == "xyz-d50" ? value : LabToXyz(value)));
    }
    private static bool PowerlessHue(string space, V3 value) => space switch
    {
        "hsl" => value.X <= 1e-7 || value.Y <= 1e-7 || value.Y >= 1 - 1e-7,
        "hwb" => value.X + value.Y >= 1 - 1e-7,
        "lch" => value.Y <= .0015,
        _ => value.Y <= .000004
    };

    internal static (byte A, byte R, byte G, byte B) Mix(string space,
        (byte A, byte R, byte G, byte B) first, double? firstWeight,
        (byte A, byte R, byte G, byte B) second, double? secondWeight)
    {
        var result = Mix(space, new ParsedColor(new V3(first.R / 255d, first.G / 255d, first.B / 255d), first.A / 255d), firstWeight,
            new ParsedColor(new V3(second.R / 255d, second.G / 255d, second.B / 255d), second.A / 255d), secondWeight);
        var rgb = GamutMap(result.Rgb);
        return (Byte(result.Alpha), Byte(rgb.X), Byte(rgb.Y), Byte(rgb.Z));
    }
}
