using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace SampleCore;

/// <summary>
/// TextBox（native 文本输入）的实机验证载体。
///
/// <para>
/// <b>它验的是什么</b>：<see cref="TextBox"/> 是首个带<b>双向数据流</b>的控件 ——
/// 程序化赋值下发、用户输入经 <see cref="ITextBox.OnTextChanged"/> 回灌，
/// 中间有防回环闸门。一轮运行能看出：
/// <list type="number">
/// <item><b>输入回灌</b> —— 在 ① 里打字，下方 TextBlock 实时回显
///（走 TextChanged，内容即平台的最终值）；</item>
/// <item><b>程序化赋值不回环</b> —— 点"程序化改文本"按钮，输入框内容被替换，
/// 不会触发输入风暴；</item>
/// <item><b>密码模式</b> —— ② 显示回显符，Text 里仍是原文；</item>
/// <item><b>只读</b> —— ③ 拒绝输入但可选中复制；</item>
/// <item><b>MaxLength / 对齐 / 自然高度</b> —— ④⑤⑥ 各一格。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么不放进 MainWindow</b>：与 TextBlockWindow 同一条理由 ——
/// 控件的专项验证隔离进自己的窗口，坏了只坏一个窗口。
/// </para>
/// </summary>
public class TextBoxWindow : Window
{
    public TextBoxWindow()
    {
        Title = "TextBox 验证";
        Width = 680;
        Height = 520;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Colors.White);

        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 12,
            Padding = new Thickness(20),
        };

        // ① 普通输入 + TextChanged 实时回显：输入回灌链路的直接观察点。
        var echo = new TextBlock
        {
            Text = "（在这里输入，回显会实时更新）",
            Foreground = Colors.Gray,
        };
        stack.Children.Add(new TextBlock
        {
            Text = "① 普通输入（TextChanged 实时回显）",
            TextStyle = new FontDescriptor(fontSize: 14d, weight: FontWeight.Bold),
        });
        var input = new TextBox
        {
            Placeholder = "在这里打字……",
            Foreground = Colors.Black,
        };
        input.TextChanged += (_, e) => echo.Text = $"当前内容：{e.Text}";
        stack.Children.Add(input);
        stack.Children.Add(echo);

        // ② 程序化赋值：防回环的直接观察点（内容被替换、无输入风暴）。
        var programmatic = new TextBox
        {
            Text = "初始文本",
            Foreground = Colors.Black,
        };
        var setButton = new Button
        {
            Content = "程序化改文本",
            Width = 120,
            Height = 32,
        };
        setButton.Click += (_, _) => programmatic.Text = $"程序化赋值 #{DateTime.Now.Second}";
        stack.Children.Add(new TextBlock
        {
            Text = "② 程序化赋值（点按钮替换内容，观察无回环）",
            TextStyle = new FontDescriptor(fontSize: 14d, weight: FontWeight.Bold),
        });
        stack.Children.Add(programmatic);
        stack.Children.Add(setButton);

        // ③ 密码模式：显示回显符，Text 里是原文。
        var passwordEcho = new TextBlock { Foreground = Colors.Gray };
        stack.Children.Add(new TextBlock
        {
            Text = "③ 密码模式（显示回显符，Text 是原文）",
            TextStyle = new FontDescriptor(fontSize: 14d, weight: FontWeight.Bold),
        });
        var password = new TextBox
        {
            IsPassword = true,
            Foreground = Colors.Black,
        };
        password.TextChanged += (_, e) => passwordEcho.Text = $"Text 实际值长度：{e.Text.Length}";
        stack.Children.Add(password);
        stack.Children.Add(passwordEcho);

        // ④ 只读：拒绝输入但可选中复制。
        stack.Children.Add(new TextBlock
        {
            Text = "④ 只读（可选中复制，不能改）",
            TextStyle = new FontDescriptor(fontSize: 14d, weight: FontWeight.Bold),
        });
        stack.Children.Add(new TextBox
        {
            Text = "只读文本：选中我可以复制",
            IsReadOnly = true,
            Foreground = Colors.Black,
        });

        // ⑤ MaxLength + 对齐：超长输入被平台拒绝（0 = 不限，这里限 10）。
        stack.Children.Add(new TextBlock
        {
            Text = "⑤ MaxLength=10 + 居中对齐（超长输入被平台拒绝）",
            TextStyle = new FontDescriptor(fontSize: 14d, weight: FontWeight.Bold),
        });
        stack.Children.Add(new TextBox
        {
            Placeholder = "最多输入 10 个字符",
            MaxLength = 10,
            TextAlignment = TextLayoutAlignment.Center,
            Foreground = Colors.Black,
        });

        // ⑥ 自然高度：不设 Height，Auto 行吃输入框的行高（首个走 GetNaturalSize 的编辑控件）。
        stack.Children.Add(new TextBlock
        {
            Text = "⑥ 自然尺寸（未设宽高，由平台文本引擎量出）",
            TextStyle = new FontDescriptor(fontSize: 14d, weight: FontWeight.Bold),
        });
        var naturalGrid = new Grid { ColumnSpacing = 12 };
        naturalGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        naturalGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        var naturalBox = new TextBox
        {
            Placeholder = "Auto 列按自然宽收缩",
            Foreground = Colors.Black,
        };
        Grid.SetColumn(naturalBox, 0);
        naturalGrid.Children.Add(naturalBox);
        stack.Children.Add(naturalGrid);

        Content = stack;
    }
}
