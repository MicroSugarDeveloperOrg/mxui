using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace SampleCore;

/// <summary>
/// 自定义标题栏（模型 B）的实机验证载体。
///
/// <para>
/// <b>它验的是什么</b>：把 <see cref="Window.TitleBarContent"/> 设成非 null 后，
/// 框架进入"自定义标题栏"模式 —— 标题带的<b>内容</b>由 Core 布局，
/// 系统按钮（关闭 / 最大化 / 最小化）仍由平台绘制与命中。
/// 这个窗口把这条通路上的每个可观察点都摆出来，一次运行就能看出：
/// <list type="number">
/// <item><b>标题带出现了</b> —— 顶部的自定义标题带，高度 = <see cref="Window.TitleBarHeight"/>
///       （由平台实测后回写，各平台不同：WinUI 约 32、GTK 由主题决定）。</item>
/// <item><b>能拖动</b> —— 在标题带的空白处按住拖，窗口应跟着走。
///       带内的按钮则不应触发拖动，而是正常点到。</item>
/// <item><b>双击最大化</b> —— 在标题带空白处双击，应切换最大化 / 还原。</item>
/// <item><b>系统按钮还活着</b> —— 右端的最小化 / 最大化 / 关闭仍是系统原生的。</item>
/// <item><b>客户区口径没变</b> —— 下面的内容不会被标题带盖住，也不会被顶掉一行。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么不放进 MainWindow</b>：MainWindow 是"内容布局能力"的全景样例，
/// 已经有 10 行、宽度吃紧；而自定义标题栏是<b>窗口级</b>能力，
/// 一旦启用就改变整个窗口的装饰形态，与内容样例不是一回事。
/// 单独一个窗口也便于对照 —— 主窗口保持系统标题栏，本窗口是自定义的，
/// 两个窗口并排就能看出差别。
/// </para>
///
/// <para>
/// <b>降级行为</b>：不支持的平台（Wasm / Android / iOS）上
/// <see cref="Window.IsTitleBarCustomSupported"/> 返回 false，本窗口的
/// <c>TitleBarContent</c> <b>静默无效果</b>（缺键不映射），窗口照常显示，
/// 只是顶部那条带不会出现。这是契约规定的正常分支，不是故障。
/// </para>
/// </summary>
public class TitleBarWindow : Window
{
    public TitleBarWindow()
    {
        Title = "自定义标题栏验证";
        Width = 900;
        Height = 620;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;

        // —— 客户区内容 ——
        //
        // 这部分**刻意做得简单**：它不是本窗口要验的东西。
        // 放几行说明与一个高度标尺，用来确认"客户区没被标题带侵占"。
        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 10,
            Padding = new Thickness(20),
        };

        // 用 Button 当标签（框架还没有文字元素，与 MainWindow 同一条惯例）。
        // 这些按钮不订阅 Click，是纯粹的"能显示一段字符串的控件"。
        stack.Children.Add(new Button
        {
            Content = "↓ 以上是自定义标题带（由 Core 布局），以下是客户区",
            Height = 34,
            HorizontalAlignment = HorizontalAlignment.Left,
        });

