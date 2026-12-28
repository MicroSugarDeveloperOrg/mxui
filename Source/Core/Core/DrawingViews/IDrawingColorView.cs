using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingColorView : IDrawingTemplatedControl
{
    Color SelectedColor { get; set; }
    ColorPalette? Palette { get; set; }
    bool IsReadOnly { get; set; }
    string Text { get; set; }
    bool HasInvalidText { get; }
    bool CommitText();
    bool SetHsv(double hue, double saturation, double value, double alpha = 1);
    bool SelectPaletteColor(int index);
    event EventHandler? ColorChanged;
}
