namespace MicroSugar.Mxui.Media;

/// <summary>
/// 常用颜色预设值，对齐 System.Drawing.Color / Windows.UI.Colors 的命名习惯。
/// 所有值均为完全不透明（A=255），Transparent 除外。
/// </summary>
public static class Colors
{
    public static readonly Color Transparent = new(0, 0, 0, 0);
    public static readonly Color Black = new(255, 0, 0, 0);
    public static readonly Color White = new(255, 255, 255, 255);
    public static readonly Color Gray = new(255, 128, 128, 128);
    public static readonly Color DarkGray = new(255, 169, 169, 169); // CSS / WPF darkgray (#A9A9A9), as Color.ParseCss reads it
    public static readonly Color LightGray = new(255, 211, 211, 211);
    public static readonly Color Silver = new(255, 192, 192, 192);

    public static readonly Color Red = new(255, 255, 0, 0);
    public static readonly Color DarkRed = new(255, 139, 0, 0);
    public static readonly Color Crimson = new(255, 220, 20, 60);

    public static readonly Color Green = new(255, 0, 128, 0);
    public static readonly Color DarkGreen = new(255, 0, 100, 0);
    public static readonly Color LightGreen = new(255, 144, 238, 144);
    public static readonly Color Lime = new(255, 0, 255, 0);

    public static readonly Color Blue = new(255, 0, 0, 255);
    public static readonly Color DarkBlue = new(255, 0, 0, 139);
    public static readonly Color LightBlue = new(255, 173, 216, 230);
    public static readonly Color DodgerBlue = new(255, 30, 144, 255);
    public static readonly Color Navy = new(255, 0, 0, 128);

    public static readonly Color Yellow = new(255, 255, 255, 0);
    public static readonly Color Gold = new(255, 255, 215, 0);
    public static readonly Color Orange = new(255, 255, 165, 0);
    public static readonly Color DarkOrange = new(255, 255, 140, 0);

    public static readonly Color Purple = new(255, 128, 0, 128);
    public static readonly Color Magenta = new(255, 255, 0, 255);
    public static readonly Color Indigo = new(255, 75, 0, 130);

