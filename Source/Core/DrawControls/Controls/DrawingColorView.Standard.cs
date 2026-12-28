using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

// Standard ColorView.PaletteColors: a plain color list becomes the view's ColorPalette (entries named by hex).
public partial class DrawingColorView
{
    public IEnumerable<Color>? PaletteColors
    {
        get => Palette?.Select(entry => entry.Color);
        set => Palette = value is null ? null : new ColorPalette(value.Select(color => new ColorPaletteEntry(color.ToString(), color)));
    }
}
