using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional selection/copy contract for immutable display text. No editing or IME activation.</summary>
public interface IDrawingSelectableTextBlock : IDrawingTextBlock
{
    bool IsSelectable { get; set; }
    Brush? SelectionBrush { get; set; }
    TextSelection Selection { get; set; }
    string SelectedText { get; }
    void SelectAll();
    void SelectText(int anchor, int caret);
    Task<bool> CopyAsync();
}
