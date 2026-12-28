namespace MicroSugar.Mxui.DrawControls;

/// <summary>Handler-free checkable button. Null represents an indeterminate state.</summary>
public interface IDrawingToggleButton : IDrawingButton
{
    bool? IsChecked { get; set; }
    bool IsThreeState { get; set; }
    event EventHandler? IsCheckedChanged;
}

public interface IDrawingCheckBox : IDrawingToggleButton { }

public interface IDrawingRadioButton : IDrawingToggleButton
{
    string? GroupName { get; set; }
}
