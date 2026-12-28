using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;

namespace SampleCore;

/// <summary>
/// 自由形状挂件：聊天气泡轮廓（圆角矩形主体 + 三角形尾巴）。
///
/// <para>
/// 它是 <see cref="IWindow.Shape"/>（Region 档位）的演示载体 —— 一组基本形状的
/// 并集轮廓，<b>视觉与输入一起裁</b>：
/// <list type="bullet">
/// <item>WASM → CSS <c>clip-path</c>（轮廓精确带 AA，命中跟随）；</item>
/// <item>GTK3 / WinForms / WinUI → region 一族（硬边，命中由系统跟随）；</item>
/// <item>macOS / GTK4 / 移动端 → 静默无效果，窗口保持矩形（用
/// <c>IsShapeSupported(WindowShapeKind.Region)</c> 查询后可自行换形态 ——
/// 注意查询要等窗口装配到平台之后，构造期 Handler 还没接上）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>内容与形状的分工</b>：内容是一层铺满窗口的纯色 <see cref="Border"/>，
/// 不带 CornerRadius —— 裁剪完全由窗口 Shape 负责。这与 <see cref="WidgetWindow"/>
/// 的"Border 画圆角兜底"正好相反：形状已经不属于"矩形轮廓圆化"，
/// 内容层再画圆角反而会把气泡尾巴的角削圆。不生效平台上窗口退化为矩形
/// （内容铺满矩形），是能力协商的预期结果。
/// </para>
///
/// <para>
/// <b>优先级演示</b>：本窗口同时设了 <see cref="IWindow.CornerRadius"/>，
/// 用于验证"Shape 压过 CornerRadius"这条硬规则 —— 支持方（全部落地平台）
/// 不应看到两者叠加的痕迹；穿透开关留给调用方，与形状正交、任意组合。
/// </para>
/// </summary>
public class ShapeWidgetWindow : Window
{
    public ShapeWidgetWindow(string title, Color color, bool inputTransparent, double x, double y)
    {
        Title = title;
        X = x;
        Y = y;
        Width = 220;
        Height = 170;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        TopMost = true;
        ShowInTaskbar = false;
        Opacity = 0.95d;
        IsInputTransparent = inputTransparent;

        // 气泡 = 圆角矩形主体（0,0 ~ 1,0.72）+ 三角尾巴（主体右下角向下收尖）。
        // 相对坐标：窗口拉伸形状跟着走，不依赖具体尺寸。
        Shape = new WindowShape(
            new WindowShapeRectangle(new Rect(0, 0, 1, 0.72)),
            new WindowShapePolygon(
                new Point(0.62, 0.72),
                new Point(0.86, 0.72),
                new Point(0.70, 1.0)));

        // 故意同时设圆角：验证"Shape 压过 CornerRadius"（见类注释的优先级演示）。
        CornerRadius = 18;

        // 内容铺满窗口即可，裁剪交给窗口 Shape —— 不带 CornerRadius（见类注释）。
        Content = new Border
        {
            Background = new SolidColorBrush(color),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
    }
}
