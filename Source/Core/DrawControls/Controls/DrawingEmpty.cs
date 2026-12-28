namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless empty state. Header is the description, Cover replaces the illustration,
/// Content holds optional detail and Footer holds application actions.</summary>
public class DrawingEmpty : DrawingHeaderContentControl
{
    public DrawingEmpty() => SetControlText(HeaderProperty, "Common.NoData");
}
