namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard XAML DropDownButton: a button whose click opens its <see cref="DrawingButton.Flyout"/>
/// (existing button behavior, with :flyout-open). Themes add the drop-down arrow.</summary>
public class DrawingDropDownButton : DrawingButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingDropDownButton);
}
