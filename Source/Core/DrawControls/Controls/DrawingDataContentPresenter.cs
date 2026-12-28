namespace MicroSugar.Mxui.DrawControls;

/// <summary>Projects selection data through DataTemplate/text without borrowing a data object's visual tree.</summary>
public class DrawingDataContentPresenter : DrawingContentPresenter
{
    protected override bool TreatContentAsData => true;
}
