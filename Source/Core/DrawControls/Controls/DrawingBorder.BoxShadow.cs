namespace MicroSugar.Mxui.DrawControls;

// BoxShadow and BackgroundSizing are inherited from DrawingContentPresenter. Only the exact DrawingBorder declares
// its shadow extent as ink: derived painters (interaction or overlay chrome) may draw beyond it and stay unknown.
public partial class DrawingBorder
{
    private protected override bool DeclaresShadowInk => GetType() == typeof(DrawingBorder);
}
