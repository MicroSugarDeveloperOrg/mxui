using MicroSugar.Mxui;

using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
namespace SampleCore;

public class MainWindow : Window
{
    public MainWindow()
    {
        Title = "Mxui";
        ShowInTaskbar = true;
        Width = 1000;
        // 高度从 1120 提到 1440，是给末尾新增的 ScrollViewer 示例行腾地方（约 +314）。
        //
        // ⚠️ 下面这段老账的**前提已经过期**（2026-09-17）：框架现在有 ScrollViewer 了。
        // 但这里仍然选择加高窗口、而不是把整页塞进滚动容器 ——
        // 因为主 Grid 里有 3 个 Star(1) 行，它们靠"剩余高度"分配，
        // 一旦放进滚动容器就要按无穷约束测量，Star 的语义会塌成 0。
        // 所以滚动容器适合"内容高度确定、视口有限"的区块（见 Row 9），不适合整页布局。
        //
        //   Auto 行（0/4/5/6/7）= 48+100+44+176+160 = 528，行间距 7×12 = 84，内边距 40 → 652
        //   剩下的给 3 个 Star 行
        //   Star 行里最吃高度的是 Canvas 那格（按钮 Top=100 + 高 44 = 144），要留够才不裁。
        Height = 1440;
        WindowState = WindowState.Normal;
        Backdrop = WindowBackdropKind.Mica;
        ResizeMode = ResizeMode.CanResize;
        // 背景走的是所有视图共用的 IView.Background（Brush），不再是窗口专属属性。
        // 这里刻意用 Transparent，目的是让上面那层 Mica 材质透出来。
        // 注意：WinForms 的顶层窗口表达不了真透明（Form.BackColor 拒收 alpha < 255），
        // 该平台会降级为"不画底色"，所以这里看不到 Mica —— 详见 IView.Background 的注释。
        //Background = new SolidColorBrush(Colors.White);
        //Background = new LinearGradientBrush(
        //    new Point(0d, 0d),
        //    new Point(1d, 1d),
        //    new GradientStop(0d, Colors.Navy),
        //    new GradientStop(1d, Colors.DodgerBlue));

        Background = new SolidColorBrush(Colors.Red);

        //Backdrop = WindowBackdropKind.Transparent;

        // Grid 视觉树样例：4 行 3 列。
        // 第 1 行 Auto（按内容收缩），第 2、3 行 Star(1) 均分剩余高度。
        // 3 列都是 Star(1)，平均瓜分容器宽度，行 / 列间距各 12 px。
        var grid = new Grid
        {
            ColumnSpacing = 12,
            RowSpacing = 12,
            Padding = new Thickness(20),
            Background = new LinearGradientBrush(
            new Point(0d, 0d),
            new Point(1d, 1d),
            new GradientStop(0d, Colors.Navy),
            new GradientStop(1d, Colors.DodgerBlue))
        };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        // Row 1/2/3 是 Star 行 —— 它们靠"剩余高度"分配，所以**窗口不够高时会被算成 0**，
        // 行里那些显式设了 Height 的控件会被槽位夹成 0 高（界面塌掉、互相压住，且不报错）。
        // 给三个 Star 行标上下限，是这件事的出口（2026-09-18 新增的能力）：
        //   行 1 → 58：b4 的 Margin.Top(10) + Height(48)
        //   行 2 → 48：b6 的 Height(48)
        //   行 3 → 144：Canvas 里最高的那个按钮 Top(100) + Height(44)，样例注释早就算过这笔账
        // 代价是总高会超出视口 —— 属于"内容大于盒子"，底部会被裁；但中间这几行不再塌。
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1d)) { MinHeight = 58d });
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1d)) { MinHeight = 48d });
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1d)) { MinHeight = 144d });
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        // Row 6：图像填充示例（四种 ImageStretch 对照）
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        // Row 7：图像填充 + 圆角裁剪
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        // Row 8：ScrollViewer 示例的标题行
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        // Row 9：ScrollViewer 示例本体（纵向 / 横向 / 控制列）
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int c = 0; c < 3; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        // Row 0 三个按钮各占一列；Row 1 的 (1,0)+(1,1) 用 ColumnSpan=2 跨两列；
        // Row 2 的 b6 用 ColumnSpan=3 横跨整行。
        //
        // 6 个按钮都显式设了 100×48。按"显式尺寸 > Stretch 填满 > 按期望值"的优先级，
        // 显式尺寸压过默认的 Stretch，所以它们保持 100×48 —— 再靠对齐属性决定在单元格里
        // 往哪边站：b3 靠右、b5 居中、b6 在横跨整行的槽位里居中，其余沿用默认（左）。
        var b1 = new Button { Content = "(0,0)", 
                              HorizontalAlignment = HorizontalAlignment.Stretch, 
                              VerticalAlignment = VerticalAlignment.Stretch
                            };

        var b2 = new Button { Content = "(0,1)", Width = 100, Height = 48 };
        var b3 = new Button { Content = "(0,2) → span 1", Width = 100, Height = 48,
                              HorizontalAlignment = HorizontalAlignment.Right ,
        VerticalAlignment = VerticalAlignment.Center};
        var b4 = new Button { Content = "(1,0)+(1,1)", Width = 100, Height = 48, Margin = new Thickness(20,10,0,0) };
        var b5 = new Button { Content = "(1,2)", Width = 100, Height = 48,
                              HorizontalAlignment = HorizontalAlignment.Center };
        var b6 = new Button { Content = "(2,0)+(2,1)+(2,2)", Width = 100, Height = 48,
                              HorizontalAlignment = HorizontalAlignment.Center ,
            VerticalAlignment = VerticalAlignment.Center
        };

        var b1x = new Button { Content = "(0,x)",  Width = 100, Height = 30 };
        Grid.SetRow(b1, 0); Grid.SetColumn(b1, 0);
        Grid.SetRow(b2, 0); Grid.SetColumn(b2, 1);
        Grid.SetRow(b3, 0); Grid.SetColumn(b3, 2);
        Grid.SetRow(b4, 1); Grid.SetColumn(b4, 0); Grid.SetColumnSpan(b4, 2);
        Grid.SetRow(b5, 1); Grid.SetColumn(b5, 2);
        Grid.SetRow(b6, 2); Grid.SetColumn(b6, 0); Grid.SetColumnSpan(b6, 3);
        Grid.SetRow(b1x, 0); Grid.SetColumn(b1x, 0);

        grid.Children.Add(b1);
        grid.Children.Add(b2); 
        grid.Children.Add(b3);
        grid.Children.Add(b4);
        grid.Children.Add(b5);
        grid.Children.Add(b6);
        grid.Children.Add(b1x);

        // Canvas 视觉树样例：放在第 4 行、横跨 3 列。
        //
        // Canvas 自身不设 Width/Height —— 它的 DesiredSize 恒为 0（与 WPF 一致，
        // 尺寸不由子视图决定）。放进 Grid 的 Star 格子里，格子的槽位是整格，
        // 而 Canvas 默认 Stretch，于是被拉满整格 —— 这正是它拿到尺寸的方式。
        //
        // 里面 4 个按钮各自用 Canvas.SetLeft / SetTop 定位，互不影响：
        // 左上角 (0,0) 一个、右上角靠一个、居中一个，还有一个故意和第一个重叠
        // （坐标都是相对画布内容区左上角的绝对坐标）。
        var canvas = new Canvas();
        Grid.SetRow(canvas, 3); Grid.SetColumn(canvas, 0); Grid.SetColumnSpan(canvas, 3);

        var c1 = new Button { Content = "Left=0, Top=0", Width = 140, Height = 44 };
        Canvas.SetLeft(c1, 0); Canvas.SetTop(c1, 0);

        var c2 = new Button { Content = "Left=300, Top=40", Width = 160, Height = 44 };
        Canvas.SetLeft(c2, 300); Canvas.SetTop(c2, 40);

        var c3 = new Button { Content = "居中偏下", Width = 120, Height = 44 };
        Canvas.SetLeft(c3, 120); Canvas.SetTop(c3, 100);

        // c4 与 c1 坐标重叠，用来确认"后加的盖在上面"。
        var c4 = new Button { Content = "叠加在 c1 上", Width = 140, Height = 44 };
        Canvas.SetLeft(c4, 40); Canvas.SetTop(c4, 22);

        canvas.Children.Add(c1);
        canvas.Children.Add(c2);
        canvas.Children.Add(c3);
        canvas.Children.Add(c4);

        grid.Children.Add(canvas);

        // 渐变背景示例 —— 与窗口那句一样，走的是所有视图共用的 IView.Background。
        // 起止点用<b>相对坐标</b>：(0,0) 是左上、(1,1) 是右下，所以这里是一条左上到右下的对角渐变。
        // 偏移量同理是相对的：0 = 轴的起点、1 = 轴的终点，与元素的实际像素尺寸无关。
        //
        // 平台支持情况（2026-09）：八个平台的<b>容器</b>都已实现线性渐变，都能直接看到效果 ——
        // WinUI / iOS / macOS 走原生渐变（零换算），GTK3 / GTK4 / Wasm 走 CSS linear-gradient，
        // WinForms 走 GDI+（Paint 自绘），Android 走 LinearGradient shader。
        // 还没做的只剩<b>窗口</b>级渐变（除 WinUI/Wasm 外仍是纯色降级），
        // 卡在"窗口填充 vs 窗口材质（Backdrop）谁优先"这条边界上。
        // 详见 IView.Background 与各平台 PanelHandler 的注释。
        //grid.Background = new LinearGradientBrush(
        //    new Point(0d, 0d),
        //    new Point(1d, 1d),
        //    new GradientStop(0d, Colors.Navy),
        //    new GradientStop(1d, Colors.DodgerBlue));
        var center = new Point(0.25d, 0.75d);
        Border border = new()
        {
            Width = 100,
            Height = 100,
            BorderThickness = 1,
            BorderBrush = new SolidColorBrush(Colors.Blue),
            Background = new RadialGradientBrush(center, 0.3d, 0.4d, new GradientStop(0d, Colors.Red), new GradientStop(1d, Colors.Blue)),
            CornerRadius = 20,
        };
        Grid.SetRow(border, 4); Grid.SetColumn(border, 0); Grid.SetColumnSpan(border, 3);
        grid.Children.Add(border);

        // Row 5：Button 的交互能力演示 —— Click 事件 / IsEnabled / Command。
        //
        // 这一行是<b>框架语义</b>的验证位，不是外观演示：三者都只在"平台 → 虚拟视图"
        // 的上报链路上才看得见效果，所以必须能点。之前样例里 12 个按钮没有一个是
        // 可交互的（都没订阅 Click），于是按钮相关的整条实现都跑不到。
        //
        // 三个按钮的分工：
        //   cmd1：纯 Click 事件 —— 点一次计数 +1，并把 ClickEventArgs 的内容显示出来，
        //         验证"原生点击 → OnClick(e) → 事件(e)"这条链路上参数<b>没被丢</b>。
        //   cmd2：叠加 IsEnabled —— 点它把 cmd1 置灰，验证禁用态真被平台落地
        //         （禁用后 cmd1 视觉变灰、且不再触发事件）。
        //   cmd3：Command + CommandParameter + CanExecute —— 计数到 3 就自己灰掉，
        //         验证"命令可执行性驱动启用态"，以及 cmd1 的恢复开关。
        var clickCount = 0;

        var cmd1 = new Button { Content = "点击 +1（Click 事件）", Width = 220, Height = 44 };
        cmd1.Click += (_, e) =>
        {
            clickCount++;
            // 把事件参数摊开显示 —— 这正是本示例要让人看见的东西。
            // 注意各平台填得出的字段不同（见 ClickEventArgs）：
            // IsKeyboardOriginated 只有能区分键盘等价触发的平台才为 true，
            // NativeEvent 则一律是"该平台给的那一份"，类型因平台而异。
            var kind = e.IsKeyboardOriginated ? "键盘" : "指针";
            var stamp = e.Timestamp is { } t ? $"{t:F0}ms" : "无时间戳";
            var native = e.NativeEvent is { } n ? n.GetType().Name : "无原生数据";
            cmd1.Content = $"#{clickCount} {kind}/{stamp}/{native}";
        };

        var cmd2 = new Button { Content = "禁用/启用上面那个", Width = 220, Height = 44 };
        cmd2.Click += (_, _) => cmd1.IsEnabled = !cmd1.IsEnabled;

        // 命令：点满 3 次就不可执行 —— CanExecute 返回 false 时按钮自动灰掉。
        // 先声明后赋值：execute 回调里要写 cmd3 的 Content，而 cmd3 又要拿这个命令
        // 去做构造参数，是个循环引用，只能靠"先占位、构造完再回填"解开。
        Button? cmd3 = null;
        var cmd3Command = new Command(
            execute: () => { if (cmd3 is not null) cmd3.Content = $"命令已执行 {++clickCount} 次"; },
            canExecute: () => clickCount < 3);
        cmd3 = new Button { Content = "命令（点满 3 次自动禁用）", Width = 220, Height = 44, Command = cmd3Command };

        Grid.SetRow(cmd1, 5); Grid.SetColumn(cmd1, 0);
        Grid.SetRow(cmd2, 5); Grid.SetColumn(cmd2, 1);
        Grid.SetRow(cmd3, 5); Grid.SetColumn(cmd3, 2);
        grid.Children.Add(cmd1);
        grid.Children.Add(cmd2);
        grid.Children.Add(cmd3);

        // 计数变了要主动喊一声 —— Command 的 CanExecute 是拉取式的，
        // 框架不会猜你的业务状态什么时候变（这正是 ICommand 的既有契约，
        // 与 WPF 一致：业务侧负责在状态变化时 RaiseCanExecuteChanged）。
        cmd1.Click += (_, _) => cmd3Command.RaiseCanExecuteChanged();

        // —— 图像填充示例（ImageBrush）——
        //
        // 四种 ImageStretch 并排对照。为什么是"并排"而不是做成一个能切换的开关：
        // 四者的差别全在"图缩到多大、摆在盒子的哪儿"，静态并排一眼就能比出来；
        // 交互切换反而要来回点，且记不住上一档长什么样。
        //
        // 载体用 Border 不是随手挑的：贴图走的是所有视图共用的 IView.Background
        //（与纯色、渐变同一条路），任何容器都能贴。选 Border 是为了顺带画出一圈细边框 ——
        // 那圈框就是"盒子的边界"。没有它，None / Uniform 的留白会被误读成"盒子本来就小"，
        // 而看不出是"图没铺满盒子"。
        //
        // 平台支持情况（2026-09 收口）：八个平台的<b>容器与窗口</b>都已落地 ——
        // GTK3 / GTK4 / Wasm / WinUI、WinForms / iOS / macOS、Android。
        //
        // 但来源形态在阶段四已收口 —— 三种形态八家全支持：
        //   Path         → 八家全支持；
        //   Bytes/Stream → WinForms / iOS / macOS / Android 直接吃内存字节；
        //                  GTK3 / GTK4 / WinUI 落临时文件后当普通路径用
        //                 （GTK3 的 CSS 接受 data: 却渲染零像素，只能落文件；
        //                   而两版 GTK 要给出同一段声明串，所以 GTK4 也一起落文件）；
        //                  Wasm 内联 data: URI（浏览器里没有文件系统）。
        //
        // 本示例 Row 6 用 Path（最省事、八个平台一个写法），Row 7 用内存字节 ——
        // 后者是"内存态来源"的验收载体，见下方 roundedImage 处的说明。
        var imageRow = new Grid { ColumnSpacing = 12, RowSpacing = 8 };
        for (int c = 0; c < 4; c++)
            imageRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        imageRow.RowDefinitions.Add(new RowDefinition(GridLength.Auto));   // 图
        imageRow.RowDefinitions.Add(new RowDefinition(GridLength.Auto));   // 说明

        // 同一张图、同一个尺寸的盒子 —— 唯一的变量只有 Stretch，这正是要对照的东西。
        var demoImage = SampleAssets.Image("image-demo.png");

        // 同一张图的内存态版本（嵌入资源 → 字节）。Row 7 用它，作为"内存态来源"的验收载体：
        // Row 6 的四个格子与它同图同尺寸，于是"内存态画不出来"会立刻表现为"这一格空着"。
        var demoImageBytes = SampleAssets.ImageBytes("image-demo.png");

        var stretchModes = new[]
        {
            ImageStretch.None,
            ImageStretch.Fill,
            ImageStretch.Uniform,
            ImageStretch.UniformToFill,
        };
        // 说明文字暂时只能借 Button 当标签用：框架还没有文字元素
        //（Core/Controls 下只有 Border / Button / Canvas / Grid / Panel / Stack / TrayIcon / Window）。
        // 这几个按钮不订阅 Click，是纯粹的"能显示一段字符串的控件"。
        // 等文字元素落地后，这里应当换成真正的标签。
        var stretchCaptions = new[]
        {
            "None 原尺寸",
            "Fill 拉伸变形",
            "Uniform 有留白",
            "UniformToFill 会裁切",
        };

        for (int i = 0; i < stretchModes.Length; i++)
        {
            var tile = new Border
            {
                Width = 200,
                Height = 140,
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = new ImageBrush(demoImage, stretchModes[i]),
                // 边框只用来标出"盒子在哪"，1px 足够。
                BorderThickness = 1,
                BorderBrush = new SolidColorBrush(Colors.LightGray),
            };
            Grid.SetRow(tile, 0); Grid.SetColumn(tile, i);
            imageRow.Children.Add(tile);

            var caption = new Button
            {
                Content = stretchCaptions[i],
                Width = 200,
                Height = 28,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            Grid.SetRow(caption, 1); Grid.SetColumn(caption, i);
            imageRow.Children.Add(caption);
        }

        Grid.SetRow(imageRow, 6); Grid.SetColumn(imageRow, 0); Grid.SetColumnSpan(imageRow, 3);
        grid.Children.Add(imageRow);

        // 贴图 + 圆角：验证"圆角裁剪"与"贴图填充"是两种正交的能力 ——
        // 形状裁剪由 IBorder.CornerRadius 承担，与背景是什么形态无关。
        //
        // 这里特意用 UniformToFill 而不是 Uniform：前者必然铺满整块，
        // 于是"四个角被切掉"不会被留白掩盖；换成 Uniform，四角本来就是空的，看不出裁剪有没有生效。
        //
        // ⚠️ 这一格的来源刻意是**内存字节**（Row 6 是 Path）：它是"内存态来源"在八个平台上的验收载体。
        // 四条"URI 型"平台为此各走一条通路（GTK3 / GTK4 / WinUI 落临时文件、Wasm 内联 data: URI，
        // 见各桥注释与共享项目的 ImageBytes）。这一格空着 = 该平台的内存态通路有问题，
        // 而 Path 形态仍不受影响（Row 6 照常出图）—— 两个来源形态在同一屏里互为对照。
        var roundedImage = new Border
        {
            Width = 400,
            Height = 160,
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = new ImageBrush(demoImageBytes, ImageStretch.UniformToFill),
            CornerRadius = 24,
            BorderThickness = 2,
            BorderBrush = new SolidColorBrush(Colors.Silver),
        };
        Grid.SetRow(roundedImage, 7); Grid.SetColumn(roundedImage, 0); Grid.SetColumnSpan(roundedImage, 2);
        grid.Children.Add(roundedImage);

        var roundedCaption = new Button
        {
            Content = "Bytes 来源 + UniformToFill + 圆角 24",
            Width = 300,
            Height = 28,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        Grid.SetRow(roundedCaption, 7); Grid.SetColumn(roundedCaption, 2);
        grid.Children.Add(roundedCaption);

        // —— ScrollViewer 示例（Row 8 标题 + Row 9 本体）——
        //
        // 这是框架里第一个"内容可以比视口大"的容器。本示例要让人一次看全三件事：
        //   ① 内容超出视口的那部分**看不见** —— 视图级裁剪真的生效（这是路线 A 白拿的能力，
        //      八个桥自己都没实现过裁剪）；
        //   ② 滚轮 / 拖动 / 触摸能把它滚出来 —— 平移由**平台原生滚动容器**负责，
        //      Core 只下发一次偏移，不重跑整棵子树；
        //   ③ 程序化滚动与偏移回读走同一条链 —— ScrollTo → 平台 → ScrollOffsetChanged → 这里显示。
        //
        // **两个 ScrollViewer 并排是刻意的，不是凑数**：纵向与横向在 Android 上是
        // **两个不同的原生控件**（ScrollView 只管纵向、HorizontalScrollView 只管横向，必须嵌套），
        // 只做一个方向就验不到那三层结构（详见 Android ScrollViewerHandler 的注释）。
        //
        // ⚠️ 外框用 Border 包一层，而不是直接给 ScrollViewer 设 Background / BorderThickness：
        // 本轮 ScrollViewerHandler **没有**实现 IBackgroundSetter / IBorderSetter
        //（与 PanelHandler 不同），设上去会被静默忽略。这是有意的范围控制，不是漏接。
        var scrollCaption = new Button
        {
            Content = "ScrollViewer：内容 824 > 视口 260，能滚，且超出的部分被裁掉",
            Height = 28,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        Grid.SetRow(scrollCaption, 8); Grid.SetColumn(scrollCaption, 0); Grid.SetColumnSpan(scrollCaption, 3);
        grid.Children.Add(scrollCaption);

        // 纵向内容：16 行 × 44 + 15 × 8 间距 = 824，视口 260 → 可滚范围 [0, 564]。
        // 每行标出自己的 Top，滚到哪儿一眼能对上（比"第几行"更能说明偏移的含义）。
        var vStack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8 };
        for (int i = 0; i < 16; i++)
        {
            vStack.Children.Add(new Button
            {
                Content = $"行 {i + 1:00}  Top={i * 52}",
                Width = 260,
                Height = 44,
                HorizontalAlignment = HorizontalAlignment.Left,
            });
        }

        var verticalScroll = new ScrollViewer
        {
            Width = 300,
            Height = 260,
            // 关掉横向：本例只验纵向。注意"关掉"在 iOS / macOS 上靠
            // "把该方向的内容尺寸压到视口"实现 —— 那儿没有分方向的滚动开关。
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        verticalScroll.Children.Add(vStack);

        // 横向内容：8 列 × 160 + 7 × 8 = 1336，视口 300 → 可滚范围 [0, 1036]。
        var hStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        for (int i = 0; i < 8; i++)
        {
            hStack.Children.Add(new Button
            {
                Content = $"列 {i + 1}",
                Width = 160,
                Height = 100,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        var horizontalScroll = new ScrollViewer
        {
            Width = 300,
            Height = 260,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        horizontalScroll.Children.Add(hStack);

        // 控制列：三个跳转 + 一个滚动条档位循环 + 一个只读回显。
        //
        // 回显按钮**刻意放在滚动容器外面**：它要显示当前偏移，若放进内容里，
        // 每次改文字都会改变自己的 DesiredSize → 触发重测 → 内容尺寸变 → 又重测。
        // 初始文案里的"上限 0"不是 bug：Extent / Viewport 要等第一次测量才有值，
        // 而回显只在平台上报偏移时刷新 —— 滚一次它就会变成真实上限（564）。
        var offsetReadout = new Button
        {
            Content = "V=0 / 上限 0",
            Width = 260,
            Height = 36,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        void UpdateReadout()
        {
            double max = Math.Max(0d, verticalScroll.ExtentHeight - verticalScroll.ViewportHeight);
            offsetReadout.Content = $"V={verticalScroll.VerticalOffset:F0} / 上限 {max:F0}";
        }

        // 平台滚动 → Core 回灌 → 这里显示。这条链能跑通，说明"平台是偏移的唯一真相源"
        // 这条契约成立：桥上报的是平台 clamp 之后的值，Core 原样接受、不再夹第二次。
        verticalScroll.ScrollOffsetChanged += (_, _) => UpdateReadout();

        var controlStack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8 };

        // 三个跳转按钮都走 ScrollTo（而不是直接给 VerticalOffset 赋值）：
        // 只有 ScrollTo 做钳制，直接赋值不钳。
        // "滚到底"故意写一个大到离谱的数 —— 钳到 564 就是可滚上限的**实测值**，
        // 与回显里的"上限"应当是同一个数（两个数字对不上说明 Extent 通道出了问题）。
        foreach (var (text, target) in new[]
                 {
                     ("滚到顶 ScrollTo(0)", 0d),
                     ("滚到 400", 400d),
                     ("滚到底 ScrollTo(99999)", 99999d),
                 })
        {
            var jump = new Button
            {
                Content = text,
                Width = 260,
                Height = 40,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            jump.Click += (_, _) => verticalScroll.ScrollTo(0d, target);
            controlStack.Children.Add(jump);
        }

        // 滚动条档位循环：Auto → Hidden → Visible → Disabled。
        //
        // 只有 WinUI / GTK3 / GTK4 / Wasm 原生认四档；WinForms / Android / iOS / macOS
        // 只有布尔，Hidden 与 Visible 一律降级为 Auto（WinForms 那条是实测：
        // 设 HorizontalScroll.Visible = false 之后回读仍是 True）。
        // 切到 Disabled 之后再点"滚到底"应当**纹丝不动** —— 那一半语义
        //（连程序化滚动也不行）Wasm 平台做不到，是由 Core 在 ScrollTo 里拦的。
        var barModes = new[]
        {
            ScrollBarVisibility.Auto,
            ScrollBarVisibility.Hidden,
            ScrollBarVisibility.Visible,
            ScrollBarVisibility.Disabled,
        };
        int barModeIndex = 0;
        var barModeButton = new Button
        {
            Content = "纵向滚动条：Auto",
            Width = 260,
            Height = 40,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        barModeButton.Click += (_, _) =>
        {
            barModeIndex = (barModeIndex + 1) % barModes.Length;
            verticalScroll.VerticalScrollBarVisibility = barModes[barModeIndex];
            barModeButton.Content = $"纵向滚动条：{barModes[barModeIndex]}";
        };
        controlStack.Children.Add(barModeButton);

        // 三个格子并排：纵向 / 横向 / 控制列。
        var scrollRow = new Grid { ColumnSpacing = 12 };
        for (int c = 0; c < 3; c++)
            scrollRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        Border Frame() => new()
        {
            Width = 302,
            Height = 262,
            HorizontalAlignment = HorizontalAlignment.Center,
            BorderThickness = 1,
            BorderBrush = new SolidColorBrush(Colors.Silver),
            // 纯黑底：让"视口边界"和"被裁掉的部分"一眼分得清。
            Background = new SolidColorBrush(Colors.Black),
        };

        var vFrame = Frame();
        vFrame.Children.Add(verticalScroll);
        Grid.SetColumn(vFrame, 0);
        scrollRow.Children.Add(vFrame);

        var hFrame = Frame();
        hFrame.Children.Add(horizontalScroll);
        Grid.SetColumn(hFrame, 1);
        scrollRow.Children.Add(hFrame);

        var controlColumn = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8 };
        controlColumn.Children.Add(offsetReadout);
        controlColumn.Children.Add(controlStack);
        Grid.SetColumn(controlColumn, 2);
        scrollRow.Children.Add(controlColumn);

        Grid.SetRow(scrollRow, 9); Grid.SetColumn(scrollRow, 0); Grid.SetColumnSpan(scrollRow, 3);
        grid.Children.Add(scrollRow);

        Content = grid;

        // —— TextBlock（native 静态文本）的实机验证 ——
        //
        // 单独开一个窗口（TextBlockWindow）：与 TitleBarWindow 同一条理由 ——
        // MainWindow 是"内容布局能力"的全景样例，行数与宽度都已吃紧；
        // 把一个控件的专项验证隔离进自己的窗口，坏了只坏一个窗口，对照也干净。
        // 多窗口只在桌面平台开（Android / Wasm / iOS 只有一个主窗口）。
        // 单窗口平台上附属窗口会占用主窗口，所以问框架，不猜操作系统（HarmonyOS 上 IsLinux() 也为 true）。
        var multiWindow = MxuiApplication.SharedApplication?.Windows.IsMultiWindowSupported == true;
        if (multiWindow)
        {
            var textBlockDemo = new TextBlockWindow { Owner = this };
            textBlockDemo.Show();

            // TextBox（native 文本输入）：双向数据流（程序化下发 + 输入回灌）的专项验证，
            // 同样隔离进自己的窗口。
            var textBoxDemo = new TextBoxWindow { Owner = this };
            textBoxDemo.Show();

            // Image（native 图片）：解码尺寸 + 四种 Stretch 的专项验证，同样独立成窗。
            var imageDemo = new ImageWindow { Owner = this };
            imageDemo.Show();

            // NativeViewHost（① 同进程原生视图托管）：各平台子类经静态工厂注入，
            // 未注入的平台显示说明文字（不阻断其它窗口）。
            var nativeViewHostDemo = new NativeViewHostWindow { Owner = this };
            nativeViewHostDemo.Show();
        }

        // —— 桌面挂件骨架 ①：点击穿透的实机对照 ——
        //
        // 并排开两个外观完全一样的挂件，唯一差别是 IsInputTransparent：
        //   红色（左，false）：鼠标落在挂件上，点击被它吃掉，下面的窗口毫无反应。
        //   蓝色（右，true） ：鼠标"穿过"挂件直接落到下面的窗口，能正常点到按钮。
        //
        // 之所以用"并列对照"而不是一个开关按钮：Button 目前还没有 Click 事件，
        // 而穿透一旦打开窗口内的控件就点不到了，开关按钮必须放在别的窗口上 ——
        // 那要引入窗口间通信，对验证这一件事来说成本过高。
        // 并列对照零依赖、零交互，一轮运行就能看出差别。
        // 挂件只在桌面平台做多窗口演示：Android / Wasm / iOS 各只有一个主窗口，
        // 没有"多窗口叠放 + 穿透到下层窗口"的语义，强开挂件会破坏主窗口
        // （Android 上会覆盖 Activity 内容导致主窗体绘制残留；Wasm 上会给整页 body
        // 写 pointer-events:none 让主窗口按钮全点不到）。
        WidgetWindow? widgetClickable = null;
        WidgetWindow? widgetGhost = null;
        ShapeWidgetWindow? shapeBubble = null;
        if (multiWindow)
        {
            // ⚠️ Owner 必须在 Show() **之前**设好：Show() 是登记进册的那一刻，
            // 而"谁拥有谁"这个关系是登记册在收尾时读的 —— 先立关系、再上屏，
            // 顺序上不会出现"窗口已经露了面但归属还没建立"的空档。
            widgetClickable = new WidgetWindow("挂件·可点击", Colors.Red, inputTransparent: false, x: 60, y: 140)
            {
                Owner = this,
            };
            widgetGhost = new WidgetWindow("挂件·穿透", new ImageBrush(demoImage), inputTransparent: true, x: 340, y: 140)
            {
                Owner = this,
            };
            // 自由形状（IWindow.Shape，Region 档位）：气泡轮廓，Shape 压过圆角、
            // 穿透正交 —— 三个挂件并排正好把形状能力的组合矩阵摆全。
            shapeBubble = new ShapeWidgetWindow("挂件·气泡形状", Colors.DodgerBlue, inputTransparent: false, x: 620, y: 140)
            {
                Owner = this,
            };
            widgetClickable.Show();
            widgetGhost.Show();
            shapeBubble.Show();
        }

        // —— 自定义标题栏（模型 B）的实机验证 ——
        //
        // 单独开一个窗口，而不是把主窗口改成自定义标题栏。两条理由：
        //   ① 一改就改变整个窗口的装饰形态，主窗口是"内容布局能力"的全景样例，
        //      两者不该耦合；
        //   ② 对照更直观 —— 主窗口保持**系统**标题栏，本窗口是**自定义**的，
        //      两个窗口并排，一眼就能比出差别。
        //
        // 同挂件一样只在桌面平台开：自定义标题栏是"窗口装饰"能力，
        // 移动端 / Wasm 没有这个概念（IsTitleBarCustomSupported 返回 false）。
        TitleBarWindow? titleBarDemo = null;
        if (multiWindow)
        {
            titleBarDemo = new TitleBarWindow { Owner = this };
            titleBarDemo.Show();

            // 把查询结果打出来 —— 这是"能力查询先于设置"这条契约的调用范例。
            // 注意查询必须等窗口装配到平台之后：构造期 Handler 还没接上，会返回 false。
            System.Diagnostics.Debug.WriteLine(
                $"[TitleBar] 本平台支持自定义标题栏: {titleBarDemo.IsTitleBarCustomSupported()}");
        }

        // —— 浮层（Popup）的实机验证 ——
        //
        // 同样单独开一个窗口：浮层要贴着锚点摆，主窗口里 10 行内容挤在一起
        // 看不出方向对不对；单独一个窗口能把六个档位并排摆开对照。
        //
        // 注意浮层在移动端同样是个有效概念，这里只看能不能开第二个窗口
        // （Android 的 PopupWindow / iOS 的 UIPopover 都是），
        // 与"挂件""自定义标题栏"那种"移动端根本没有这个东西"的降级不是一回事。
        // 目前桥接层只铺到了 WinUI / GTK3 / GTK4，其余平台点按钮会静默无效果 ——
        // 窗口里的"本平台支持浮层"读数会如实报出 false，这就是预期的降级表现。
        // 单窗口平台上把 MxuiApp.Page 改为 SamplePage.Popup 单独查看这一页。
        if (multiWindow)
        {
            PopupWindow? popupDemo = new PopupWindow { Owner = this };
            popupDemo.Show();

            // 能力查询必须在 Show() 之后：装配到平台之前 Handler 还没接上，
            // 那时查到的 false 是"没接上"而不是"不支持"（见 PopupWindow.RefreshSupportReadout）。
            popupDemo.RefreshSupportReadout();
        }

        // —— 孤儿窗口是怎么消失的（本次新增能力的展示点）——
        //
        // 上面三个窗口都声明了 Owner = this，所以主窗口一关，它们会**自动**跟着关，
        // 这里不需要任何收尾代码。
        //
        // 在这套机制出现之前，同一件事只能手写成：
        //
        //     Closed += (_, _) =>
        //     {
        //         widgetClickable?.Close();
        //         widgetGhost?.Close();
        //         titleBarDemo?.Close();
        //     };
        //
        // 那个写法有两个结构性缺陷，正是新机制要消灭的：
        //   ① **每开一个附属窗口就要记得补一行**。这三个窗口都是条件创建的
        //      （只在桌面平台开），漏掉任何一个，用户关掉主窗口后就会剩下一个
        //      既没有任务栏入口、又没有父窗口的幽灵窗口 —— 只能靠任务管理器结束进程。
        //   ② **顺序不可控**。手写 Close() 是"主窗口已经关掉之后才去关子窗口"，
        //      子窗口的 Closing 拿到的时机很尴尬；而登记册是**先让子窗口各自走完
        //      Closing**（有取消的机会），再收尾，语义更完整。
        //
        // 现在这行代码没有了 —— 归属是一句声明（Owner = this），
        // 而不是一段需要跟窗口数量同步维护的收尾逻辑。
    }
}
