using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;

namespace SampleCore;

/// <summary>
/// 桌面挂件形态的窗口：无边框、置顶、半透明、圆角、不进任务栏。
///
/// <para>
/// 它是"桌面挂件骨架"的演示载体。目前用到四块能力：
/// <list type="bullet">
/// <item><see cref="IWindow.IsInputTransparent"/>（点击穿透）—— 整窗不吃鼠标；</item>
/// <item><see cref="IWindow.CornerRadius"/>（窗口级圆角，2026-09 起）—— 由平台
/// 合成层裁剪窗口轮廓：Win11 走 DWM（命中/阴影/动画一致，半径被系统量化）、
/// macOS 走内容层（半径精确）、GTK3 走 region（视觉与输入一起裁，硬边）、
/// WASM 走 border-radius（命中跟随）。<b>不支持的平台静默无效果</b>
/// （GTK4 / 移动端），正是下面 Border 那层存在的理由 —— 它是统一的兜底。</item>
/// <item><see cref="Border.CornerRadius"/>（控件级圆角）—— 铺满窗口的
/// <see cref="Border"/> 把<b>内容</b>裁成圆角。窗口级圆角生效的平台两层叠加
/// （半径一致，观感不变）；不生效的平台由它单独兜底 —— 差别是那层"假圆角"
/// 不裁输入区域、系统预览仍是矩形，聊胜于无。</item>
/// <item><see cref="IWindow.Backdrop"/> = Transparent（透明窗口表面）—— 让
/// Border 圆角外的角落 fringe 真正透出桌面，GTK3（RGBA 视觉）与 macOS 上
/// 得到抗锯齿圆角的关键：region/layer 的硬边恰好藏在内容 alpha≈0 的区域里，
/// 内侧那半条 AA 渐变带完整存活。WinForms 按文档降级（窗口保持不透明），
/// 观感不变。</item>
/// </list>
/// 需要精确降级（比如 Win10 上改用别的形态）时，用
/// <c>window.IsShapeSupported(WindowShapeKind.RoundedCorners)</c> 在运行时查询 ——
/// 注意查询要等窗口装配到平台之后（构造期 Handler 还没接上，查询会抛）。
/// 后续补上层（窗口层级 / 贴桌面）与拖拽（<c>BeginDrag</c>）时，
/// 会继续往这个类型上加，而不是另起一个示例窗口。
/// </para>
///
/// <para>
/// <b>为什么没有标题栏也能活</b>：<see cref="WindowStyle.None"/> 去掉边框后
/// 系统不再提供拖动窗口的办法 —— 现阶段挂件不要求可拖动，
/// 位置在构造时给定即可。等 <c>BeginDrag</c> 落地后再补交互。
/// </para>
/// </summary>
public class WidgetWindow : Window
{
    public WidgetWindow(string title, Color color, bool inputTransparent, double x, double y)
        : this(title, new SolidColorBrush(color), inputTransparent, x, y)
    {
    }

    public WidgetWindow(string title, Brush brush, bool inputTransparent, double x, double y)
    {
        Title = title;
        X = x;
        Y = y;
        Width = 240;
        Height = 150;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        TopMost = true;
        ShowInTaskbar = false;
        Opacity = 0.9d;

        // 透明窗口表面：Border 圆角外的角落 fringe 透出桌面而非主题底色 ——
        // GTK3 / macOS 上圆角的 AA 就来自这一步（不支持的平台静默降级，
        // 窗口保持不透明，观感不变）。
        Backdrop = WindowBackdropKind.Transparent;

        // 本次要验的能力①：true 时整个窗口（含内容）不吃鼠标键盘，
        // 事件落到它下方的窗口上。视觉上完全不变 —— 这正是"命中测试与视觉正交"的体现。
        IsInputTransparent = inputTransparent;

        // 能力③：窗口级圆角。直接设 —— 支持的平台裁窗口轮廓（Win11 DWM /
        // macOS layer / GTK3 region / WASM CSS），不支持的平台静默无效果，
        // 由下面 Border 的同半径圆角兜底，观感在各平台都成立。
        CornerRadius = 18;

        // 能力②：控件级圆角兜底（见类注释的分工说明）。
        Content = new Border
        {
            Background = brush,
            CornerRadius = 18,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
    }
}
