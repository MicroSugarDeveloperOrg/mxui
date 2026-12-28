using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleShapes
{
    // Immutable sample data is shared, not recomputed on each gallery visit.
    private static readonly Lazy<DrawingGeometry> CombinedGeometry = new(() =>
        DrawingGeometry.Rectangle(new Rect(0, 0, 120, 80))
            .Combine(DrawingGeometry.Ellipse(new Rect(30, 10, 60, 60)), DrawingPathBooleanOperation.Difference));
    private bool _alternate;
    private bool _clipEnabled = true;
    public RenderSampleShapes()
    {


        InitializeModule();
        ToggleBorderClip.Click += (_,_)=>
        {
            BorderClipDemo.ClipToBounds=ToggleBorderClip.IsChecked==true;
            ToggleBorderClip.Content="Border ClipToBounds = "+BorderClipDemo.ClipToBounds;
            Status.Text=BorderClipDemo.ClipToBounds?"已开启边界裁剪：边框外与圆角缺口均不能点击子内容。":"已关闭边界裁剪：超出边框的按钮部分也可点击。";
        };
        ToggleBorderCorners.Click += (_,_)=>
        {BorderClipDemo.CornerRadius=new CornerRadius(ToggleBorderCorners.IsChecked==true?24:0);ToggleBorderCorners.Content="Border 圆角 = "+(ToggleBorderCorners.IsChecked==true?24:0);};
        BorderOverflowButton.Click += (_,_)=>Status.Text="Border 子按钮被点击（溢出部分仅在关闭 ClipToBounds 时可命中）。";
        foreach (var shape in new DrawingShape[] { Ring, Rectangle, Ellipse, Line, Polyline, Polygon, Curves, Combined })
            shape.PointerPressed += (_, _) => Status.Text = "轮廓命中：" + shape.GetType().Name;
        Combined.Data = CombinedGeometry.Value;
        ControlLayout.Children.Add(new DrawingTextBlock { Text = "偏心焦点 R2：椭圆渐变；虚线示例使用 Round 端点与 Miter 连接。", Wrapping = TextLayoutWrapping.Wrap });
        ControlLayout.Children.Add(new DrawingRectangle { Width = 240, Height = 100,
            Fill = new RadialGradientBrush(new Point(.5, .5), .5, .5, new Point(.3, .5),
                new GradientStop(0, Colors.White), new GradientStop(1, Colors.Blue)) });
        ChangeGeometry.Click += (_, _) =>
        {
            _alternate = !_alternate;
            Ring.Stretch = _alternate ? MicroSugar.Mxui.Media.ImageStretch.Fill : MicroSugar.Mxui.Media.ImageStretch.Uniform;
            Polygon.Points = DrawingPoints.Parse(_alternate ? "0,50 50,0 100,50 50,100" : "0,0 100,0 70,70 20,100");
            Status.Text = "几何与拉伸已更新，绘制和命中同步失效。";
        };
        ToggleClip.Click += (_, _) =>
        {
            _clipEnabled = !_clipEnabled;
            if (_clipEnabled) ClipDemo.ClearValue(DrawingElement.ClipProperty);
            else ClipDemo.Clip = null;
            Status.Text = _clipEnabled ? "Geometry Clip 已恢复：CSS 值重新生效。" : "Geometry Clip 已移除：整棵子树恢复绘制。";
        };
        ClipButton.Click += (_, _) => Status.Text = "裁剪区域按钮命中；孔洞不会触发此事件。";
    }
}

