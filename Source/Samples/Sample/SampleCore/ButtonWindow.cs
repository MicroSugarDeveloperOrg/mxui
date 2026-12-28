using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace SampleCore;

/// <summary>
/// Button（native 按钮控件）的实机验证载体。
///
/// <para>
/// <b>本页的重点是"内容固有尺寸"</b> —— <c>Button</c> 长期是唯一<b>不参与测量</b>的叶子：
/// 它只声明 <c>Content</c>，没有任何字体 / 内边距属性，"看起来多大"由<b>平台主题</b>决定，
/// 所以不设 <c>Width</c> / <c>Height</c> 时量出来是 <c>0 × 0</c>（在 <c>Stack</c> 里塌成不可见）。
/// 本轮为它接上了这条通道：<c>Button.GetNaturalSize</c> 经 <see cref="IIntrinsicSizeReporter"/>
/// 向原生控件要尺寸。本页就是它的实机验收。
/// </para>
///
/// <para>
/// <b>一轮运行能看出什么</b>：
/// <list type="number">
/// <item><b>平台是否接入</b> —— 页首自报本平台的 <c>ButtonHandler</c> 有没有实现
/// <see cref="IIntrinsicSizeReporter"/>。这一条决定了下面 ①a / ①b 的期望值；
/// <b>WinForms 桥刻意未接入</b>（它的 <c>PreferredSize</c> 会被当前 <c>Size</c> 污染、
/// 与落帧构成回路，实测见桥内注释），所以在那个平台上 ①a / ①b 应是<b>空的</b>。</item>
/// <item><b>①a / ①b 内容尺寸</b> —— 不设尺寸 / 只设 <c>Height</c>。宽度应随文字长短变化，
/// 而不是 0、也不是父容器宽。</item>
/// <item><b>①c <c>Min*</c> 兜底</b> —— <c>MinWidth</c> / <c>MinHeight</c> 是框架里
/// <b>唯一能突破槽位</b>的规则，因此这一条<b>各平台都生效</b>（含未接入的 WinForms）。
/// 它是 ①a / ①b 的<b>阳性对照</b>：万一 ①c 也是空的，问题就不在固有尺寸通道，而在更底层。</item>
/// <item><b>② 显式尺寸压过固有尺寸</b> —— 同一段很长的文字，显式 <c>180×38</c> 必须压住它。</item>
/// <item><b>④ 内容变化 → 尺寸跟着变</b> —— 点一下换文字，框应立刻跟着变
///（验"内容变 ⇒ 失效 ⇒ 重测"这条链；不验它，通道是死的也可能整轮察觉不到）。</item>
/// <item><b>⑤ 前景 / 背景 / 禁用态</b> —— 其中"深色底 + 不干预前景"那一格是
/// <see cref="IButton.Foreground"/> 存在理由的现场演示。</item>
/// <item><b>⑥ 命令 CanExecute 联动</b> —— 命令按钮的启用态应随 <c>CanExecute</c> 翻转
///（验 <see cref="IButton.IsEnabledEffective"/> 的合成语义）。</item>
/// <item><b>⑦ 字体</b> —— 同一段文字给 24pt 粗体，<b>字与框都要跟着变大</b>
///（验 <see cref="IButton.TextStyle"/> 的落地与"字体变化 ⇒ 重新测量"那条链；
///  WinUI 上还额外验了"测量宿主里的探针也带同样的字体"，否则量到的是默认字号的尺寸）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么带"读数"</b>：①a / ①b 靠肉眼估宽只能看个大概（差几个像素根本看不出来），
/// 所以本页把三个样本的 <c>DesiredSize</c> / <c>LayoutRect</c> 打到一颗读数按钮上 ——
/// <b>期望值变成可读的数字</b>。
/// </para>
///
/// <para>
/// ⚠️ <b>读数不会自动跟着布局刷新</b>：控件层的 <c>View.SizeChanged</c> 目前<b>不会触发</b>
///（实测只有 <c>DrawControls</c> 一族在调 <c>OnSizeChanged()</c>，控件层没有任何调用点），
/// 所以本页用四条路刷新读数：① 窗口 <c>Shown</c> / <c>Activated</c>；② <b>点读数按钮自己</b>；
/// ③ 交互按钮的 <c>Click</c> 里（<c>InvalidateMeasure</c> 会向上冒泡到根并<b>同步</b>重排，
/// 所以回调返回时 <c>LayoutRect</c> 已是新值）；④ <b>平台就绪</b>（<see cref="IPlatformInitialized.PlatformInitialized"/>）。
/// </para>
///
/// <para>
/// ★ <b>为什么非要有第 ④ 条</b>（2026-09-30 实测，WinUI）：<c>Shown</c> / <c>Activated</c>
/// <b>都早于</b>"平台能回答固有尺寸"的那一刻 —— 首次 <c>Activated</c> 时内容根的
/// <c>XamlRoot</c> 还是 <c>null</c>，那一趟量到的 ①a / ①b 只能是 <c>0×0</c>，而此后客户区
/// 不再变化、相等短路又把失效吃掉，**没人再重测**。桥侧在就绪点补了一次失效，控件<b>画面</b>
/// 因此已经正确；但页面自己的读数是 <c>Shown</c> 那一刻算好的**字符串**，没人重算它 ——
/// 于是首屏出现"按钮显示得好好的、读数却写着 ①a 0×0"这种自相矛盾的画面。
/// 挂到 <see cref="IPlatformInitialized.PlatformInitialized"/> 上再刷一次，数字才与画面对得上。
/// </para>
///
/// <para>
/// ★ <b>八个桥现在都报本事件</b>（2026-09-30 全接；各桥报在哪一刻见 <c>IPlatformInitialized</c>
/// 的说明）—— 但"报得出"不等于"必须用它"：若某桥的固有尺寸通道在 <c>Shown</c> 时就已经答得出
///（GTK3 实测如此），第 ① 条自己够用，第 ④ 条只是多刷一次。
/// 本事件**只对窗口成立**（由 <c>Window</c> 实现）—— 本页订阅的是窗口自己，所以直接可用。
/// <b>等不到本事件仍是正常状态，不是故障</b>（各桥报点时机不同）—— 别把它当"必须发生的事"，
/// 也别用延时去猜平台何时就绪。
/// </para>
///
/// <para>
/// <b>整页包在一个 <see cref="ScrollViewer"/> 里 —— 移动端必需</b>：本页是<b>桌面版式</b>
///（内容宽 860、高 885 —— WinUI 实测），而手机的逻辑客户区只有 <b>360~411 宽、600~800 高</b>
///（Android 420dpi 实测 411×627）—— 不滚动的话，手机上有一大半内容<b>够不着</b>
///（既看不到也点不到）。页级纵向滚动是移动端最基本的那一层，与 <c>ScrollViewerMainWindow</c>
/// 同一个手法。
/// </para>
///
/// <para>
/// ⚠️ <b>窗口内容根仍是一个 Panel（外包一层 <see cref="Grid"/>）</b>，不是把滚动器直接交给窗口：
/// WinUI 的固有尺寸靠"树内测量宿主"，那个宿主只能挂在 <b>Panel 型</b>内容根上，
/// 而 WinUI 的 <c>ScrollViewer</c> 是 <c>ContentControl</c> ⇒ 直接当内容根会让 ①a / ①b
/// <b>静默</b>退回 0（实测，见构造里的注释）。其余七桥量的都是活跃控件自己、没有这条约束。
/// </para>
///
/// <para>
/// ⚠️ 但<b>横向刻意没有关掉</b>（<c>ScrollViewerMainWindow</c> 的页滚动器是关掉的）——
/// 那一页按 360 宽设计、准则是"页面永远不比视口宽"；本页照抄不了这条，原因很具体：
/// 两颗读数按钮是 <b>820 宽的 <c>Button</c>，而按钮文字不会折行</b>
///（框架没有文字元素，说明文字一律借 <c>Button</c> 当标签 —— 见 <c>Caption</c> 与 <c>Row</c> 的注释）。
/// 把页面压到手机宽 ⇒ 读数那两行<b>永久被裁</b>，而它们正是本页唯一的数字证据。
/// 于是取舍为"页面可被横向平移"：手机上横滑能读全数字，桌面上客户区 ≥ 内容宽
///（见构造里 <c>Width</c> 的注释）所以横向毫无可滚量、观感与加滚动器之前一致。
/// </para>
///
/// <para>
/// <b>为什么单独一个窗口</b>：与 TextBlockWindow / TextBoxWindow / ImageWindow 同一条理由 ——
/// 控件的专项验证隔离进自己的窗口，坏了只坏一个窗口。
/// </para>
/// </summary>
public class ButtonWindow : Window
{
    public ButtonWindow()
    {
        Title = "Button 验证";

        // ⚠️ 880 不是随手写的：整页滚动器把**客户区**当视口，而客户区比窗口窄
        //（WinUI 实测：窗口 860 ⇒ 客户区 845.333）。本页内容宽 860
        //（= 读数按钮 820 + 根 Stack 左右各 20 内边距）⇒ 窗口若仍取 860，
        // 客户区放不下内容，桌面会多出一条横向滚动条。880 ⇒ 客户区约 865，容得下 860。
        // 手机上窗口尺寸由平台定（Android 411×627），横向滚动条则**正是**够到宽读数的通道。
        Width = 880;

        // 高度 940 同理：内容实测 885 高（固有尺寸接上之后），客户区要 ≥ 885，桌面才不出纵向滚动条。
        // 屏幕比这矮（或手机）时纵向滚动条出现 —— 那正是加滚动器要买的那个能力，不是缺陷。
        Height = 940;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Colors.White);

