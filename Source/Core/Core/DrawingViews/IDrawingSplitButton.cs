namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingSplitButton : IDrawingButton
{
    IDrawingFlyout? DropDownFlyout { get; set; }
    bool OpenDropDown();
    void CloseDropDown();
}
