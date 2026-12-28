using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.ColorSyntax;

internal sealed class CssColorException(string message, int offset = 0) : FormatException(message)
{ internal int Offset { get; } = offset; }

/// <summary>Shared absolute CSS Color 4 syntax. The output is an SDR sRGB8 used color.</summary>
internal static partial class CssColorSyntax
{
    private static readonly Regex Numeric = new(@"^[+-]?(?:\d+(?:\.\d+)?|\.\d+)(?:[eE][+-]?\d+)?$", RegexOptions.CultureInvariant);
    internal static bool IsCurrent(string value) => (value.IndexOf("/*", StringComparison.Ordinal) < 0 ? value :
        Regex.Replace(value, @"/\*[\s\S]*?\*/", match => new string(' ', match.Length))).Trim().Equals("currentColor", StringComparison.OrdinalIgnoreCase);
    internal static bool LooksLike(string value)
    {
        var text = value.Trim();
        if (text.StartsWith("#", StringComparison.Ordinal) || Named.ContainsKey(text) || IsCurrent(text)) return true;
        var open = text.IndexOf('(');
        return open > 0 && IsFunction(text.Substring(0, open).ToLowerInvariant());
    }
    private static bool IsFunction(string name) => name is "rgb" or "rgba" or "hsl" or "hsla" or "hwb" or "lab" or "lch" or "oklab" or "oklch" or "color" or "color-mix";
    private static bool Space(char ch) => ch is ' ' or '\t' or '\n' or '\r' or '\f';

    internal static (byte A, byte R, byte G, byte B) Parse(string value)
    {
        var color = ParsePrecise(value, 0);
        var rgb = GamutMap(color.Rgb);
        return (Byte(color.Alpha), Byte(rgb.X), Byte(rgb.Y), Byte(rgb.Z));
    }

    private readonly struct ParsedColor(V3 rgb, double alpha)
    { internal V3 Rgb { get; } = rgb; internal double Alpha { get; } = alpha; }

    private static ParsedColor ParsePrecise(string value, int depth)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        if (depth > 32) throw new CssColorException("CSS color nesting exceeds 32 levels.");
        // A comment separates tokens, while keeping offsets stable for diagnostics.
        var text = Regex.Replace(value, @"/\*[\s\S]*?\*/", match => new string(' ', match.Length));
        var start = 0; while (start < text.Length && Space(text[start])) start++;
        var end = text.Length; while (end > start && Space(text[end - 1])) end--;
        text = text.Substring(start, end - start);
        try
        {
            if (text.Equals("transparent", StringComparison.OrdinalIgnoreCase)) return new(new V3(0, 0, 0), 0);
            if (Named.TryGetValue(text, out var named)) return new(new V3((byte)(named >> 16) / 255d, (byte)(named >> 8) / 255d, (byte)named / 255d), 1);
            if (text.StartsWith("#", StringComparison.Ordinal))
            { var hex = Hex(text); return new(new V3(hex.R / 255d, hex.G / 255d, hex.B / 255d), hex.A / 255d); }
            var open = text.IndexOf('(');
            if (open <= 0 || !text.EndsWith(")", StringComparison.Ordinal)) throw new CssColorException("Expected an absolute CSS color.");
            var name = text.Substring(0, open).ToLowerInvariant();
            if (!IsFunction(name)) throw new CssColorException("Unsupported CSS color function.");
            var body = text.Substring(open + 1, text.Length - open - 2);
            if (name == "color-mix") return ParseMix(body, open + 1, depth + 1);
            var legacy = body.IndexOf(',') >= 0;
            string[] channels; string? alpha = null;
            if (legacy)
            {
                if (name is not ("rgb" or "rgba" or "hsl" or "hsla") || body.IndexOf('/') >= 0) throw new CssColorException("Only RGB and HSL accept comma syntax.", open + 1);
                channels = body.Split(',').Select(part => part.Trim()).ToArray();
                if (channels.Length == 4) { alpha = channels[3]; channels = channels.Take(3).ToArray(); }
                if (channels.Length != 3 || channels.Any(part => part.Length == 0) || channels.Concat(new[] { alpha }).Any(part => part?.Equals("none", StringComparison.OrdinalIgnoreCase) == true))
                    throw new CssColorException("Legacy colors require three channels, optional alpha, and no none components.", open + 1);
            }
            else
            {
                var parts = body.Split('/');
                if (parts.Length > 2) throw new CssColorException("A color has at most one alpha separator.", open + 1);
                channels = parts[0].Split(new[] { ' ', '\t', '\n', '\r', '\f' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2) alpha = parts[1].Trim();
            }
            var count = name == "color" ? 4 : 3;
            if (channels.Length != count) throw new CssColorException("Incorrect CSS color channel count.", open + 1);
            var a = alpha is null ? 1 : Unit(alpha, 1);
            V3 rgb;
            switch (name)
            {
                case "rgb": case "rgba":
                    if (legacy && channels.Take(3).Select(channel => channel.EndsWith("%", StringComparison.Ordinal)).Distinct().Count() > 1)
                        throw new CssColorException("Legacy RGB channels must all use numbers or all use percentages.", open + 1);
                    rgb = new V3(Clamp(Unit(channels[0], 255) / 255), Clamp(Unit(channels[1], 255) / 255), Clamp(Unit(channels[2], 255) / 255));
                    break;
                case "hsl": case "hsla":
                    if (legacy && (!channels[1].EndsWith("%", StringComparison.Ordinal) || !channels[2].EndsWith("%", StringComparison.Ordinal)))
                        throw new CssColorException("Legacy HSL saturation and lightness require percentages.", open + 1);
                    rgb = Hsl(Hue(channels[0]), Clamp(Unit(channels[1], 100) / 100), Clamp(Unit(channels[2], 100) / 100)); break;
                case "hwb":
                    var w = Clamp(Unit(channels[1], 100) / 100); var b = Clamp(Unit(channels[2], 100) / 100);
                    rgb = w + b >= 1 ? new V3(w / (w + b), w / (w + b), w / (w + b)) : Hsl(Hue(channels[0]), 1, .5).Scale(1 - w - b).Add(new V3(w, w, w)); break;
                case "lab": case "lch": case "oklab": case "oklch":
                    var ok = name.StartsWith("ok", StringComparison.Ordinal); var polar = name.EndsWith("lch", StringComparison.Ordinal);
                    var light = Math.Max(0, Math.Min(ok ? 1 : 100, Unit(channels[0], ok ? 1 : 100)));
                    var x = Unit(channels[1], ok ? .4 : polar ? 150 : 125);
                    var y = polar ? Hue(channels[2]) * Math.PI / 180 : Unit(channels[2], ok ? .4 : 125);
                    if (polar) { x = Math.Max(0, x); var chroma = x; x = chroma * Math.Cos(y); y = chroma * Math.Sin(y); }
                    rgb = ok ? Encode(OkToLinear(new V3(light, x, y))) : XyzToSrgb(D50ToD65(LabToXyz(new V3(light, x, y))));
                    break;
                default:
                    rgb = Profile(channels[0].ToLowerInvariant(), new V3(Unit(channels[1], 1), Unit(channels[2], 1), Unit(channels[3], 1))); break;
            }
            return new(rgb, Clamp(a));
        }
        catch (CssColorException error) { throw new CssColorException(error.Message, start + error.Offset); }
        catch (ArithmeticException) { throw new CssColorException("Color conversion exceeded the numeric range.", start); }
    }

