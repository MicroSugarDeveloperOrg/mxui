namespace MicroSugar.Mxui.Rendering;

internal static class WindowsTextLocale
{
    // Match the GDI+ (A67) application policy: untagged Han text prefers
    // Simplified Chinese glyphs independently of the Windows display language.
    internal const string Default = "zh-CN";
}
