using System.Windows.Input;

namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingNumericUpDown : IDrawingTemplatedControl
{
    decimal? Value { get; set; }
    decimal Minimum { get; set; }
    decimal Maximum { get; set; }
    decimal Increment { get; set; }
    int? Precision { get; set; }
    bool IsKeyboardEnabled { get; set; }
    bool IsWheelEnabled { get; set; }
    string? Placeholder { get; set; }
    bool IsReadOnly { get; set; }
    string Text { get; set; }
    string FormatString { get; set; }
    string CultureName { get; set; }
    bool HasInvalidText { get; }
    bool CanIncrease { get; }
    bool CanDecrease { get; }
    ICommand IncreaseCommand { get; }
    ICommand DecreaseCommand { get; }
    ICommand CommitCommand { get; }
    ICommand CancelCommand { get; }
    IDrawingTextEditorPart? EditorPart { get; }
    bool CommitText();
    void CancelEdit();
    void Spin(int direction);
    event EventHandler? ValueChanged;
}
