namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleWindow
{
    public RenderSampleBindingModel BindingExample { get; } = new();
    public RenderSampleMetricModel MetricExample { get; } = new();
    public RenderSampleWindow()
    {
        InitializeModule();
        CustomValueScene.DataContext = MetricExample;
        ((DrawControls.DrawingButton)((DrawControls.DrawingStack)CustomValueScene.Children[0]).Children[0]).Click += (_, _) => MetricExample.Advance();
        var applicationFont = FontAssetScene.FontFamily;
        NativeFontExample.TextStyle = Typography.FontDescriptor.ForFamily(applicationFont, 14);
        var fontButton = (DrawControls.DrawingButton)((DrawControls.DrawingStack)FontAssetScene.Children[0]).Children[0];
        var fontMode = 0;
        fontButton.Click += (_, _) =>
        {
            fontMode = (fontMode + 1) % 3;
            FontAssetScene.FontFamily = fontMode == 1 ? Typography.FontFamily.System : applicationFont;
            FontAssetScene.FontWeight = fontMode == 2 ? Typography.FontWeight.Bold : Typography.FontWeight.Normal;
            NativeFontExample.TextStyle = Typography.FontDescriptor.ForFamily(FontAssetScene.FontFamily, 14, FontAssetScene.FontWeight);
            fontButton.Content = fontMode switch { 1 => "Font: platform default", 2 => "Font: application candidates / bold", _ => "Font: application candidates" };
        };
        DiscoveredBindingScene.DataContext = BindingExample;
        DynamicGridScene.DataContext = BindingExample;
        NativeDynamicGrid.SetBinding(Grid.ColumnDefinitionsProperty,
            new Data.TypedBinding<RenderSampleBindingModel, IList<ColumnDefinition>>(BindingExample, static source => source.Columns, nameof(RenderSampleBindingModel.Columns)));
        var dynamicStack = (DrawControls.DrawingStack)DynamicGridScene.Children[0];
        ((DrawControls.DrawingButton)dynamicStack.Children[0]).Click += (_, _) => BindingExample.AdvanceGrid();
        var stack = (DrawControls.DrawingStack)DiscoveredBindingScene.Children[0];
        ((DrawControls.DrawingButton)stack.Children[0]).Click += (_, _) => BindingExample.ToggleAccent();
    }
}
