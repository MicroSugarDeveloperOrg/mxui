using System;

using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace SampleCore;

/// <summary>
/// ScrollViewer 专用示例窗 —— <b>按移动端特性设计</b>。
///
/// <para>
/// <b>为什么另起一个窗口，而不是往 <see cref="MainWindow"/> 里再加一行</b>：
/// 综合示例是<b>桌面版式</b>（3 列 Star 平分 + 一堆显式 100~300 宽的按钮），整页宽约 950 逻辑像素；
/// 而手机的<b>逻辑</b>客户区只有 360~411（Android 420dpi 实测 <b>411×627</b>，见平台备忘），
/// 那种版式在手机上必然溢出、被裁、够不着。滚动容器又是唯一一类"内容可以比视口大"的控件 ——
/// 它最需要在一个<b>宽度可控</b>的版式里被检验。于是这里按移动端规矩另起一页：
/// <b>单列、窄页宽、纵向是唯一主轴</b>。
/// </para>
///
/// <para>
/// <b>移动端设计的三条硬约束</b>（本示例全部据此展开，都是框架现状推出来的）：
/// <list type="number">
/// <item><b>页宽取 360 逻辑像素</b>：常见 Android 手机 360dp、iPhone SE 375、420dpi 实测 411 ——
/// 取最窄的 360 当设计宽度，任何手机都放得下。根 <see cref="Grid"/> 里那层
/// <see cref="Border"/> 就是这个"手机壳"。</item>
/// <item><b>永远不出现"比视口宽"的页面</b>：太宽的内容一律塞进<b>横向</b>滚动容器（见 ②③），
/// 页面本身宽高恒定、只往上长。这是移动端与桌面最本质的版式差别。</item>
/// <item><b>撑满列宽用 Grid 的行，不用 <see cref="StackPanel"/></b>。⚠️ <see cref="StackPanel"/> 的
/// <c>ArrangeOverride</c> 把"子视图的 <c>DesiredSize</c>"当槽位传下去，而框架里叶子控件的
/// <b>自然尺寸是 0</b>（<c>.View.cs</c> 的 TODO「等做到文本阶段再补 GetNaturalSize」）⇒
/// <b>Stack 的子控件不给显式 <c>Width</c> 就会塌成 0 宽、完全看不见</b>。
/// 而 <see cref="Grid"/> 给子视图的槽位是"整个单元格"，默认 <c>Stretch</c> 就撑满 —— 单列页要的正是这个。
/// </item>
/// </list>
/// </para>
///
/// <para>
/// <b>⚠️ 本页整页就是一个 <see cref="ScrollViewer"/></b>（整页纵向滚动，移动端最基本的形态）。
/// 这条选择反过来约束了里面每个控件的写法：<see cref="ScrollViewer"/> 用 <b>∞ 约束</b>量子视图
///（"内容尺寸必须与视口无关"是它的题中之意），于是它里面的 <see cref="Grid"/> <b>不给显式 <c>Width</c>，
/// Star 列就会退化</b>成"子的自然尺寸" = 0（<c>Grid.cs</c> 的 starAsAuto 分支）。
/// 所以本文件里所有"滚动内容的 Grid"都**显式写了宽度** —— 那不是啰嗦，是必需的。
/// 同理，<b>里面的滚动容器必须显式给 <c>Height</c></b>：放进 Auto 行时无显式高度会算出 ∞，
/// 而 <c>Grid.Safe(∞)</c> 把它收敛成 0。
/// </para>
///
/// <para>
/// <b>滚动容器的底色</b>：<c>ScrollViewer.Background</c> <b>现在可用</b> —— 画在<b>外层视口</b>上
/// （对齐 WPF：滚动时背景不跟着内容动）。这里有个容易踩的点：能力接口是按 <b>handler 类型</b>判的
/// （不是按控件继承），所以 <c>ScrollViewer : Panel</c> 并不会自动拿到 <c>Panel</c> 的背景能力，
/// 必须由 <c>ScrollViewerHandler</c> 自己声明 <see cref="IBackgroundSetter"/> 才生效 ——
/// 早先八个桥都没声明，于是 <c>Background</c> 被一致静默忽略。
/// <b>现在八个桥都已声明</b>（Android 已像素级实测；其余七个桥支持形态与 <c>Panel</c> 一致，
/// 但只有"编过"的证据 —— iOS / macOS 的渐变方向尤其待设备复验）。
/// 本示例用 <b>② 那条横向条</b>验收：给了它一块 <c>Teal</c> 底色，
/// 横滑时应看到<b>底色不动、卡片在动</b>。
/// </para>
///
/// <para>
/// <b>本示例要一次让人看全四件事</b>：
/// <list type="bullet">
/// <item><b>① 纵向滚动</b>：内容 616 &gt; 视口 220，超出的部分被裁掉、能滚出来；</item>
/// <item><b>程序化滚动 / 偏移回读</b>：<c>ScrollTo</c> → 平台 → <c>ScrollOffsetChanged</c> → 回显，
/// 以及滚动条四档（含 <c>Disabled</c> 连程序化滚动也拦）；</item>
/// <item><b>② 横向滚动</b>：内容 1016 &gt; 视口 334 —— "太宽的内容靠横滚，而不是把页面撑宽"；</item>
/// <item><b>③ 嵌套</b>：纵向页里套横向轮播，这是移动端最常见的滚动组合，
/// 也是 <b>Android 唯一走三层原生控件</b>的路径（<c>ScrollView</c> 只纵、<c>HorizontalScrollView</c> 只横，必须嵌套）。</item>
/// </list>
/// </para>
/// </summary>
internal class ScrollViewerMainWindow : Window
{
    // —— 版式常量：全部由"移动端最窄常见宽度"推出，见类注释 ——

