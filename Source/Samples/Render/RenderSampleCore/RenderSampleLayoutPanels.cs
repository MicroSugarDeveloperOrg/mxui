using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleLayoutPanels
{
    public RenderSampleLayoutPanels()
    {
        InitializeModule();
        ClippedTextInput.RenderTransform = new DrawingTransform(1.25, 0, 0, 1.1, 16, 2);
        ScaledChoice.ItemsSource = new[] { "北区", "中区", "南区" };
        RichTextChoice.ItemsSource = ScaledChoice.ItemsSource;
        ScaledRichText.Template = RenderSampleScrollingTextAreaTemplate.Create();
        ScaledRichText.RichText = new RichTextDocument(new[]
        {
            new RichTextRun("Scroll rich text", new(new FontDescriptor(fontSize: 20, weight: FontWeight.Bold), Colors.Blue)),
            new RichTextRun("\n" + string.Join("\n", Enumerable.Range(1, 36).Select(line =>
                $"第 {line:D2} 行 · " + string.Concat(Enumerable.Repeat("富文本滚动 / Rich text scrolling   ", 5)))))
        });
        ScaledRichText.Selection = new TextSelection(0, 0);
        ResetRichScroll.Command = new Command(() => ScaledRichText.ScrollViewer?.ScrollTo(0, 0));
        ReverseDock.Click += (_, _) => DockLayout.FlowDirection = DockLayout.FlowDirection == DrawingFlowDirection.LeftToRight
            ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight;
        ToggleDockFill.Click += (_, _) => DockLayout.LastChildFill = !DockLayout.LastChildFill;
        ChangeWrapAxis.Click += (_, _) =>
        {
            var vertical = WrapLayout.Orientation == Orientation.Horizontal;
            WrapLayout.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
            WrapLayout.Height = vertical ? 112 : double.NaN;
        };
        ChangeWrapAlignment.Click += (_, _) => WrapLayout.ItemsAlignment = WrapLayout.ItemsAlignment switch
        {
            WrapPanelItemsAlignment.Start => WrapPanelItemsAlignment.Center,
            WrapPanelItemsAlignment.Center => WrapPanelItemsAlignment.End,
            _ => WrapPanelItemsAlignment.Start
        };
        ReverseWrap.Click += (_, _) => WrapLayout.FlowDirection = WrapLayout.FlowDirection == DrawingFlowDirection.LeftToRight
            ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight;
        ToggleWrapItem.Click += (_, _) => SecondWrapItem.IsVisible = !SecondWrapItem.IsVisible;
        ChangeUniformColumns.Click += (_, _) => UniformLayout.Columns = UniformLayout.Columns == 3 ? 2 : 3;
        ReverseUniform.Click += (_, _) => UniformLayout.FlowDirection = UniformLayout.FlowDirection == DrawingFlowDirection.LeftToRight
            ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight;
        ToggleUniformItem.Click += (_, _) => FirstUniformItem.IsVisible = !FirstUniformItem.IsVisible;
        ResizeRelativeAnchor.Click += (_, _) => RelativeLeading.Width = RelativeLeading.Width == 120 ? 180 : 120;
        ReverseRelative.Click += (_, _) => RelativeLayout.FlowDirection = RelativeLayout.FlowDirection == DrawingFlowDirection.LeftToRight
            ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight;
    }
}
