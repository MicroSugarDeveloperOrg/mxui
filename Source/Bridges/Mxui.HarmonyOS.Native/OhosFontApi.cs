using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.HarmonyOS.Native;

/// <summary>OH_Drawing_FontStyleStruct (native_drawing/drawing_text_typography.h).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct OhosFontStyle
{
    /// <summary>0 to 8 for the weights 100 to 900.</summary>
    internal int Weight;
    /// <summary>1 to 9, 5 is normal.</summary>
    internal int Width;
    /// <summary>0 upright, 1 italic.</summary>
    internal int Slant;
}

/// <summary>Hand-typed because the style is passed by value.</summary>
internal static partial class OhosFontApi
{
    [LibraryImport("libnative_drawing.so", EntryPoint = "OH_Drawing_SetTextStyleFontStyleStruct")]
    internal static partial void SetTextStyle(nint textStyle, OhosFontStyle style);

    [LibraryImport("libnative_drawing.so", EntryPoint = "OH_Drawing_FontMgrMatchFamilyStyle")]
    internal static partial nint MatchFamilyStyle(nint manager, nint family, OhosFontStyle style);

    [LibraryImport("libnative_drawing.so", EntryPoint = "OH_Drawing_FontMgrMatchFamilyStyleCharacter")]
    internal static partial nint MatchFamilyStyleCharacter(nint manager, nint family, OhosFontStyle style, nint languages, int languageCount, int character);
}