    /// <summary>"手机壳"外框宽 = 设计下限的 360 逻辑像素。</summary>
    const double PhoneWidth = 360d;

    /// <summary>手机壳描边厚度（参与布局：<see cref="Border"/> 会把厚度从内容区扣掉）。</summary>
    const double FrameThickness = 1d;

    /// <summary>滚动容器的视口宽 = 手机壳内侧。也是页内容 Grid 的宽 —— 两者必须相等，否则会出现横向可滚量。</summary>
    const double PageWidth = PhoneWidth - FrameThickness * 2d;

    /// <summary>页内左右留白。</summary>
    const double PagePadding = 12d;

    /// <summary>单列内容宽 —— 页内所有"撑满一列"的控件实际拿到的槽宽。</summary>
    const double ColumnWidth = PageWidth - PagePadding * 2d;

    /// <summary>列表行高。移动端触摸目标的经验下限是 44，别往下调。</summary>
    const double RowHeight = 44d;

    /// <summary>行间距。</summary>
    const double RowSpacing = 8d;

    /// <summary>① 纵向示例的行数。内容高 = 12×44 + 11×8 = 616。</summary>
    const int RowCount = 12;

    /// <summary>① 的视口高（显式给：放进 Auto 行时不给会算出 ∞，见类注释）。</summary>
    const double VerticalViewportHeight = 220d;

    /// <summary>② 横向卡片的边长。</summary>
    const double TileWidth = 120d;

    /// <summary>卡片间距。</summary>
    const double TileSpacing = 8d;

    /// <summary>② 的卡片数。内容宽 = 8×120 + 7×8 = 1016。</summary>
    const int TileCount = 8;

    /// <summary>③ 内层轮播的卡片数。内容宽 = 5×120 + 4×8 = 632。</summary>
    const int CarouselCount = 5;

    /// <summary>③ 内层横滚的视口高。</summary>
    const double CarouselHeight = 110d;

    /// <summary>③ 外层纵滚的视口高。内容高 = 110 + 4×56 + 4×8 = 366。</summary>
    const double NestedViewportHeight = 240d;

