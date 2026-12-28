namespace MicroSugar.Mxui.DrawControls;

public enum DrawingRadioOptionType { Default, Button }
public enum DrawingRadioButtonStyle { Outline, Solid }
public enum DrawingRadioSize { Small, Medium, Large }

/// <summary>A single, optionally empty choice over borrowed application data.</summary>
public interface IDrawingRadioGroup : IDrawingListBox
{
    object? SelectedValue { get; set; }
    Orientation Orientation { get; set; }
    bool IsBlock { get; set; }
    DrawingRadioOptionType OptionType { get; set; }
    DrawingRadioButtonStyle ButtonStyle { get; set; }
    DrawingRadioSize Size { get; set; }
}