        var root = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 10,
            Padding = new Thickness(20),
        };

        // —— 小工具 ——

        // 说明文字一律允许折行：窗口宽 860 放不下一整行中文说明，不折行就会被右边界裁掉
        //（2026-09-29 实测：不加 Wrapping 时 ①②④⑥ 四条说明都被截断）。
        void Caption(string text, Color? color = null)
            => root.Children.Add(new TextBlock
            {
                Text = text,
                Foreground = color ?? Colors.Black,
                Wrapping = TextLayoutWrapping.Wrap,
            });

        // 横向一行。⚠️ 横向 Stack 给子项的槽宽 = 子项自己的 DesiredSize.Width，
        //    所以放进来的按钮一律显式给宽（否则在"未接入固有尺寸"的平台上会是 0 宽）。
        static StackPanel Row(params IVirtualView[] children)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            foreach (var child in children) row.Children.Add(child);
            return row;
        }

        static Button Btn(string text, double width, double height) =>
            new() { Content = text, Width = width, Height = height };

        static string Size(Button b) => $"{b.DesiredSize.Width:0.#}×{b.DesiredSize.Height:0.#}";

        // ============================================================
        //  ① 固有尺寸（本页的主角）
        // ============================================================
        // 说明文字一律【短单行】。实测（2026-09-29，WinForms）：NoWrap 的 TextBlock
        // 按无限宽测量 ⇒ 长单行会超出窗口被裁；而手工 \n 的多行块会掉最后一个字
        //（末字被原生标签挤到框外）。短单行两条都不触发，且与平台无关。
        Caption("① 内容固有尺寸（不设宽高）");

        // ①a 完全不设尺寸；①b 只设 Height；①c 只用 Min* 兜底。
        var a = new Button { Content = "确定" };
        var b = new Button { Content = "只设 Height = 40", Height = 40d };
        var c = new Button { Content = "Min 120×48（各平台都生效）", MinWidth = 120d, MinHeight = 48d };

        // 平台接入自检：读的是 handler 有没有声明那条能力（IIntrinsicSizeReporter 是 public）。
        var joined = a.Handler is IIntrinsicSizeReporter;
        Caption(joined
            ? "   ↳ 本平台 ButtonHandler 已实现 IIntrinsicSizeReporter：①a / ①b 应给出内容尺寸 ✅"
            : "   ↳ 本平台 ButtonHandler 未接入（如 WinForms）：①a / ①b 会是 0，属预期 ⛔",
            joined ? Colors.DarkGreen : Colors.DarkRed);

        // 直读平台原始答案：IIntrinsicSizeReporter 是 public 接口，Handler 也是 public，
        // 所以可以从页面这边【直接问一次】，把"平台答了什么"和"Core 最终用了什么"分开看。
        // 少了这一行，读数只能反推 —— 分不清"平台答不出(0)"和"平台答了个偏小的值"。
        static string Raw(Button b)
        {
            if (b.Handler is not IIntrinsicSizeReporter rep) return "未接入";
            return rep.TryGetIntrinsicSize(out var raw)
                ? $"答了 {raw.Width:0.#}×{raw.Height:0.#}"
                : "答不出(false)";
        }

        // 读数拆两行：一行 Core 侧结果，一行平台原始答案（挤一行会被裁，实测过）。
        // 宽度写 820 —— 这两行是贴边的长文本，少给一个像素都可能把尾巴裁掉。
        //（820 = **设计内容宽**（窗口内侧满宽），也是本页"页面不能更窄"的下限，
        //  见 Width 与类注释里"为什么横向没有关掉"。
        //  加页滚动器**之前**：测量约束是客户区，宽度会被**槽位钳制**（WinUI 实测拿到 805.333
        //  = 客户区 845.333 − 40）。加之后：滚动器用 **∞ 约束**量子视图
        //（"内容尺寸必须与视口无关"是它的题中之意），这一钳制不再发生，820 原样生效。）
        var readout = Btn("读数：等待首次布局…（点我可刷新）", 820d, 34d);
        readout.HorizontalAlignment = HorizontalAlignment.Left;
        var readoutRaw = Btn("平台原始：…", 820d, 34d);
        readoutRaw.HorizontalAlignment = HorizontalAlignment.Left;

        void Refresh()
        {
            // ⚠️ 这行已经贴着按钮右缘，**别再加字**（2026-09-30 实测：读数从 0 变成真值后，
            // 多出来的 18 个字符刚好越界，尾巴被裁成 "①c 的 Min 120×4"）。
            // 原先尾部那句"①b 的宽 / ①c 的 Min"是**属性回显**，而这两个事实 ①b / ①c 自己的
            // 说明文字里就写着（"只设 Height = 40"、"Min 120×48"），所以让位给真正的测量结果。
            // ⚠️ 行首的 "Core 结果" 是**外部取证工具定位这两颗读数按钮的锚点**
            //（仓库外探针 `%TEMP%/mxui-winui-intrinsic` 按它 Find），改它等于把守门测试的眼戳瞎。
            readout.Content =
                $"Core 结果 | ①a {Size(a)}  ①b {Size(b)}  ①c {Size(c)}  " +
                $"| 摆放 ①a {a.LayoutRect.Width:0.#}×{a.LayoutRect.Height:0.#}   " +
                $"①b {b.LayoutRect.Width:0.#}×{b.LayoutRect.Height:0.#}";
            readoutRaw.Content = $"平台原始（直问 IIntrinsicSizeReporter）| ①a {Raw(a)}   | ①b {Raw(b)}";
        }

        readout.Click += (_, _) => Refresh();
        readoutRaw.Click += (_, _) => Refresh();

        // 兜底盒子：给个浅灰底，让"不设尺寸 ⇒ 塌成 0"这件事看得见（而不是以为控件没建出来）。
        var naturalBox = new Border
        {
            Background = new SolidColorBrush(Colors.LightGray),
            ClipToBounds = true,
        };
        var naturalStack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 6,
            Padding = new Thickness(10),
        };
        naturalStack.Children.Add(a);
        naturalStack.Children.Add(b);
        naturalStack.Children.Add(c);
        naturalBox.Children.Add(naturalStack);

        root.Children.Add(naturalBox);
        root.Children.Add(readout);
        root.Children.Add(readoutRaw);

        // ============================================================
        //  ② 显式尺寸压过固有尺寸
        // ============================================================
        Caption("② 显式尺寸优先：180×38 应压住长文字");
        root.Children.Add(Row(
            Btn("显式 180×38", 180d, 38d),
            Btn("很长的文字应当被压住 ABCDEFGHIJKLMNOPQRSTUVWXYZ", 180d, 38d)));

        // ============================================================
        //  ④ 内容变化 → 尺寸跟着变（点一下）
        // ============================================================
        Caption("④ 内容变化 → 尺寸跟着变（点左侧按钮）");

        var growing = new Button { Content = "短" };            // 刻意不设尺寸
        var growBox = new Border
        {
            Background = new SolidColorBrush(Colors.LightGray),
            ClipToBounds = true,
        };
        var growHost = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6, Padding = new Thickness(10) };
        growHost.Children.Add(growing);
        growBox.Children.Add(growHost);

        var growReadout = new Button { Content = "读数：…", Width = 420d, Height = 34d };
        var swaps = 0;

        void RefreshGrow()
        {
            growReadout.Content =
                $"现在 = \"{growing.Content}\"  Desired {Size(growing)}  " +
                $"摆放 {growing.LayoutRect.Width:0.#}×{growing.LayoutRect.Height:0.#}  换了 {swaps} 次";
        }

        var swapped = false;
        var swap = Btn("点我：短 ↔ 长", 180d, 38d);
        swap.Click += (_, _) =>
        {
            swapped = !swapped;
            growing.Content = swapped ? "一段明显更长的按钮文字 ABCDEFG" : "短";
            swaps++;
            // 赋值时 InvalidateMeasure 已向上冒泡到根并同步重排过，所以这里读到的是新值。
            RefreshGrow();
        };
        growReadout.Click += (_, _) => RefreshGrow();

        root.Children.Add(Row(swap, growReadout));
        root.Children.Add(growBox);

        // ============================================================
        //  ⑤ 前景 / 背景 / 禁用态
        // ============================================================
        Caption("⑤ 外观与启用态（第 2 格故意只给深底）");
        root.Children.Add(Row(
            Btn("默认外观", 140d, 38d),
            new Button { Content = "只有深底", Width = 140d, Height = 38d, Background = new SolidColorBrush(Colors.Navy) },
            new Button
            {
                Content = "深底 + 白前景",
                Width = 170d,
                Height = 38d,
                Background = new SolidColorBrush(Colors.Navy),
                Foreground = Colors.White,
            },
            new Button { Content = "禁用态", Width = 130d, Height = 38d, IsEnabled = false }));

        // 前景色本身也验一下（不设背景，只改文字色）。
        root.Children.Add(Row(
            new Button { Content = "红色前景", Width = 140d, Height = 38d, Foreground = Colors.Red },
            new Button { Content = "蓝色前景", Width = 140d, Height = 38d, Foreground = Colors.DodgerBlue },
            new Button { Content = "金色前景", Width = 140d, Height = 38d, Foreground = Colors.Gold }));

        // ============================================================
        //  ⑥ 命令 CanExecute 联动
        // ============================================================
        Caption("⑥ 命令联动：启用态 = 意图 且 CanExecute");

        var canExecute = false;
        var command = new Command(
            () => root.Children.Add(new TextBlock { Text = "—— 命令执行了 ——", Foreground = Colors.DarkGreen }),
            () => canExecute);

        var toggle = Btn("切换 CanExecute（当前 false）", 300d, 38d);
        var commandButton = new Button { Content = "命令按钮", Width = 140d, Height = 38d, Command = command };
        toggle.Click += (_, _) =>
        {
            canExecute = !canExecute;
            toggle.Content = $"切换 CanExecute（当前 {canExecute.ToString().ToLowerInvariant()}）";
            command.RaiseCanExecuteChanged();
        };
        root.Children.Add(Row(toggle, commandButton));

        // ============================================================
        //  ⑦ 字体（IButton.TextStyle）
        // ============================================================
        // 这一格验的是**两件事一起**：字变大（肉眼）+ 框跟着变大（读数）。
        // 只变字不变框 = 重测没触发；框变了但读数没变 = 只有画变了。两者都要看。
        Caption("⑦ 字体：同一段文字，24pt 粗体的框必须跟着字号一起变大");

        var fontDefault = new Button { Content = "字体 · 平台默认" };
        var fontBig = new Button
        {
            Content = "字体 · 24pt 粗体",
            TextStyle = new FontDescriptor("Segoe UI", 24d, FontWeight.Bold, FontStyle.Normal),
        };

        // ★ 这两颗**不能**在"没接入固有尺寸"的平台上放进横向 Stack 却不给宽 ——
        // 横向 Stack 的槽宽 = 子项 DesiredSize.Width，而 WinForms 未接入那条通道
        // ⇒ 槽宽 0 ⇒ 按钮整颗不可见。2026-09-30 实机：WinForms 上这一行只剩第三颗
        //（"撤下字体"有显式 220 宽，所以它活着），另两颗连边框都看不见。
        // 处置按上面那个平台自检（joined）分两路 —— 这不算"绕过"，因为两种平台要看的证据本来就不同：
        //   有固有尺寸通道 ⇒ **不给宽**，框跟着字号长大（这正是 ⑦ 要的现场证据）；
        //   没通道（如 WinForms）⇒ 框本来就不会长大，那至少要让字**看得见**：给足显式宽，
        //     24pt 与平台默认字号的字形差在肉眼上依然成立（读数那一行已如实写 0×0）。
        if (!joined)
        {
            fontDefault.Width = 150d;
            fontDefault.Height = 38d;
            fontBig.Width = 220d;
            fontBig.Height = 38d;
        }

        var fontReset = Btn("撤下字体（回平台默认）", 220d, 38d);
        fontReset.Click += (_, _) => fontBig.TextStyle = new FontDescriptor();

        // 读数单独一行 —— **不能**并进上面那两行：那两行已经贴到按钮右缘（注释里写着"别再加字"）。
        var fontReadout = Btn("字体读数：等待首次布局…（点我可刷新）", 820d, 34d);
        fontReadout.HorizontalAlignment = HorizontalAlignment.Left;

        void RefreshFont() =>
            fontReadout.Content =
                $"Core 结果（字体）| 默认 {Size(fontDefault)}   24pt 粗体 {Size(fontBig)}" +
                $"   | 平台原始 24pt {Raw(fontBig)}";

        fontReadout.Click += (_, _) => RefreshFont();
        root.Children.Add(Row(fontDefault, fontBig, fontReset));
        root.Children.Add(fontReadout);

        // ============================================================
        //  整页滚动（移动端支持）
        // ============================================================
        // 内容全部挂在 root 上（不动它的结构 —— 外部取证探针按 Content 文本找读数按钮，
        // 包一层滚动器不影响"顺 IPanel.Children 下钻"，见类注释）。
        var pageScroll = new ScrollViewer
        {
            // ⚠️ 刻意**不给** Width / Height：靠 Stretch 吃满客户区，视口 = 客户区。
            //（给了反而会把视口钉死在某个尺寸上 —— 移动端要的正是"视口就是屏幕"。）

            // ★ 必须**显式给底色**，不能留 null（"让主题接管"）—— 2026-09-30 GTK3 实机踩到：
            // 页滚动器盖住了整个客户区，而它的原生表面（GTK3：ScrolledWindow 内层的 Viewport）
            // **默认不画任何东西** ⇒ 整页背景透明 ⇒ 从缝里透出**别的应用的像素**
            //（实测截图里能看到后面控制台窗口的 `Skipped loading symbols…` 文本）。
            // 加之前只在窗口自己身上给背景是不够的：滚动器的原生表面是**独立表面**，
            // 父窗口画的内容到不了它下面。
            Background = new SolidColorBrush(Colors.White),

            // 横向留 Auto 的理由见类注释：读数按钮 820 宽、文字不折行，压窄就永久被裁。
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        pageScroll.Children.Add(root);

        // ★ 外面**再包一层 Grid 当窗口内容根**，而不是把 ScrollViewer 直接交给窗口 ——
        // 这一层不是多余的，理由很具体（2026-09-30 实测）：
        // WinUI 的固有尺寸走"树内测量宿主"（IntrinsicMeasureHost），而那个宿主只能挂到
        // **Panel 型**的内容根上（它读 `xamlRoot.Content is Panel`）；WinUI 自己的
        // `ScrollViewer` 派生自 `ContentControl`、**不是 Panel** ⇒ 把滚动器直接当内容根，
        // 本页 ①a / ①b 会**静默**退回 0（实测：①c 从 212 掉到只剩 Min 的 120，
        // "平台答不出"与"平台答了 0"在读数上长得一样）。
        // 其余七桥没这条约束 —— 它们量的都是**活跃控件自己**（GTK `GetPreferredSize` /
        // Android `Measure` / iOS `SizeThatFits` / macOS `FittingSize` / Wasm DOM 克隆）。
        // 这一层的形状与 <see cref="ScrollViewerMainWindow"/> 的根 Grid 一致（它的页滚动器
        // 也是嵌在根 Grid 里的 —— 那正是它没踩到这个坑的原因）。
        var shell = new Grid { Background = null };
        shell.RowDefinitions.Add(new RowDefinition(GridLength.Star(1d)));
        shell.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        shell.Children.Add(pageScroll);

        // ============================================================
        //  ⚠️ 漏了这一句 = 静默失败：窗口与标题都对，客户区永远空白且不报错。
        // ============================================================
        Content = shell;

        // 读数的刷新路径 ①：窗口上屏 / 被激活时各刷一次（首次布局发生在这之前或之后都能兜住）。
        Shown += (_, _) => { Refresh(); RefreshGrow(); RefreshFont(); };
        Activated += (_, _) => { Refresh(); RefreshGrow(); RefreshFont(); };

        // 读数的刷新路径 ④（首屏真正管用的那条）：**平台就绪**（IPlatformInitialized.PlatformInitialized）。
        // ⚠️ 上面的 Shown / Activated 可能早于"平台答得出固有尺寸"（WinUI 实测如此），
        // 那一趟算出来的 0×0 会被留在屏幕上；桥在就绪点已补过一次失效，这里跟着把**文本**再算一遍。
        // 桥必须"先补失效、再报就绪"，所以本回调里读到的 DesiredSize / LayoutRect 已是新值。
        // 不报该事件的桥走不到这里，由 ① 兜底 —— 这不是故障路径。
        PlatformInitialized += (_, _) => { Refresh(); RefreshGrow(); RefreshFont(); };

        Refresh();
        RefreshGrow();
        RefreshFont();
    }
}
