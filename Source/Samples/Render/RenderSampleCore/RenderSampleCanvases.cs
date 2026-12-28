using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleCanvases : DrawingUserControl
{
    public RenderSampleCanvases()
    {
        var body = new DrawingStack { Spacing = 12 };
        Children.Add(body);
        body.Children.Add(new DrawingTextBlock{Text="Canvas 使用物理 Left／Top／Right／Bottom，不以内容范围撑大父级；RTL 不镜像这些定位值。",Wrapping=TextLayoutWrapping.Wrap});
        var canvas=new DrawingCanvas{Height=180};canvas.SetDynamicResource(DrawingElement.BackgroundProperty,"antd.surface");
        var direction = new DrawingButton { Content = "切换画布阅读方向", Focusable = false };
        direction.Click += (_, _) => canvas.FlowDirection = canvas.FlowDirection == DrawingFlowDirection.LeftToRight
            ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight;
        body.Children.Add(direction);
        var overlay = new DrawingButton { Content = "画布上层", Width = 96, Height = 32, ZIndex = 2 };
        DrawingCanvas.SetLeft(overlay, 100);
        DrawingCanvas.SetTop(overlay, 34);
        canvas.Children.Add(overlay);
        var movable=new DrawingButton{Content="点击移动",Width=130,Height=44};DrawingCanvas.SetLeft(movable,20);DrawingCanvas.SetTop(movable,20);
        movable.Click+=(_,_)=>DrawingCanvas.SetLeft(movable,DrawingCanvas.GetLeft(movable)<100?150:20);canvas.Children.Add(movable);
        var anchored=new DrawingButton{Content="Right / Bottom",Width=150,Height=44};DrawingCanvas.SetRight(anchored,12);DrawingCanvas.SetBottom(anchored,12);canvas.Children.Add(anchored);
        body.Children.Add(new DrawingBorder{Padding=new Thickness(1),Child=canvas});
    }
}