    public ScrollViewerMainWindow()
    {
        Title = "Mxui ScrollViewer";
        ShowInTaskbar = true;
        Width = 1000;
        Height = 1440;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;

        // 刻意<b>不给窗口设 Background</b>：底色由下面那层根 Grid 承担。
        // 窗口表面留给 Backdrop（Mica / Acrylic）——"窗口背景"与"元素背景"在多数平台是两套代码，
        // 这里不制造第二条观测点。
        Background = new SolidColorBrush(Colors.Red);
        Backdrop = WindowBackdropKind.Mica;

        // ==================================================================
        //  单列内容（本页唯一一列）
        // ==================================================================
        //
        // 为什么显式写 Width：它整棵子树活在页滚动容器的 ∞ 约束里，不给宽会让 Star 列退化成 0。
        // Padding 让内容不贴边；Star 单列 = 子视图拿到"整格"槽位，默认 Stretch 撑满。
        var page = new Grid
        {
            Width = PageWidth,
            Padding = new Thickness(PagePadding),
            RowSpacing = 12d,
            Background = null,
        };
        page.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        // 往页里加一行：Auto 行（高度按内容）+ 默认 Stretch（宽度撑满单列）。
        // 用 Grid 而不是 Stack 的原因见类注释第 3 条。
        int nextRow = 0;
        void AddRow(IVirtualView view)
        {
            page.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow((BindableObject)view, nextRow++);
            page.Children.Add(view);
        }

        AddRow(Caption("ScrollViewer · 单列 360（移动端版式）"));

        // ==================================================================
        //  ① 纵向滚动：内容比视口高
        // ==================================================================
        AddRow(Caption($"① 纵向滚动：内容 {RowCount * RowHeight + (RowCount - 1) * RowSpacing:F0} ＞ 视口 {VerticalViewportHeight:F0}"));

        // 内容：12 行。每行标出自己的 Top，滚到哪儿一眼能对上 ——
        // 比"第几行"更能说明"偏移"这个量的含义（偏移就是内容坐标系的平移量）。
        var listContent = new Grid
        {
            Width = ColumnWidth,          // 见类注释：∞ 约束下必须显式给
            RowSpacing = RowSpacing,
            Background = null
        };
        for (int i = 0; i < RowCount; i++)
        {
            listContent.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            var item = new Button
            {
                Content = $"行 {i + 1:00}　Top={i * (RowHeight + RowSpacing):F0}",
                Height = RowHeight,
            };
            Grid.SetRow(item, i);
            listContent.Children.Add(item);
        }

        var verticalScroll = new ScrollViewer
        {
            // 不给 Width：Stretch 撑满单列（= ColumnWidth），视口就是这个值。
            Height = VerticalViewportHeight,
            // 关掉横向：本例只验纵向。⚠️ "关掉"在 iOS / macOS 上靠"把该方向的内容尺寸压到视口"实现
            // —— 那儿没有分方向的滚动开关（只有布尔式的 shows*Indicator，关条挡不住滚轮）。
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = null,
        };
        verticalScroll.Children.Add(listContent);
        AddRow(verticalScroll);

        // —— 偏移回显 ——
        //
        // ⚠️ 回显按钮**刻意放在滚动容器外面**：若放进内容里，每次改文字都会改变自己的 DesiredSize
        // → 触发重测 → 内容尺寸变 → 又重测。而且放在外面才能和跳转按钮同屏（移动端一屏只有 600 多高）。
        //
        // 初始文案刻意不是数字：Extent / Viewport 要等第一次测量才有值，而测量发生在构造之后。
        // 滚一次（或点下面任一按钮）就会被 UpdateReadout 换成真实数字。
        var readout = new Button
        {
            Content = "Extent / 视口：滚动或点按钮后显示",
            Height = 36d,
        };
        AddRow(readout);

        void UpdateReadout()
        {
            double max = Math.Max(0d, verticalScroll.ExtentHeight - verticalScroll.ViewportHeight);
            readout.Content =
                $"Extent {verticalScroll.ExtentHeight:F0} ｜ 视口 {verticalScroll.ViewportHeight:F0}"
                + $" ｜ V {verticalScroll.VerticalOffset:F0} / {max:F0}";
        }

        // 平台滚动 → Core 回灌 → 这里显示。这条链能跑通，说明"平台是偏移的唯一真相源"这条契约成立：
        // 桥上报的是平台 clamp 之后的值，Core 原样接受、不再夹第二次。
        verticalScroll.ScrollOffsetChanged += (_, _) => UpdateReadout();

        // —— 控制区：3 个跳转 + 1 个滚动条档位循环 ——
        //
        // 这里同样用 Grid 而不是 Stack：子控件都不给 Width，靠单元格槽位 + 默认 Stretch 撑满。
        var controls = new Grid
        {
            Width = ColumnWidth,
            RowSpacing = RowSpacing,
            Background = null,
        };
        controls.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        for (int i = 0; i < 4; i++)
            controls.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        int controlRow = 0;
        void AddControl(IVirtualView view)
        {
            Grid.SetRow((BindableObject)view, controlRow++);
            controls.Children.Add(view);
        }

        // 三个跳转都走 ScrollTo（而不是直接给 VerticalOffset 赋值）—— 只有 ScrollTo 做钳制。
        // "滚到底"故意给一个离谱的大数：钳到 396 就是可滚上限的**实测值**，
        // 与回显里的"上限"应当是同一个数（两个数字对不上，说明 Extent 通道出了问题）。
        foreach (var (text, target) in new[]
                 {
                     ("滚到顶 ScrollTo(0)", 0d),
                     ("滚到中部 ScrollTo(400)", 400d),
                     ("滚到底 ScrollTo(99999)", 99999d),
                 })
        {
            var jump = new Button { Content = text, Height = 40d };
            jump.Click += (_, _) =>
            {
                verticalScroll.ScrollTo(0d, target);
                // 偏移没变时平台不会上报（ScrollTo 到当前位置是合法的空操作），这里主动刷一次，
                // 否则回显会停在旧值上。
                UpdateReadout();
            };
            AddControl(jump);
        }

        // 滚动条档位循环：Auto → Hidden → Visible → Disabled。
        //
        // 只有 WinUI / GTK3 / GTK4 / Wasm 原生认四档；WinForms / Android / iOS / macOS
        // 只有布尔（WinForms 那条是实测：设 HorizontalScroll.Visible = false 之后回读仍是 True），
        // Hidden 与 Visible 一律降级为 Auto。
        // 切到 Disabled 之后再点"滚到底"应当**纹丝不动** —— 那一半语义（连程序化滚动也不行）
        // Wasm 平台做不到（overflow:hidden 挡不住脚本滚动），是由 Core 在 ScrollTo 里拦的。
        var barModes = new[]
        {
            ScrollBarVisibility.Auto,
            ScrollBarVisibility.Hidden,
            ScrollBarVisibility.Visible,
            ScrollBarVisibility.Disabled,
        };
        int barModeIndex = 0;
        var barMode = new Button { Content = "① 纵向滚动条：Auto", Height = 40d };
        barMode.Click += (_, _) =>
        {
            barModeIndex = (barModeIndex + 1) % barModes.Length;
            verticalScroll.VerticalScrollBarVisibility = barModes[barModeIndex];
            barMode.Content = $"① 纵向滚动条：{barModes[barModeIndex]}";
        };
        AddControl(barMode);
        AddRow(controls);

        // ==================================================================
        //  ② 横向滚动：内容比视口宽
        // ==================================================================
        //
        // 这一块是"移动端不能有太宽的页面"的正解：页面宽度恒定，
        // 宽内容（1016）塞进一个只有 334 宽的横向视口里，靠横滚看。
        AddRow(Caption($"② 横向滚动：内容 {TileCount * TileWidth + (TileCount - 1) * TileSpacing:F0} ＞ 视口 {ColumnWidth:F0}"));

        var stripContent = new Grid
        {
            Width = TileCount * TileWidth + (TileCount - 1) * TileSpacing,
            ColumnSpacing = TileSpacing,
            Background = new SolidColorBrush(Colors.Navy)
        };
        stripContent.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < TileCount; i++)
        {
            stripContent.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

            var tile = new Button
            {
                Content = $"卡 {i + 1}",
                Width = TileWidth,        // 显式尺寸 > Stretch：横条里每张卡就是这个宽度
                Height = TileWidth,       // 正方形，等于视口高 → 纵向没有可滚量
            };
            Grid.SetColumn(tile, i);
            stripContent.Children.Add(tile);
        }

