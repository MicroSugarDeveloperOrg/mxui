using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleBorderBeam : DrawingStack
{
    private readonly IDisposable[] _hoverSubscriptions;
    public RenderSampleBorderBeam()
    {
        Spacing = 20; ClipToBounds = false;
        void Label(string text) => Children.Add(new DrawingTextBlock { Text = text, Wrapping = TextLayoutWrapping.Wrap });
        Label("BorderBeam 边框流光：沿容器边缘循环的装饰光束，支持多束、渐变、速度与线宽。");
        DrawingBorderBeam Card(string heading, string description, int count = 1, double seconds = 6, double size = 100)
        {
            var text = new DrawingStack { Spacing = 10 };
            text.Children.Add(new DrawingTextBlock { Text = heading, FontSize = 18 });
            text.Children.Add(new DrawingTextBlock { Text = description, Wrapping = TextLayoutWrapping.Wrap });
            var content = new DrawingBorder { Child = text, Padding = new Thickness(24), CornerRadius = new CornerRadius(12), BorderThickness = 1, Height = 150 };
            content.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");
            content.SetDynamicResource(DrawingElement.BorderBrushProperty, "antd.border");
            return new DrawingBorderBeam { Content = content, Width = 450, Count = count, Duration = TimeSpan.FromSeconds(seconds), BeamSize = size };
        }
        var first = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 24, ClipToBounds = false };
        first.Children.Add(Card("工作空间概览", "基础效果 · 1 束 · 6 秒一圈 · 100px 光段"));
        first.Children.Add(Card("多束流光", "均匀分布 · 3 束 · 6 秒一圈", 3)); Children.Add(first);
        var second = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 24, ClipToBounds = false };
        var gradient = Card("渐变色板", "蓝 → 青 → 绿 · 尾部保留透明渐隐", 2, 6, 120);
        gradient.BeamBrush = new LinearGradientBrush(new GradientStop(0, Color.FromHtml("#1677ff")),
            new GradientStop(.52, Color.FromHtml("#36cfc9")), new GradientStop(1, Color.FromHtml("#95de64")));
        var thick = Card("自定义宽度与速度", "3px 线宽 · 12 秒一圈 · 56px 光段", 1, 12, 56);
        thick.LineWidth = 3; thick.Outset = 0; thick.BeamBrush = new SolidColorBrush(Color.FromHtml("#eb2f96"));
        second.Children.Add(gradient); second.Children.Add(thick); Children.Add(second);
        var third = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 24, ClipToBounds = false };
        var hover = Card("悬停显示", "移入时显示，移出后停止绘制与帧订阅");
        hover.IsBeamVisible = false;
        void Hover(object? sender, DrawingRoutedPointerEventArgs args)
        {
            if (args.Pointer.Device is PointerDeviceType.Mouse or PointerDeviceType.Unknown)
                hover.IsBeamVisible = (DrawingTree.GetVisualRoot(hover) as IDrawingPointerPresence)?.IsMouseOver(hover) == true;
        }
        _hoverSubscriptions = new[] {
            DrawingTree.AddHandler(hover, DrawingInputRoutedEvents.PointerEntered, Hover, handledEventsToo: true),
            DrawingTree.AddHandler(hover, DrawingInputRoutedEvents.PointerExited, Hover, handledEventsToo: true) };
        third.Children.Add(hover);
        var custom = Card("动态圆角", "流光跟随内容圆角，点击下方按钮切换", 2, 3);
        var radius = new DrawingButton { Content = "切换圆角", Width = 140, Height = 32 };
        radius.Click += (_, _) =>
        {
            var border = (DrawingBorder)custom.Content!;
            border.CornerRadius = border.CornerRadius.TopLeft == 12 ? new CornerRadius(36, 4, 36, 4) : new CornerRadius(12);
        };
        ((DrawingStack)((DrawingBorder)custom.Content!).Child!).Children.Add(radius);
        third.Children.Add(custom); Children.Add(third);
        var toggle = new DrawingButton { Content = "切换全局动效", Width = 200, Height = 36, HorizontalAlignment = HorizontalAlignment.Left };
        toggle.Click += (_, _) =>
        {
            if ((DrawingTree.GetVisualRoot(this) as DrawingScene)?.Application is IDrawingMotionPolicyHost app)
            { app.DrawingAnimationsEnabled = !app.DrawingAnimationsEnabled; toggle.Content = app.DrawingAnimationsEnabled ? "动效已开启，点击关闭" : "动效已关闭，点击开启"; }
            else if (DrawingTree.GetVisualRoot(this) is DrawingScene scene) scene.AnimationsEnabled = !scene.AnimationsEnabled;
        };
        Children.Add(toggle);
        Label("流光关闭时保留内容与普通边框；遵守全局动效开关及减少动态效果偏好。");
    }
    protected override void OnDispose()
    { foreach (var subscription in _hoverSubscriptions) subscription.Dispose(); base.OnDispose(); }
}
