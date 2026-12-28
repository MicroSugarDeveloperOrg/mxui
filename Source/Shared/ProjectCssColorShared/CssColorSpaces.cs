using System;

namespace MicroSugar.Mxui.ColorSyntax;

internal static partial class CssColorSyntax
{
    private readonly struct V3(double x, double y, double z)
    {
        internal double X { get; } = x;
        internal double Y { get; } = y;
        internal double Z { get; } = z;
        internal V3 Add(V3 other) => new(X + other.X, Y + other.Y, Z + other.Z);
        internal V3 Scale(double scale) => new(X * scale, Y * scale, Z * scale);
        internal V3 Map(Func<double, double> function) => new(function(X), function(Y), function(Z));
        internal V3 Matrix(double a, double b, double c, double d, double e, double f, double g, double h, double i)
            => new(a * X + b * Y + c * Z, d * X + e * Y + f * Z, g * X + h * Y + i * Z);
    }
    private static double SignedPower(double value, double power) => Math.Sign(value) * Math.Pow(Math.Abs(value), power);
    private static double DecodeChannel(double value) => Math.Abs(value) <= .04045 ? value / 12.92 : Math.Sign(value) * Math.Pow((Math.Abs(value) + .055) / 1.055, 2.4);
    private static double EncodeChannel(double value) => Math.Abs(value) <= .0031308 ? value * 12.92 : Math.Sign(value) * (1.055 * Math.Pow(Math.Abs(value), 1 / 2.4) - .055);
    private static V3 Decode(V3 value) => value.Map(DecodeChannel);
    private static V3 Encode(V3 value) => value.Map(EncodeChannel);
    private static V3 XyzToSrgb(V3 xyz) => Encode(xyz.Matrix(
        3.2409699419045226, -1.537383177570094, -.4986107602930034,
        -.9692436362808796, 1.8759675015077202, .04155505740717559,
        .05563007969699366, -.20397695888897652, 1.0569715142428786));
    private static V3 D50ToD65(V3 xyz) => xyz.Matrix(
        .955473421488075, -.02309845494876471, .06325924320057072,
        -.0283697093338637, 1.0099953980813041, .021041441191917323,
        .012314014864481998, -.020507649298898964, 1.330365926242124);
    private static V3 LabToXyz(V3 lab)
    {
        var fy = (lab.X + 16) / 116;
        double Inverse(double component) => component > 6d / 29 ? component * component * component : 108d / 841 * (component - 4d / 29);
        return new(Inverse(fy + lab.Y / 500) * .9642956764295677, Inverse(fy), Inverse(fy - lab.Z / 200) * .8251046025104601);
    }
    private static V3 LinearToOk(V3 rgb)
    {
        var lms = rgb.Matrix(.4122214708, .5363325363, .0514459929, .2119034982, .6806995451, .1073969566, .0883024619, .2817188376, .6299787005)
            .Map(value => SignedPower(value, 1d / 3));
        return lms.Matrix(.2104542553, .793617785, -.0040720468, 1.9779984951, -2.428592205, .4505937099, .0259040371, .7827717662, -.808675766);
    }
    private static V3 OkToLinear(V3 lab)
    {
        var lms = lab.Matrix(1, .3963377774, .2158037573, 1, -.1055613458, -.0638541728, 1, -.0894841775, -1.291485548)
            .Map(value => value * value * value);
        return lms.Matrix(4.0767416621, -3.3077115913, .2309699292, -1.2684380046, 2.6097574011, -.3413193965, -.0041960863, -.7034186147, 1.707614701);
    }
    private static V3 Profile(string name, V3 rgb)
    {
        switch (name)
        {
            case "srgb": return rgb;
            case "srgb-linear": return Encode(rgb);
            case "xyz": case "xyz-d65": return XyzToSrgb(rgb);
            case "xyz-d50": return XyzToSrgb(D50ToD65(rgb));
            case "display-p3": case "display-p3-linear":
                var p3 = name == "display-p3" ? Decode(rgb) : rgb;
                return XyzToSrgb(p3.Matrix(.4865709486482162, .26566769316909306, .1982172852343625,
                    .2289745640697488, .6917385218365064, .079286914093745,
                    0, .04511338185890264, 1.043944368900976));
            case "a98-rgb":
                return XyzToSrgb(rgb.Map(value => SignedPower(value, 563d / 256)).Matrix(
                    .5766690429101305, .1855582379065463, .1882286462349947,
                    .29734497525053605, .6273635662554661, .07529145849399788,
                    .02703136138641234, .07068885253582723, .9913375368376388));
            case "prophoto-rgb":
                var linear = rgb.Map(value => Math.Abs(value) <= 16d / 512 ? value / 16 : SignedPower(value, 1.8));
                return XyzToSrgb(D50ToD65(linear.Matrix(
                    .7977666449006423, .13518129740053308, .0313477341283922,
                    .2880748288194013, .711835234241873, .00008993693872564,
                    0, 0, .8251046025104601)));
            case "rec2020":
                // CSS Color 4 uses the BT.1886 reference EOTF (zero black lift).
                return XyzToSrgb(rgb.Map(value => SignedPower(value, 2.4)).Matrix(
                    .6369580483012914, .14461690358620832, .1688809751641721,
                    .2627002120112671, .6779980715188708, .05930171646986196,
                    0, .028072693049087428, 1.060985057710791));
            default: throw new CssColorException("Unknown predefined CSS color space.");
        }
    }

    // CSS Color 4 Local MINDE, with a bounded binary search. Conversion happens at
    // construction/compilation, never in a control's per-pixel rendering path.
    private static V3 GamutMap(V3 rgb)
    {
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        if (!Finite(rgb.X) || !Finite(rgb.Y) || !Finite(rgb.Z)) throw new CssColorException("Color conversion exceeded the numeric range.");
        static bool Inside(V3 value) => value.X >= -1e-7 && value.X <= 1.0000001 && value.Y >= -1e-7 && value.Y <= 1.0000001 && value.Z >= -1e-7 && value.Z <= 1.0000001;
        if (Inside(rgb)) return rgb.Map(Clamp);
        var lab = LinearToOk(Decode(rgb));
        if (lab.X >= 1) return new(1, 1, 1);
        if (lab.X <= 0) return new(0, 0, 0);
        var chroma = Math.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);
        if (!Finite(chroma)) throw new CssColorException("Color conversion exceeded the numeric range.");
        double Difference(V3 candidate, V3 clipped)
        {
            var converted = LinearToOk(Decode(clipped));
            return Math.Sqrt(Math.Pow(candidate.X - converted.X, 2) + Math.Pow(candidate.Y - converted.Y, 2) + Math.Pow(candidate.Z - converted.Z, 2));
        }
        var result = rgb.Map(Clamp);
        if (Difference(lab, result) < .02) return result;
        var low = 0d; var high = chroma; var lowInside = true;
        for (var pass = 0; pass < 64 && high - low > .0001; pass++)
        {
            var middle = (low + high) / 2;
            var candidate = new V3(lab.X, lab.Y * middle / chroma, lab.Z * middle / chroma);
            var converted = Encode(OkToLinear(candidate));
            if (lowInside && Inside(converted)) { low = middle; continue; }
            result = converted.Map(Clamp);
            var difference = Difference(candidate, result);
            if (difference < .02)
            {
                if (.02 - difference < .0001) return result;
                lowInside = false; low = middle;
            }
            else high = middle;
        }
        return result;
    }
}
