namespace MicroSugar.Mxui.Media;

using System;

/// <summary>
/// 平台无关的 ARGB 颜色。不依赖 System.Drawing 或 Windows.UI，
/// 由各 Bridge 翻译为平台原生颜色类型（System.Drawing.Color / Windows.UI.Color / NSColor 等）。
/// 常用预设值见 <see cref="Colors"/>；要直接当画笔用（<see cref="SolidColorBrush"/>）
/// 见 <see cref="Brushes"/>。
/// 支持 ARGB / RGB / HTML Hex / HSL / HSV 颜色空间互转。
/// </summary>
public readonly partial struct Color : IEquatable<Color>
{
    public byte A { get; }
    public byte R { get; }
    public byte G { get; }
    public byte B { get; }

    public Color(byte a, byte r, byte g, byte b)
    {
        A = a; R = r; G = g; B = b;
    }

    // —— ARGB / RGB 工厂 ——
    public static Color FromArgb(byte a, byte r, byte g, byte b) => new(a, r, g, b);
    public static Color FromRgb(byte r, byte g, byte b) => new(255, r, g, b);

    // —— HTML Hex 工厂 ——
    // 支持 #RGB / #ARGB / #RRGGBB / #AARRGGBB，带或不带 # 前缀
    public static Color FromHtml(string hex)
    {
        if (hex is null) throw new ArgumentNullException(nameof(hex));
        var h = hex.TrimStart('#');
        return h.Length switch
        {
            3 => new Color(255,
                (byte)(Convert.ToByte(h[0].ToString(), 16) * 17),
                (byte)(Convert.ToByte(h[1].ToString(), 16) * 17),
                (byte)(Convert.ToByte(h[2].ToString(), 16) * 17)),
            4 => new Color(
                (byte)(Convert.ToByte(h[0].ToString(), 16) * 17),
                (byte)(Convert.ToByte(h[1].ToString(), 16) * 17),
                (byte)(Convert.ToByte(h[2].ToString(), 16) * 17),
                (byte)(Convert.ToByte(h[3].ToString(), 16) * 17)),
            6 => new Color(255,
                Convert.ToByte(h.Substring(0, 2), 16),
                Convert.ToByte(h.Substring(2, 2), 16),
                Convert.ToByte(h.Substring(4, 2), 16)),
            8 => new Color(
                Convert.ToByte(h.Substring(0, 2), 16),
                Convert.ToByte(h.Substring(2, 2), 16),
                Convert.ToByte(h.Substring(4, 2), 16),
                Convert.ToByte(h.Substring(6, 2), 16)),
            _ => throw new FormatException(
                $"Invalid HTML color format: '{hex}'. Expected #RGB, #ARGB, #RRGGBB, or #AARRGGBB.")
        };
    }

    // 转回 HTML Hex 字符串
    public string ToHtml()
    {
        return A == 255
            ? $"#{R:X2}{G:X2}{B:X2}"
            : $"#{A:X2}{R:X2}{G:X2}{B:X2}";
    }

    // —— HSL 工厂（H: 0-360, S: 0-1, L: 0-1）——
    public static Color FromHsl(double h, double s, double l, byte a = 255)
    {
        // 归一化角度到 [0, 360)
        h = ((h % 360) + 360) % 360;
        double c = (1 - Math.Abs(2 * l - 1)) * s;   // chroma
        double hPrime = h / 60;
        double x = c * (1 - Math.Abs(hPrime % 2 - 1));
        double r1, g1, b1;
        if (hPrime < 1)      { r1 = c; g1 = x; b1 = 0; }
        else if (hPrime < 2) { r1 = x; g1 = c; b1 = 0; }
        else if (hPrime < 3) { r1 = 0; g1 = c; b1 = x; }
        else if (hPrime < 4) { r1 = 0; g1 = x; b1 = c; }
        else if (hPrime < 5) { r1 = x; g1 = 0; b1 = c; }
        else                 { r1 = c; g1 = 0; b1 = x; }
        double m = l - c / 2;
        return new Color(a,
            (byte)Math.Round((r1 + m) * 255),
            (byte)Math.Round((g1 + m) * 255),
            (byte)Math.Round((b1 + m) * 255));
    }

    // —— HSV 工厂（H: 0-360, S: 0-1, V: 0-1）——
    public static Color FromHsv(double h, double s, double v, byte a = 255)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s;
        double hPrime = h / 60;
        double x = c * (1 - Math.Abs(hPrime % 2 - 1));
        double r1, g1, b1;
        if (hPrime < 1)      { r1 = c; g1 = x; b1 = 0; }
        else if (hPrime < 2) { r1 = x; g1 = c; b1 = 0; }
        else if (hPrime < 3) { r1 = 0; g1 = c; b1 = x; }
        else if (hPrime < 4) { r1 = 0; g1 = x; b1 = c; }
        else if (hPrime < 5) { r1 = x; g1 = 0; b1 = c; }
        else                 { r1 = c; g1 = 0; b1 = x; }
        double m = v - c;
        return new Color(a,
            (byte)Math.Round((r1 + m) * 255),
            (byte)Math.Round((g1 + m) * 255),
            (byte)Math.Round((b1 + m) * 255));
    }

    // —— 转回 HSL（返回 (H, S, L)，H: 0-360, S/L: 0-1）——
    public (double H, double S, double L) ToHsl()
    {
        double r = R / 255.0, g = G / 255.0, b = B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2;
        if (Math.Abs(max - min) < 1e-10)
            return (0, 0, l);
        double d = max - min;
        double s = d / (l > 0.5 ? 2 - 2 * l : 2 * l);
        double h;
        if (max == r)      h = ((g - b) / d) % 6;
        else if (max == g) h = (b - r) / d + 2;
        else               h = (r - g) / d + 4;
        h *= 60;
        if (h < 0) h += 360;
        return (h, s, l);
    }

    // —— 转回 HSV（返回 (H, S, V)，H: 0-360, S/V: 0-1）——
    public (double H, double S, double V) ToHsv()
    {
        double r = R / 255.0, g = G / 255.0, b = B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double v = max;
        if (Math.Abs(max) < 1e-10)
            return (0, 0, v);
        double s = (max - min) / max;
        if (Math.Abs(max - min) < 1e-10)
            return (0, 0, v);
        double h;
        if (max == r)      h = ((g - b) / (max - min)) % 6;
        else if (max == g) h = (b - r) / (max - min) + 2;
        else               h = (r - g) / (max - min) + 4;
        h *= 60;
        if (h < 0) h += 360;
        return (h, s, v);
    }

    // —— Equals / GetHashCode / operators ——
    public bool Equals(Color other) => A == other.A && R == other.R && G == other.G && B == other.B;
    public override bool Equals(object? obj) => obj is Color c && Equals(c);
    public override int GetHashCode() => (A, R, G, B).GetHashCode();
    public static bool operator ==(Color a, Color b) => a.Equals(b);
    public static bool operator !=(Color a, Color b) => !a.Equals(b);

    // —— ToString ——
    public override string ToString() => ToHtml();
}