    private static (byte A, byte R, byte G, byte B) Hex(string text)
    {
        if (text.Length is not (4 or 5 or 7 or 9)) throw new CssColorException("CSS hex uses #rgb, #rgba, #rrggbb or #rrggbbaa.");
        for (var i = 1; i < text.Length; i++) if (!Uri.IsHexDigit(text[i])) throw new CssColorException("Invalid hexadecimal CSS color digit.", i);
        var step = text.Length <= 5 ? 1 : 2;
        byte At(int index) => step == 1 ? (byte)(Convert.ToByte(text[index].ToString(), 16) * 17) : Convert.ToByte(text.Substring(index, 2), 16);
        return (text.Length is 5 or 9 ? At(1 + 3 * step) : (byte)255, At(1), At(1 + step), At(1 + 2 * step));
    }
    private static double Unit(string text, double percentageScale)
    {
        if (text.Equals("none", StringComparison.OrdinalIgnoreCase)) return 0;
        var percent = text.EndsWith("%", StringComparison.Ordinal);
        var token = percent ? text.Substring(0, text.Length - 1) : text;
        if (!Numeric.IsMatch(token) || !double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || double.IsNaN(number) || double.IsInfinity(number))
            throw new CssColorException("Invalid finite CSS color component.");
        return percent ? number * (percentageScale / 100) : number;
    }
    private static double Hue(string text)
    {
        if (text.Equals("none", StringComparison.OrdinalIgnoreCase)) return 0;
        var factor = 1d;
        foreach (var suffix in new[] { "grad", "turn", "deg", "rad" })
            if (text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            { text = text.Substring(0, text.Length - suffix.Length); factor = suffix == "grad" ? .9 : suffix == "turn" ? 360 : suffix == "rad" ? 180 / Math.PI : 1; break; }
        if (text.EndsWith("%", StringComparison.Ordinal) || text.Equals("none", StringComparison.OrdinalIgnoreCase)) throw new CssColorException("Invalid CSS hue.");
        var hue = Unit(text, 1) % (360 / factor) * factor;
        return (hue + 360) % 360;
    }
    private static double Clamp(double value) => Math.Max(0, Math.Min(1, value));
    private static byte Byte(double value) => (byte)Math.Round(Clamp(value) * 255, MidpointRounding.AwayFromZero);
    private static V3 Hsl(double hue, double saturation, double lightness)
    {
        var c = (1 - Math.Abs(2 * lightness - 1)) * saturation; var x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
        var rgb = hue < 60 ? new V3(c, x, 0) : hue < 120 ? new V3(x, c, 0) : hue < 180 ? new V3(0, c, x) : hue < 240 ? new V3(0, x, c) : hue < 300 ? new V3(x, 0, c) : new V3(c, 0, x);
        var m = lightness - c / 2; return rgb.Add(new V3(m, m, m));
    }
}
