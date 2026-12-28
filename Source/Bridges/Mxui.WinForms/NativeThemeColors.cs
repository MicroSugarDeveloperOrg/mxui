using System.Drawing;

namespace MicroSugar.Mxui.WinForms;

/// <summary>Default colors for native controls in an area with its own light or dark variant. Windows Forms has one color
/// mode for the whole application.</summary>
internal readonly record struct NativeThemeColors(Color Text, Color Input, Color Button)
{
    private static readonly NativeThemeColors Light = new(Color.Black, Color.White, Color.FromArgb(240, 240, 240));
    private static readonly NativeThemeColors Dark = new(Color.White, Color.FromArgb(50, 50, 50), Color.FromArgb(55, 55, 55));
    internal static NativeThemeColors? For(ThemeVariant? variant) => variant is null ? null : variant.Equals(ThemeVariant.Dark) ? Dark : Light;
}