    public static readonly Color Pink = new(255, 255, 192, 203);
    public static readonly Color Cyan = new(255, 0, 255, 255);
    public static readonly Color Brown = new(255, 165, 42, 42);
    public static readonly Color Olive = new(255, 128, 128, 0);
    public static readonly Color Teal = new(255, 0, 128, 128);
    public static readonly Color Maroon = new(255, 128, 0, 0);
    public static readonly Color Ivory = new(255, 255, 255, 240);
    public static readonly Color Snow = new(255, 255, 250, 250);
    public static readonly Color Azure = new(255, 240, 255, 255);
    // Standard named colours (CSS / WPF Colors, as in Avalonia), 2026-11-19.
    // Standard named colours (CSS / WPF Colors, as in Avalonia), 2026-11-19.
    public static readonly Color AliceBlue = new(255, 240, 248, 255);
    public static readonly Color AntiqueWhite = new(255, 250, 235, 215);
    public static readonly Color Aqua = new(255, 0, 255, 255);
    public static readonly Color Aquamarine = new(255, 127, 255, 212);
    public static readonly Color Beige = new(255, 245, 245, 220);
    public static readonly Color Bisque = new(255, 255, 228, 196);
    public static readonly Color BlanchedAlmond = new(255, 255, 235, 205);
    public static readonly Color BlueViolet = new(255, 138, 43, 226);
    public static readonly Color BurlyWood = new(255, 222, 184, 135);
    public static readonly Color CadetBlue = new(255, 95, 158, 160);
    public static readonly Color Chartreuse = new(255, 127, 255, 0);
    public static readonly Color Chocolate = new(255, 210, 105, 30);
    public static readonly Color Coral = new(255, 255, 127, 80);
    public static readonly Color CornflowerBlue = new(255, 100, 149, 237);
    public static readonly Color Cornsilk = new(255, 255, 248, 220);
    public static readonly Color DarkCyan = new(255, 0, 139, 139);
    public static readonly Color DarkGoldenrod = new(255, 184, 134, 11);
    public static readonly Color DarkKhaki = new(255, 189, 183, 107);
    public static readonly Color DarkMagenta = new(255, 139, 0, 139);
    public static readonly Color DarkOliveGreen = new(255, 85, 107, 47);
    public static readonly Color DarkOrchid = new(255, 153, 50, 204);
    public static readonly Color DarkSalmon = new(255, 233, 150, 122);
    public static readonly Color DarkSeaGreen = new(255, 143, 188, 143);
    public static readonly Color DarkSlateBlue = new(255, 72, 61, 139);
    public static readonly Color DarkSlateGray = new(255, 47, 79, 79);
    public static readonly Color DarkTurquoise = new(255, 0, 206, 209);
    public static readonly Color DarkViolet = new(255, 148, 0, 211);
    public static readonly Color DeepPink = new(255, 255, 20, 147);
    public static readonly Color DeepSkyBlue = new(255, 0, 191, 255);
    public static readonly Color DimGray = new(255, 105, 105, 105);
    public static readonly Color Firebrick = new(255, 178, 34, 34);
    public static readonly Color FloralWhite = new(255, 255, 250, 240);
    public static readonly Color ForestGreen = new(255, 34, 139, 34);
    public static readonly Color Fuchsia = new(255, 255, 0, 255);
    public static readonly Color Gainsboro = new(255, 220, 220, 220);
    public static readonly Color GhostWhite = new(255, 248, 248, 255);
    public static readonly Color Goldenrod = new(255, 218, 165, 32);
    public static readonly Color GreenYellow = new(255, 173, 255, 47);
    public static readonly Color Honeydew = new(255, 240, 255, 240);
    public static readonly Color HotPink = new(255, 255, 105, 180);
    public static readonly Color IndianRed = new(255, 205, 92, 92);
    public static readonly Color Khaki = new(255, 240, 230, 140);
    public static readonly Color Lavender = new(255, 230, 230, 250);
    public static readonly Color LavenderBlush = new(255, 255, 240, 245);
    public static readonly Color LawnGreen = new(255, 124, 252, 0);
    public static readonly Color LemonChiffon = new(255, 255, 250, 205);
    public static readonly Color LightCoral = new(255, 240, 128, 128);
    public static readonly Color LightCyan = new(255, 224, 255, 255);
    public static readonly Color LightGoldenrodYellow = new(255, 250, 250, 210);
    public static readonly Color LightPink = new(255, 255, 182, 193);
    public static readonly Color LightSalmon = new(255, 255, 160, 122);
    public static readonly Color LightSeaGreen = new(255, 32, 178, 170);
    public static readonly Color LightSkyBlue = new(255, 135, 206, 250);
    public static readonly Color LightSlateGray = new(255, 119, 136, 153);
    public static readonly Color LightSteelBlue = new(255, 176, 196, 222);
    public static readonly Color LightYellow = new(255, 255, 255, 224);
    public static readonly Color LimeGreen = new(255, 50, 205, 50);
    public static readonly Color Linen = new(255, 250, 240, 230);
    public static readonly Color MediumAquamarine = new(255, 102, 205, 170);
    public static readonly Color MediumBlue = new(255, 0, 0, 205);
    public static readonly Color MediumOrchid = new(255, 186, 85, 211);
    public static readonly Color MediumPurple = new(255, 147, 112, 219);
    public static readonly Color MediumSeaGreen = new(255, 60, 179, 113);
    public static readonly Color MediumSlateBlue = new(255, 123, 104, 238);
    public static readonly Color MediumSpringGreen = new(255, 0, 250, 154);
    public static readonly Color MediumTurquoise = new(255, 72, 209, 204);
    public static readonly Color MediumVioletRed = new(255, 199, 21, 133);
    public static readonly Color MidnightBlue = new(255, 25, 25, 112);
    public static readonly Color MintCream = new(255, 245, 255, 250);
    public static readonly Color MistyRose = new(255, 255, 228, 225);
    public static readonly Color Moccasin = new(255, 255, 228, 181);
    public static readonly Color NavajoWhite = new(255, 255, 222, 173);
    public static readonly Color OldLace = new(255, 253, 245, 230);
    public static readonly Color OliveDrab = new(255, 107, 142, 35);
    public static readonly Color OrangeRed = new(255, 255, 69, 0);
    public static readonly Color Orchid = new(255, 218, 112, 214);
    public static readonly Color PaleGoldenrod = new(255, 238, 232, 170);
    public static readonly Color PaleGreen = new(255, 152, 251, 152);
    public static readonly Color PaleTurquoise = new(255, 175, 238, 238);
    public static readonly Color PaleVioletRed = new(255, 219, 112, 147);
    public static readonly Color PapayaWhip = new(255, 255, 239, 213);
    public static readonly Color PeachPuff = new(255, 255, 218, 185);
    public static readonly Color Peru = new(255, 205, 133, 63);
    public static readonly Color Plum = new(255, 221, 160, 221);
    public static readonly Color PowderBlue = new(255, 176, 224, 230);
    public static readonly Color RosyBrown = new(255, 188, 143, 143);
    public static readonly Color RoyalBlue = new(255, 65, 105, 225);
    public static readonly Color SaddleBrown = new(255, 139, 69, 19);
    public static readonly Color Salmon = new(255, 250, 128, 114);
    public static readonly Color SandyBrown = new(255, 244, 164, 96);
    public static readonly Color SeaGreen = new(255, 46, 139, 87);
    public static readonly Color SeaShell = new(255, 255, 245, 238);
    public static readonly Color Sienna = new(255, 160, 82, 45);
    public static readonly Color SkyBlue = new(255, 135, 206, 235);
    public static readonly Color SlateBlue = new(255, 106, 90, 205);
    public static readonly Color SlateGray = new(255, 112, 128, 144);
    public static readonly Color SpringGreen = new(255, 0, 255, 127);
    public static readonly Color SteelBlue = new(255, 70, 130, 180);
    public static readonly Color Tan = new(255, 210, 180, 140);
    public static readonly Color Thistle = new(255, 216, 191, 216);
    public static readonly Color Tomato = new(255, 255, 99, 71);
    public static readonly Color Turquoise = new(255, 64, 224, 208);
    public static readonly Color Violet = new(255, 238, 130, 238);
    public static readonly Color Wheat = new(255, 245, 222, 179);
    public static readonly Color WhiteSmoke = new(255, 245, 245, 245);
    public static readonly Color YellowGreen = new(255, 154, 205, 50);
}