        // 高度标尺：一排 40px 高的方块，数一数就知道客户区起点在哪儿。
        // 若标题带是"叠"在客户区上的，第一条会被压掉一半 —— 一眼可见。
        var ruler = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
        };
        for (int i = 0; i < 8; i++)
        {
            ruler.Children.Add(new Button
            {
                Content = $"{i * 40}",
                Width = 78,
                Height = 40,
            });
        }
        stack.Children.Add(ruler);

        // 参数回显：TitleBarHeight 是平台回写的，不同平台数值不同。
        // 第一次刷新在平台上报高度时发生（构造期 Handler 还没接上，读不到）。
        var readout = new Button
        {
            Content = "TitleBarHeight = （等待平台回写…）",
            Height = 34,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        stack.Children.Add(readout);

        // 客户区尺寸回显 —— 与窗口高度对照，可反推标题带占了多少。
        var clientReadout = new Button
        {
            Content = "Client = （等待平台回写…）",
            Height = 34,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        stack.Children.Add(clientReadout);

        stack.Children.Add(new Button
        {
            Content =
                "验证要点：① 拖标题带空白处 → 窗口跟着走；" +
                "② 双击标题带空白处 → 最大化/还原；" +
                "③ 点带内按钮 → 不应触发拖动；④ 右端系统按钮仍可用；" +
                "⑤ 上面标尺的 \"0\" 不被压掉 = 客户区没被侵占",
            Height = 34,
            HorizontalAlignment = HorizontalAlignment.Left,
        });

        Content = stack;

        // —— 标题带内容 ——
        //
        // 标题带的可用宽度**不含**系统按钮区（右端那几十像素由平台预留），
        // 所以这里的内容按"从左边开始排"来设计，右侧留白由平台自己让位。
        TitleBarContent = BuildTitleBarBand(readout, clientReadout);
    }

    /// <summary>
    /// 构造标题带的内容树。
    ///
    /// <para>
    /// 布局要点：标题带的高度由平台决定（通常 30–40 逻辑像素），是个<b>很扁</b>的条。
    /// 所以这里的控件都压得矮（≤ 26），且纵向居中 —— 太高的控件会被裁。
    /// 横向只从左边排、<b>刻意不排满全宽</b>：Core 给标题带的布局宽度是整条带宽
    ///（契约里没有"右侧保留区"这个概念，见 IWindow.TitleBarContent），右端那截
    /// 是系统按钮区 —— 溢出到那里的内容在不同平台上的下场不一样
    ///（WinForms 让位正常显示、GTK3/4 被裁、WinUI/macOS 与系统按钮叠印），
    /// 所以"自觉留白"是模型 B 下标题带内容的约定，右侧留多宽由各平台宿主决定。
    /// </para>
    ///
    /// <para>
    /// <b>带内按钮是刻意放的</b>：它们是"交互控件与拖拽区共存"的验收点。
    /// 若平台把整条带都当成拖拽区（不把命中让回来），这些按钮就点不动 ——
    /// 那是个真实的实现缺陷，本窗口能一眼看出来。
    /// </para>
    /// </summary>
    IVirtualView BuildTitleBarBand(Button readout, Button clientReadout)
    {
        var band = new Grid();
        band.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        band.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        // 左：一个小色块当"应用图标"占位 —— 纯装饰，同时标出带的左边界。
        var icon = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = 4,
            Background = new SolidColorBrush(Color.FromArgb(255, 90, 160, 250)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 10, 0),
        };
        Grid.SetColumn(icon, 0);
        band.Children.Add(icon);

        // 一排带内按钮，全部从左边排。点它们应当"只点到按钮、不拖动窗口"。
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        var counter = 0;
        var counterButton = new Button
        {
            Content = "点我 +1",
            Width = 84,
            Height = 26,
        };
        // 计数显示在按钮自身上：数字在涨 = 点击确实到了控件，
        // 且没有被拖拽通路吞掉。
        counterButton.Click += (_, _) =>
        {
            counter++;
            counterButton.Content = $"点我 {counter}";
        };
        buttons.Children.Add(counterButton);

        // 这一枚回显平台回写值 —— 放在标题带里正好证明"带内内容在跑"。
        var heightButton = new Button
        {
            Content = "H=?",
            Width = 96,
            Height = 26,
        };
        buttons.Children.Add(heightButton);

        // "刷新读数"跟带内按钮并排，而不是顶到最右：最右端是系统按钮区，
        // Core 的布局不知道它有多宽（也不该知道），排过去只会被让位/裁掉/叠印。
        var refresh = new Button
        {
            Content = "刷新读数",
            Width = 92,
            Height = 26,
        };
        refresh.Click += (_, _) => RefreshReadouts(readout, clientReadout, heightButton);
        buttons.Children.Add(refresh);

        Grid.SetColumn(buttons, 1);
        band.Children.Add(buttons);

        // 标题带高度是平台**异步**回写的（装配后才测得出）。
        // 这里订阅属性变化，一旦平台报了值就刷新那几个读数。
        //
        // 用 PropertyChanged 而不是在构造末尾读一次：构造期 Handler 还没接上，
        // 读到的一定是默认值 0 —— 那时刷新只会显示假数据。
        this.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(TitleBarHeight) or nameof(ClientWidth) or nameof(ClientHeight))
                RefreshReadouts(readout, clientReadout, heightButton);
        };

        return band;
    }

    void RefreshReadouts(Button readout, Button clientReadout, Button heightButton)
    {
        readout.Content = $"TitleBarHeight = {TitleBarHeight:F0}";
        clientReadout.Content = $"Client = {ClientWidth:F0} × {ClientHeight:F0}   Window = {Width:F0} × {Height:F0}";
        heightButton.Content = $"H={TitleBarHeight:F0}";
    }
}
