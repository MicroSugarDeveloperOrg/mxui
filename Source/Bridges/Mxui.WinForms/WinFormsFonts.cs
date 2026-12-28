using System.Drawing;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.WinForms;

/// <summary>Shared native/drawing font factory. Returned Fonts belong to the caller.</summary>
public static class WinFormsFonts
{
    // Follows Application.SetDefaultFont; read only when no requested family is available.
    internal static readonly Func<System.Drawing.FontFamily> DefaultFamily = static () => System.Windows.Forms.Control.DefaultFont.FontFamily;

    /// <summary>Creates the best matching GDI+ font, including fonts registered with the application.</summary>
    public static Font Create(FontDescriptor descriptor, GraphicsUnit unit = GraphicsUnit.Pixel) =>
        GdiFontFactory.Create(descriptor, unit, DefaultFamily);
}
