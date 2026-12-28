using System.Globalization;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.DrawControls;

internal static class DrawingColorText
{
    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    internal static string Format(Color color, DrawingColorFormat format, AlphaComponentPosition alphaPosition = AlphaComponentPosition.Leading)
    {
        if (format == DrawingColorFormat.Hex)
            return alphaPosition == AlphaComponentPosition.Trailing && color.A != 255 ? $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}" : color.ToHtml();
        var alpha = color.A == 255 ? "" : ", " + Number(color.A / 255d);
        if (format == DrawingColorFormat.Rgb) return $"rgb{(color.A == 255 ? "" : "a")}({color.R}, {color.G}, {color.B}{alpha})";
        var hsv = color.ToHsv();
        return $"hsb{(color.A == 255 ? "" : "a")}({Number(hsv.H)}, {Number(hsv.S * 100)}%, {Number(hsv.V * 100)}%{alpha})";
    }
    internal static bool TryParse(string text, out Color color, AlphaComponentPosition alphaPosition = AlphaComponentPosition.Leading)
    {
        text = text.Trim(); color = default;
        // Eight hex digits carry alpha at the configured end (#AARRGGBB or #RRGGBBAA).
        if (alphaPosition == AlphaComponentPosition.Trailing && text.Length == 9 && text[0] == '#' &&
            uint.TryParse(text.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgba))
        { color = Color.FromArgb((byte)rgba, (byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8)); return true; }
        var open = text.IndexOf('(');
        if (open < 0)
        {
            try { color = Color.FromHtml(text); return true; }
            catch (Exception error) when (error is FormatException or OverflowException or ArgumentException) { return Color.TryParseCss(text, out color); }
        }
        if (!text.EndsWith(")", StringComparison.Ordinal)) return false;
        var name = text.Substring(0, open).Trim().ToLowerInvariant();
        if (name is not ("hsb" or "hsba")) return Color.TryParseCss(text, out color);
        var fields = text.Substring(open + 1, text.Length - open - 2).Split(',');
        if (fields.Length != (name.EndsWith("a", StringComparison.Ordinal) ? 4 : 3)) return false;
        var values = new double[fields.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            var field = fields[i].Trim(); var percent = field.EndsWith("%", StringComparison.Ordinal);
            if (percent) field = field.Substring(0, field.Length - 1);
            if (!double.TryParse(field, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !DrawingRangeBase.Finite(value)) return false;
            if (percent) value *= .01;
            values[i] = value;
        }
        var alpha = values.Length == 4 ? values[3] : 1;
        if (alpha < 0 || alpha > 1) return false;
        var a = (byte)Math.Round(alpha * 255);
        if (values[0] < 0 || values[0] > 360 || values[1] < 0 || values[1] > 1 || values[2] < 0 || values[2] > 1) return false;
        color = Color.FromHsv(values[0], values[1], values[2], a);
        return true;
    }
}
