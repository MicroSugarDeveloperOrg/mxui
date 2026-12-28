using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace SampleCore;

/// <summary>
/// TextBlock（native 静态文本）的实机验证载体。
///
/// <para>
/// <b>它验的是什么</b>：<see cref="TextBlock"/> 是首个走「内容固有尺寸通道」
///（<c>View.GetNaturalSize</c> → <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>）的控件 ——
/// 下面每一格都<b>不设宽高</b>，尺寸完全由平台文本引擎量出来。
/// 一轮运行能看出：
/// <list type="number">
/// <item><b>自然尺寸生效</b> —— Stack 里的文字按内容宽度收缩，不再塌 0；</item>
/// <item><b>Grid Auto 列</b> —— 列宽 = 文字自然宽，Star 列吃掉剩余；</item>
/// <item><b>DPI 一致性</b> —— 150% 缩放下文字大小与几何同比例
///（GTK 桥的字体路径在 Windows 分数缩放下必须与几何走同一因子）；</item>
/// <item><b>排版属性</b> —— 前景/对齐/省略号/换行各自的降级表现
///（例如 WinForms 的 Wrap 就是单行）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么不放进 MainWindow</b>：与 TitleBarWindow 同一条理由 ——
/// MainWindow 是"内容布局能力"的全景样例，行数与宽度都已经吃紧；
/// 把一个控件的专项验证隔离进自己的窗口，坏了只坏一个窗口，
/// 对照也干净（主窗口永远是对的基线）。
/// </para>
/// </summary>
public class TextBlockWindow : Window
{
    public TextBlockWindow()
    {
        Title = "TextBlock 验证";
        Width = 680;
        Height = 460;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Colors.White);

        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 10,
            Padding = new Thickness(20),
        };

        stack.Children.Add(new TextBlock
        {
            Text = "① 自然尺寸：Stack 里不设宽高，宽度正好包住文字",
            TextStyle = new FontDescriptor(fontSize: 16d, weight: FontWeight.Bold),
        });

        stack.Children.Add(new TextBlock
        {
            Text = "② 前景 + 默认字体：Foreground 设了才写平台文字色（null = 主题色）",
            Foreground = Colors.DodgerBlue,
        });

        stack.Children.Add(new TextBlock
        {
            Text = "③ 居中对齐：整行填满约束宽，文字在中间",
            Foreground = Colors.Black,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            TextAlignment = TextLayoutAlignment.Center,
        });

        // ④ 省略号：显式 Width 是换行/截断的边界。
        stack.Children.Add(new TextBlock
        {
            Text = "④ 显式宽度 320 + 字符省略号：超出边界的文字会变成省略号收尾",
            Width = 320d,
            Trimming = TextLayoutTrimming.CharacterEllipsis,
            Foreground = Colors.Black,
        });

        // ⑤ 换行：约束宽由父容器给（此处 Stack 的整行宽）。
        //    WinForms 上会降级为单行（平台能力，能力矩阵如记录）。
        stack.Children.Add(new TextBlock
        {
            Text = "⑤ 换行模式：约束宽是多少，文字就在哪里折行；这一格在 WinForms 上会看到单行，其余平台两行。",
            Wrapping = TextLayoutWrapping.Wrap,
            MaxLines = 2,
            Foreground = Colors.Black,
        });

        // ⑥ 行高（WinForms/GTK/iOS/macOS 降级为字体默认行高，见能力矩阵）。
        stack.Children.Add(new TextBlock
        {
            Text = "⑥ 显式行高 28：支持的平台行距会明显拉开",
            LineHeight = 28d,
            Foreground = Colors.Black,
        });

        // ⑦ Grid Auto 列：列宽 = 文字自然宽，Star 列吃掉剩余 —— Auto 列第一次真正"按内容收缩"。
        var autoGrid = new Grid { ColumnSpacing = 12 };
        autoGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        autoGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        var autoText = new TextBlock { Text = "⑦ Auto 列按我的自然宽度收缩", Foreground = Colors.Black };
        var starPlaceholder = new TextBlock
        {
            Text = "← Star 列吃剩余",
            Foreground = Colors.Gray,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            TextAlignment = TextLayoutAlignment.End,
        };
        Grid.SetColumn(autoText, 0);
        Grid.SetColumn(starPlaceholder, 1);
        autoGrid.Children.Add(autoText);
        autoGrid.Children.Add(starPlaceholder);
        stack.Children.Add(autoGrid);

        Content = stack;
    }
}