        var horizontalScroll = new ScrollViewer
        {
            Height = TileWidth,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            // 关掉纵向：内容是固定高度，不该有纵向可滚量。
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,

            // 滚动容器自己的底色：画在外层视口上，横滑时<b>不跟着内容动</b>（对齐 WPF）。
            // 这一行同时是 <c>ScrollViewer.Background</c> 的验收点 ——
            // 早先 ScrollViewerHandler 没声明 IBackgroundSetter，设了会被静默忽略。
            Background = null,
        };
        horizontalScroll.Children.Add(stripContent);
        AddRow(horizontalScroll);

        // ==================================================================
        //  ③ 嵌套：纵向页里套横向轮播
        // ==================================================================
        //
        // 这是移动端最常见的滚动组合（竖滑页面里放一条横滑卡片流），
        // 也是 **Android 唯一走三层原生控件**的路径：
        // 原生 ScrollView 只管纵向、HorizontalScrollView 只管横向，必须嵌套才能表达"两个方向都能滚"。
        AddRow(Caption("③ 嵌套：纵向外框里套横向轮播（Android 三层）"));

        // 内层横滚：5 张卡 = 632 宽 > 334 视口。
        var carouselContent = new Grid
        {
            Width = CarouselCount * TileWidth + (CarouselCount - 1) * TileSpacing,
            ColumnSpacing = TileSpacing,
        };
        carouselContent.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < CarouselCount; i++)
        {
            carouselContent.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

            var tile = new Button
            {
                Content = $"轮 {i + 1}",
                Width = TileWidth,
                Height = CarouselHeight,
            };
            Grid.SetColumn(tile, i);
            carouselContent.Children.Add(tile);
        }

        var carouselScroll = new ScrollViewer
        {
            Height = CarouselHeight,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        carouselScroll.Children.Add(carouselContent);

        // 外层纵滚的内容：第 0 行放内层横滚，后面再跟 4 个普通行 ——
        // 于是"横滚被包在纵滚里"，且外层自己也够滚（内容 366 > 视口 240）。
        var nestedContent = new Grid
        {
            Width = ColumnWidth,
            RowSpacing = RowSpacing,
        };
        nestedContent.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetRow(carouselScroll, 0);
        nestedContent.Children.Add(carouselScroll);

        for (int i = 0; i < 4; i++)
        {
            nestedContent.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            var item = new Button { Content = $"外框行 {i + 1}", Height = 56d };
            Grid.SetRow(item, i + 1);
            nestedContent.Children.Add(item);
        }

        var nestedScroll = new ScrollViewer
        {
            Height = NestedViewportHeight,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = null,
        };
        nestedScroll.Children.Add(nestedContent);
        AddRow(nestedScroll);

        // —— 收尾说明 ——
        AddRow(Caption("Hidden/Visible 在 4 个平台降级为 Auto"));

        // ==================================================================
        //  整页滚动 + 手机壳
        // ==================================================================
        //
        // 整页纵向滚动 = 移动端最基本的一层。页宽恒定（HorizontalScrollBarVisibility = Disabled），
        // 所以横向永远没有可滚量 —— "页面不会比手机宽"这件事在这里被结构性地保证。
        var pageScroll = new ScrollViewer
        {
            // 刻意不给 Width / Height：Stretch 撑满手机壳内侧，视口就是客户区。
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = null,
        };
        pageScroll.Children.Add(page);

        // 手机壳：负责整页底色与边界。这是版式选择 —— 整页滚动器自己现在也能画背景了（见类注释），
        // 这里仍交给外壳是为了让"手机屏"这块黑色区域在滚动时不参与视口语义。
        // ⚠️ 刻意不设 CornerRadius：视图级裁剪八个桥都还没有（内容会从圆角外露），
        // 圆角手机壳要等裁剪落地后才有意义。
        var phone = new Border
        {
            Width = PhoneWidth,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            BorderThickness = new Thickness(FrameThickness),
            BorderBrush = new SolidColorBrush(Colors.Silver),
            Background = null,
        };
        phone.Children.Add(pageScroll);

        // 根：单格 Star，把手机壳放到窗口中间（宽屏上就是"手机预览"的样子）。
        var root = new Grid { Background = null };
        root.RowDefinitions.Add(new RowDefinition(GridLength.Star(1d)));
        root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        root.Children.Add(phone);

        Content = root;
    }

    /// <summary>
    /// 造一条"说明文字"。⚠️ 框架还没有文字元素（<c>Core/Controls</c> 下只有
    /// Border / Button / Canvas / Grid / Panel / ScrollViewer / Stack / TrayIcon / Window），
    /// 只能借 <see cref="Button"/> 当标签用 —— 与 <see cref="MainWindow"/> 同一手法。
    ///
    /// <para>
    /// 不订阅 Click、也不给 Width：靠父 Grid 的单元格槽位 + 默认 Stretch 撑满整列。
    /// ⚠️ 文案要短：按钮文字<b>不参与测量</b>（自然尺寸这条通道还没做），框小了平台就把字裁掉，
    /// 不会换行、也不会撑大自己。
    /// </para>
    /// </summary>
    static Button Caption(string text) => new() { Content = text, Height = 28d };
}
