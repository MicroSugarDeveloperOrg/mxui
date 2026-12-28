using System.Threading.Tasks;

using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;

namespace SampleCore;

/// <summary>
/// 系统消息框（<see cref="MessageBox"/>）的使用示例 —— <b>把契约的每一条出路都走一遍</b>，
/// 供实机人工验收用。
///
/// <para>
/// <b>① 本页与 <see cref="FileDialogWindow"/> 是姊妹页</b>：同属"虚拟对象"档
/// （<see cref="MessageBox"/> 继承 <see cref="MxObject"/> 而不是 <see cref="View"/>），
/// 同是"一屏<b>仪表 + 遥控器</b>"版式，同样<b>不需要子桥</b>
/// （<c>ContentDialog</c> 就在 <c>Microsoft.UI.Xaml.Controls</c> 内，主桥直接登记）。
/// 差别只有两处：
/// <list type="number">
/// <item>本页要验的<b>不是"选到了什么"，而是"用户是怎么把它关掉的"</b>（见第 ② 条）；</item>
/// <item>配置项少得多 —— 七个，一屏装得下，不需要 FileDialog 那样的两排开关。
/// （2026-09-21 由六个变七个：契约新增了四个按钮文案成员，
/// 本页跟着加了一个"文案"档位遥控器，其中"空串"那一档专验桥有没有做归一。）</item>
/// </list>
/// </para>
///
/// <para>
/// <b>② ★ 本页存在的首要理由：把 <c>Cancel</c> 与 <c>None</c> 分开看</b>。
/// 契约要求这两者<b>语义不同</b>：
/// <list type="bullet">
/// <item><see cref="MessageBoxResult.Cancel"/> = 用户<b>按了取消按钮</b>（一次明确的拒绝）；</item>
/// <item><see cref="MessageBoxResult.None"/> = 对话框消失了，但<b>没有任何按钮的语义与之对应</b>
/// （Esc / Android 返回键 / 点外部 / 关闭按钮）。</item>
/// </list>
/// 而 WinUI 的 <c>ContentDialogResult.None</c> 官方原文是 <c>"No button was tapped."</c> ——
/// <b>它把这两义合并成了一个值</b>。桥为此额外订阅 <c>CloseButtonClick</c> 把两义拆开
/// （见 <c>MessageBoxPlatform</c>）。本页验收清单的第 ①②条就是这条规则的现场检验：
/// <b>按取消按钮与按 Esc 必须给出不同的结果</b>。
/// </para>
///
/// <para>
/// <b>③ <c>owner</c> 是"归属提示"，不是"宿主对象"</b>（契约里定的语义，与文件对话框一致）。
/// 本页把它做成一个开关，因为这两条路的<b>可观察差异</b>是验收清单的一条：
/// <list type="bullet">
/// <item>传本窗口 → WinUI 桥从它解析出 <c>XamlRoot</c>，对话框弹出期间<b>主窗口变灰不可点</b>；</item>
/// <item>传 <c>null</c> → 桥退回"活动窗口的 Content"，照常弹出，但归属关系不由本框架保证。</item>
/// </list>
/// 注意 <see cref="Window"/> 本身就是符合契约的 <see cref="IVirtualView"/> ——
/// 传"本窗口"不是特殊照顾，就是把手上的那个视图原样交出去。
/// </para>
///
/// <para>
/// <b>④ ⚠️ 本示例只能跑在已实现 <see cref="IMessageBox"/> 的桥上</b>（当前只有 WinUI）。
/// <c>new MessageBox()</c> 在<b>构造期</b>就向 Provider 要 handler，而
/// <see cref="MxObject"/> 对"没有 handler"的处理是<b>抛</b> —— 所以在没有桥的平台上，
/// 本页连构造都过不去。因此 <see cref="MxuiApp"/> 在选到本页时会先探测
/// "这个类型解析得到 handler 吗"，得不到就退回综合示例
/// （与 WebView / FileDialog 页同一手法，理由见那里的说明）。
/// </para>
///
/// <para>
/// <b>⑤ 整个示例只 <c>new</c> 一个实例、反复用它呈现</b>，这是刻意的：
/// <c>ContentDialog</c> 在桥侧是<b>懒创建 + 复用</b>的（<c>MessageBoxPlatform</c> 里只建一次），
/// 而"复用"最容易出的问题是<b>上一次的按钮文案残留</b>（槽位没清干净）。
/// 每按一次就新建一个对象的话，那个问题会被掩盖过去 —— 所以本页要专门验它，需实机确认。
/// </para>
///
/// <para>
/// <b>⑥ 一条给将来踩坑的人留的记号</b>：本页用的是裸名 <c>MessageBox</c>，
/// 而 SampleCore 是 <c>net10.0</c> 库、<b>不引用 WinForms</b>，所以这里不会触发
/// <c>CS0104</c>。但 WinForms <b>应用</b> 代码里裸名会与
/// <c>System.Windows.Forms.MessageBox</c> 撞车 —— 而且<b>撞车面比 <c>OpenFileDialog</c> 那次大</b>
/// （<c>MessageBox.Show(...)</c> 是随处可见的写法，不是偶尔 new 一下）。
/// 那是 <see cref="MessageBox"/> 类注释里记着的老问题，解法是应用侧加一行 <c>using</c> 别名。
/// </para>
/// </summary>
internal class MessageBoxWindow : Window
{
    // ==================== 版式常量 ====================

    /// <summary>按钮行高。桌面鼠标目标。</summary>
    const double ButtonHeight = 35d;

    /// <summary>行 / 列间距。</summary>
    const double Spacing = 6d;

    /// <summary>页边距。</summary>
    const double PagePadding = 10d;

    /// <summary>回显行高。刻意窄 —— 回显行不参与交互，只是"看"。</summary>
    const double ReadoutHeight = 35d;

    /// <summary>
    /// 回显里"标签"那一列的宽。<b>必须显式给</b>：标签本身是 <see cref="Button"/>，
    /// 而按钮文字<b>不参与测量</b> ⇒ <c>Auto</c> 列量出来是 0，标签会整个消失。
    /// 这与 <see cref="FileDialogWindow"/> / <see cref="ScrollViewerMainWindow"/> 里
    /// "∞ 约束下必须显式给宽"是同一类陷阱。
    /// </summary>
    const double LabelWidth = 68d;

    /// <summary>
    /// 回显的最大显示长度。<b>按钮文字不参与测量</b>，超了平台直接裁（不换行、也不撑大自己），
    /// 所以本页自己截断并加省略号 —— 至少"这里还有内容"是看得见的。
    /// </summary>
    const int MaxReadoutChars = 96;

    /// <summary>"顺序"回显里保留最近几条。多了会被 <see cref="MaxReadoutChars"/> 截掉一半，反而看不全。</summary>
    const int SequenceKeep = 3;

    // ==================== 被演示对象 ====================

    /// <summary>
    /// <see cref="MessageBox"/> 本体。<b>整页只有这一个"被演示对象"</b>，
    /// 其余控件全是它的仪表与遥控器。
    ///
    /// <para>
    /// ★ 它在<b>字段初始化器</b>里就被构造出来了，也就是在窗口构造的最开始 ——
    /// 所以"本平台有没有 <see cref="IMessageBox"/> 的 handler"在<b>这一行</b>就决定成败。
    /// 见类注释第 ④ 条（探针在 <see cref="MxuiApp"/> 里）。
    /// </para>
    ///
    /// <para>
    /// ★ <b>刻意只建一个、反复呈现</b>，见类注释第 ⑤ 条。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 本页<b>不释放它</b>（没有在窗口关闭时 <c>Dispose</c>）：它不持有平台侧资源句柄，
    /// 原生 <c>ContentDialog</c> 归桥的 <c>PlatformView&lt;T&gt;</c> 所有、随
    /// <c>DisconnectHandler</c> 一同释放。与 <see cref="FileDialogWindow"/> 同一处置。
    /// </para>
    /// </summary>
    readonly MessageBox _box = new();

    // ==================== 示例自己的开关（都不是框架的东西） ====================

    /// <summary>是否把本窗口当 <c>owner</c> 传出去。见类注释第 ③ 条。</summary>
    bool _passOwner = true;

    /// <summary>标题开关：验"平台没有标题概念时如实忽略"（Wasm 的 <c>alert</c> 给不出去）。</summary>
    bool _useTitle = true;

    /// <summary>次级文本开关：验"原生 3/8 有槽位、其余五桥追加到正文之后"。</summary>
    bool _useDetail = true;

    /// <summary>
    /// 图标档位。<see cref="MessageBoxIcon.None"/> 放第一位，好切回"不干预"。
    /// <b>本页要用它演一件事</b>：WinUI 上设了<b>没有反应是预期</b>（桥的 <c>MapIcon</c> 是空映射，
    /// 刻意不兜底，理由见 <see cref="IMessageBox.Icon"/>）。
    /// </summary>
    static readonly MessageBoxIcon[] IconCycle =
    {
        MessageBoxIcon.None,
        MessageBoxIcon.Information,
        MessageBoxIcon.Warning,
        MessageBoxIcon.Error,
        MessageBoxIcon.Question,
    };

    int _iconIndex;

    /// <summary>
    /// 默认按钮档位。<b>五个取值全轮一遍</b>（包括与当前按钮组合不相符的那些）——
    /// 不相符时桥应当<b>静默按平台默认处理</b>，这是契约里明写的
    /// （见 <see cref="IMessageBox.DefaultResult"/>）。
    /// </summary>
    static readonly MessageBoxResult[] DefaultCycle =
    {
        MessageBoxResult.None,
        MessageBoxResult.Ok,
        MessageBoxResult.Yes,
        MessageBoxResult.No,
        MessageBoxResult.Cancel,
    };

    int _defaultIndex;

    /// <summary>
    /// 按钮文案档位（2026-09-21 加，跟着契约新增的四个 <c>*Text</c> 成员一起来）。
    ///
    /// <para>
    /// <b>★ 第 4 档"空串"是本页最该点的一次</b>：WinUI 的 <c>ContentDialog</c> 把空串当作
    /// <b>"隐藏这个按钮"</b>（包自带 XML 原文：<c>"To hide this button, set the text to null
    /// or an empty string."</c>）。而契约要求桥把空串<b>归一成"没给"</b>（见
    /// <see cref="IMessageBox"/> 的类注释）。桥要是漏了这一步，切到这一档就会得到一个
    /// <b>按钮全没了</b>的对话框 —— 而那种 bug 不会抛异常、不会报错，只会"看起来怪怪的"。
    /// 所以这一档必须能在示例页上一键切到。
    /// </para>
    ///
    /// <para>
    /// <b>第 5 档"超长"</b>验的是另一件事：<b>按钮文字不参与测量</b>
    /// （本页 <see cref="LabelWidth"/> / <see cref="MaxReadoutChars"/> 的注释里记着同一类陷阱）——
    /// 文案长到装不下时，平台是裁掉、还是换行、还是把对话框撑大？
    /// 八平台的处理<b>不会一致</b>，而这属于"外观统一不重要"那条原则允许的差异。
    /// </para>
    ///
    /// <para>
    /// 每档只带一个<b>短标签</b>（回显行只有 <see cref="MaxReadoutChars"/> 个字，
    /// 长文案会把后面的"默认按钮是否相符"挤掉）；<b>真正的文案要在对话框上看</b>。
    /// </para>
    /// </summary>
    static readonly (string? Ok, string? Cancel, string? Yes, string? No, string Tag)[] TextCycle =
    {
        (null, null, null, null, "兜底"),
        ("保存", "不保存", "保存", "不保存", "自定义"),
        ("OK", "Cancel", "Yes", "No", "英文"),
        (string.Empty, string.Empty, string.Empty, string.Empty, "空串★"),
        ("这是一段特别长的按钮文案，用来验证平台会不会把它裁掉", "取消", "是", "否", "超长★"),
    };

    int _textIndex;

    /// <summary>顺序调用的记录（只留最近 <see cref="SequenceKeep"/> 条）。</summary>
    readonly List<string> _sequence = new();

    // ==================== 回显控件（是字段而不是局部变量：多个更新函数都要写它们） ====================

    readonly Button _supportReadout = new() { Content = "（探测中）", Height = ReadoutHeight };
    readonly Button _configReadout = new() { Content = "（尚未刷新）", Height = ReadoutHeight };
    readonly Button _resultReadout = new() { Content = "（还没呈现过）", Height = ReadoutHeight };
    readonly Button _sequenceReadout = new() { Content = "（还没调用过）", Height = ReadoutHeight };

    // ==================== 遥控器 ====================

    readonly Button _buttonsOk = new() { Height = ButtonHeight };
    readonly Button _buttonsOkCancel = new() { Height = ButtonHeight };
    readonly Button _buttonsYesNo = new() { Height = ButtonHeight };
    readonly Button _buttonsYesNoCancel = new() { Height = ButtonHeight };

    readonly Button _toggleTitle = new() { Height = ButtonHeight };
    readonly Button _toggleDetail = new() { Height = ButtonHeight };
    readonly Button _cycleIcon = new() { Height = ButtonHeight };
    readonly Button _cycleDefault = new() { Height = ButtonHeight };
    readonly Button _toggleOwner = new() { Height = ButtonHeight };
    readonly Button _toggleMessage = new() { Height = ButtonHeight };
    readonly Button _cycleText = new() { Height = ButtonHeight };

    readonly Button _actShow = new() { Content = "呈现一次 ShowAsync()", Height = ButtonHeight };
    readonly Button _actTwice = new() { Content = "连续呈现两次", Height = ButtonHeight };
    readonly Button _actReenter = new() { Content = "后台双发（重入）", Height = ButtonHeight };
    readonly Button _actSugar = new() { Content = "静态糖 MessageBox.ShowAsync(\"保存成功\")", Height = ButtonHeight };

    public MessageBoxWindow()
    {
        Title = "Mxui MessageBox";
        ShowInTaskbar = true;
        Width = 1000;
        // 高度按"内容正好装下"给：全部 Auto 行量出来约 620 逻辑像素（含内边距）。
        // 刻意不留大块空白 —— 本页在 150% 缩放下 620 逻辑高会变成 930 物理像素，
        // 再大一点在 1080p 的机器上就会顶出屏幕外（FileDialogWindow 踩过这个坑）。
        Height = 840;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;

        // 底色只给**窗口**一处，根 Grid 与所有内层容器一律 null ——
        // 于是"这块颜色是谁画的"只有一个答案。刻意不设 Backdrop：
        // 本页的主题是一次交互的结果，窗口特效只会多一个干扰项。
        Background = new SolidColorBrush(Colors.DarkGray);

        // ==================================================================
        //  初始配置：一次呈现能同时验掉多件事
        //  （OkCancel 是最能验出东西的一档：它同时有"取消按钮"和"关闭"两条路，
        //    而这两条路的结果必须不同 —— 见类注释第 ② 条）
        // ==================================================================
        ApplyConfig();

        // ==================================================================
        //  根版式：全部 Auto 行（没有任何东西需要"填满剩余高度"）
        // ==================================================================
        var root = new Grid
        {
            Padding = new Thickness(PagePadding),
            RowSpacing = Spacing,
            Background = null,
        };
        root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        int nextRow = 0;

        // 往根里加一个 Auto 行（高按内容）+ 默认 Stretch（宽撑满单列）。
        void AddRow(IVirtualView view)
        {
            root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow((BindableObject)view, nextRow++);
            root.Children.Add(view);
        }

        // 把子视图摆进某个格。抽出来是因为本页要摆的位置很多，
        // 而 Grid.SetRow / SetColumn 都要求 BindableObject（IVirtualView 上没这两个方法）。
        static void Place(Grid grid, IVirtualView view, int row, int column)
        {
            Grid.SetRow((BindableObject)view, row);
            Grid.SetColumn((BindableObject)view, column);
            grid.Children.Add(view);
        }

        // —— 第 0 行：标题 ——
        AddRow(Caption("MessageBox · 系统消息框（主桥直接提供，不需要子桥）"));

        // ==================================================================
        //  第 1 行：按钮组合（四个按钮 = 四份配置，互斥）
        // ==================================================================
        //
        // ★ 按钮组合是本契约里**唯一会改变"用户能怎么回答"**的配置项，
        //   其余五项都只是外观或文本。所以它单独占一行。
        //   WinUI 的 ContentDialog 恰好有 3 个槽位（Primary / Secondary / Close），
        //   与 YesNoCancel 一一对应 —— 够用，但不宽裕（所以契约没有第四档，见 MessageBoxButtons）。
        var buttonRow = new Grid { ColumnSpacing = Spacing, Background = null };
        buttonRow.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < 4; i++)
            buttonRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        _buttonsOk.Click += (_, _) => ApplyButtons(MessageBoxButtons.Ok);
        _buttonsOkCancel.Click += (_, _) => ApplyButtons(MessageBoxButtons.OkCancel);
        _buttonsYesNo.Click += (_, _) => ApplyButtons(MessageBoxButtons.YesNo);
        _buttonsYesNoCancel.Click += (_, _) => ApplyButtons(MessageBoxButtons.YesNoCancel);

        Place(buttonRow, _buttonsOk, 0, 0);
        Place(buttonRow, _buttonsOkCancel, 0, 1);
        Place(buttonRow, _buttonsYesNo, 0, 2);
        Place(buttonRow, _buttonsYesNoCancel, 0, 3);
        AddRow(buttonRow);

        // ==================================================================
        //  第 2 行：七个配置开关（两排四列）
        //  ★ 2026-09-21 加第七个开关时**刻意加列而不是加行**：
        //    加一行要多 34 + 6 = 40 逻辑像素，而本页高度是算着给的（见构造函数里
        //    关于 150% 缩放与 1080p 的说明），再长就会把最下面的验收清单挤出去。
        //    列是 Star，多一列只是每个窄一点 —— 宽度本来就有富余。
        // ==================================================================
        var config = new Grid { ColumnSpacing = Spacing, RowSpacing = Spacing, Background = null };
        for (int i = 0; i < 4; i++)
            config.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        for (int i = 0; i < 2; i++)
            config.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        _toggleTitle.Click += (_, _) =>
        {
            _useTitle = !_useTitle;
            ApplyConfig();
        };

        _toggleDetail.Click += (_, _) =>
        {
            _useDetail = !_useDetail;
            ApplyConfig();
        };

        _cycleIcon.Click += (_, _) =>
        {
            _iconIndex = (_iconIndex + 1) % IconCycle.Length;
            ApplyConfig();
        };

        _cycleDefault.Click += (_, _) =>
        {
            _defaultIndex = (_defaultIndex + 1) % DefaultCycle.Length;
            ApplyConfig();
        };

        _toggleOwner.Click += (_, _) =>
        {
            _passOwner = !_passOwner;
            Refresh();
        };

        // 正文清空 = 把"消息框可以没有正文"这条边界走一遍。
        // WinUI 的桥会把 Content 设成 null（空 ContentDialog 在平台上就是"没有正文区"），
        // 而不是留一个空字符串 —— 后者会让对话框里多出一块空白。
        _toggleMessage.Click += (_, _) =>
        {
            _useMessage = !_useMessage;
            ApplyConfig();
        };

        // ★ 按钮文案档位。切到"空串"那一档是本次加它的主要理由 ——
        //   桥若忘了把空串归一成"没给"，WinUI 上会得到一个按钮全没了的对话框
        //   （不抛、不报错，只是"看起来怪怪的"）。见 TextCycle 的注释。
        _cycleText.Click += (_, _) =>
        {
            _textIndex = (_textIndex + 1) % TextCycle.Length;
            ApplyConfig();
        };

        Place(config, _toggleTitle, 0, 0);
        Place(config, _toggleDetail, 0, 1);
        Place(config, _cycleIcon, 0, 2);
        Place(config, _cycleDefault, 0, 3);
        Place(config, _toggleOwner, 1, 0);
        Place(config, _toggleMessage, 1, 1);
        Place(config, _cycleText, 1, 2);
        AddRow(config);

        // ==================================================================
        //  第 3 行：呈现动作
        // ==================================================================
        var actions = new Grid { ColumnSpacing = Spacing, Background = null };
        actions.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < 4; i++)
            actions.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        _actShow.Click += async (_, _) => await ShowOnceAsync();

        // 验收第 ④ 条：同一个实例连续呈现两次。ContentDialog 在桥侧被复用，
        // 所以第二次照常能弹 —— 但要盯住"按钮文案有没有跟着当前配置走"：
        // 复用最容易出的问题就是上一次的文案残留（槽位没清干净）。
        _actTwice.Click += async (_, _) =>
        {
            var first = await _box.ShowAsync(ResolveOwner());
            Log($"第1次={Describe(first)}");

            var second = await _box.ShowAsync(ResolveOwner());
            Log($"第2次={Describe(second)}");

            _resultReadout.Content = Short(
                $"连续两次 → 第1次 {Describe(first)} / 第2次 {Describe(second)}");
        };

        // 重入护栏：同一实例不允许并发呈现，正在呈现时再次调用**返回 null**（不是"取消"）。
        //
        // 为什么用后台线程双发：UI 线程上模态对话框会阻塞到它关闭，
        // 从按钮处理器里根本发不出第二次。而后台线程两次调用都会经 IMxuiDispatcher
        // 投到 UI 线程 —— 第一次真的弹出（UI 线程停在平台的消息循环里），
        // 排在后面的那一次被桥里的 _isShowing 挡下，于是拿到 null。
        // 这一步**能被观察到**，才是这条护栏的意义。
        //
        // ⚠️ 这条也顺手把"null 的三种含义"摆在一起了：平台不支持 / 这次起不来 / 重入被挡。
        //    区分它们只能靠 IsSupported（前者）与"这次是不是并发"（后者）。
        _actReenter.Click += async (_, _) =>
        {
            var first = Task.Run(() => _box.ShowAsync(ResolveOwner()));
            var second = Task.Run(() => _box.ShowAsync(ResolveOwner()));

            var results = await Task.WhenAll(first, second).ConfigureAwait(true);

            _resultReadout.Content = Short(
                $"后台双发 → [{Describe(results[0])}] / [{Describe(results[1])}]（其中一次应为 null）");
        };

        // 静态糖：一条文案弹一个「确定」，省掉 new 与 Dispose。
        //
        // ⚠️ 它内部的临时对象**在 Task 完成之后才释放**，这一点在本页**观察不到**
        //    （对象在糖内部，本页拿不到）—— 它由契约测试
        //    `静态糖必须在Task完成之后才释放临时对象` 锁住（那边靠临时换掉
        //    ViewHandlerProvider 来观察 DisconnectHandler）。
        //    本页能验的只有"它确实能弹、结果照常三态"。
        _actSugar.Click += async (_, _) =>
        {
            var result = await MessageBox.ShowAsync("保存成功", ResolveOwner());
            Log($"静态糖={Describe(result)}");
            _resultReadout.Content = Short($"静态糖（Buttons=Ok）→ {Describe(result)}");
        };

        Place(actions, _actShow, 0, 0);
        Place(actions, _actTwice, 0, 1);
        Place(actions, _actReenter, 0, 2);
        Place(actions, _actSugar, 0, 3);
        AddRow(actions);

        // ==================================================================
        //  第 4 行：回显（四行"标签 + 值"）
        // ==================================================================
        var readouts = new Grid { ColumnSpacing = Spacing, RowSpacing = 2d, Background = null };

        // 标签列显式给宽：Auto 列量 Button 会得到 0（按钮文字不参与测量），见 LabelWidth。
        readouts.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Pixels(LabelWidth)));
        readouts.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        int readoutRow = 0;
        void AddReadout(string label, Button value)
        {
            readouts.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Place(readouts, Caption(label, ReadoutHeight), readoutRow, 0);
            Place(readouts, value, readoutRow, 1);
            readoutRow++;
        }

        AddReadout("能力", _supportReadout);
        AddReadout("配置", _configReadout);
        AddReadout("结果", _resultReadout);
        AddReadout("顺序", _sequenceReadout);
        AddRow(readouts);

        // ==================================================================
        //  第 5 行：实机验收清单（本页存在的理由，写在自己脸上）
        // ==================================================================
        AddRow(Caption("实机验收清单（按顺序点一遍）", ReadoutHeight));
        AddRow(Caption("① 用 OkCancel：按「取消」按钮 → 结果必须是 Cancel（一次明确的拒绝）", ReadoutHeight));
        AddRow(Caption("② 再用 OkCancel：按 Esc（或点对话框外部）→ 结果必须是 None。① 与 ② 必须不同 ← 本页第一要务", ReadoutHeight));
        AddRow(Caption("③ 切 Ok：对话框上不能出现取消按钮（隐藏靠把文案设成空串）；切回 OkCancel 必须重新出现", ReadoutHeight));
        AddRow(Caption("④ ★ 文案切「自定义」→ 按钮上应出现「保存 / 不保存」；切「空串★」→ 按钮必须照常出现（桥把空串当归一），绝不能一个按钮都没有", ReadoutHeight));
        AddRow(Caption("⑤ 连续呈现两次：第二次的按钮文案必须跟着当前配置，不能残留上一次的", ReadoutHeight));
        AddRow(Caption("⑥ 后台双发：其中一次必须是 null（重入护栏），不是 Cancel、也不是 None", ReadoutHeight));
        AddRow(Caption("⑦ 静态糖能弹（只有「确定」一个按钮）；它内部的临时对象何时释放由契约测试锁住，本页看不到", ReadoutHeight));
        AddRow(Caption("⑧ owner 传本窗口 → 主窗口在对话框期间必须变灰；切「传 null」再对比一次", ReadoutHeight));
        AddRow(Caption("⑨ Detail 打开 → 正文多一段（WinUI 是追加，不是独立次级槽位）；Icon 切换 → 外观不变是**预期**（空映射，刻意不兜底）", ReadoutHeight));

        // ==================================================================
        //  ★ 把根视图挂上窗口 —— 少了这一行，窗口照常起来、底色照常画出来，
        //    但客户区**一片空白**（没有任何子控件被创建），而且不报任何错。
        //    FileDialogWindow 第一版就漏了这一行，是实机抓图 + 枚举子窗口
        //    （child hwnd count = 0）才定位到的：编译干净、标题正确、背景色正确，唯独内容是空的。
        // ==================================================================
        Content = root;

        // ==================================================================
        //  初始状态
        // ==================================================================

        // 能力位在**构造期**就能问：IsSupported 问的是"handler 有没有实现能力接口"，
        // 与"这次呈现起不起得来"无关。它是"主桥有没有登记 IMessageBox"的可读答案。
        _supportReadout.Content =
            $"IsSupported = {_box.IsSupported}（handler 是否实现 IMessageBoxPresenter）";

        Refresh();
    }

    /// <summary>正文开关。见构造函数里的说明。</summary>
    bool _useMessage = true;

    /// <summary>
    /// 交给 <c>ShowAsync</c> 的宿主。<b>本窗口本身就是合法的 <see cref="IVirtualView"/></b> ——
    /// 见类注释第 ③ 条：契约里的 owner 是"归属提示"，不是"某个平台特有的宿主对象"，
    /// 解析成窗口 / Activity / ViewController 是各桥的责任。
    /// </summary>
    IVirtualView? ResolveOwner() => _passOwner ? this : null;

    /// <summary>切按钮组合。<b>切完要把默认按钮重新夹一遍</b> —— 见 <see cref="ApplyConfig"/>。</summary>
    void ApplyButtons(MessageBoxButtons buttons)
    {
        _box.Buttons = buttons;
        ApplyConfig();
    }

    /// <summary>
    /// 把示例的开关状态写进 <see cref="_box"/>，然后刷新文案。
    ///
    /// <para>
    /// <b>★ 顺序上有一件事必须做对</b>：<see cref="MessageBox.DefaultResult"/> 的取值
    /// 必须落在 <see cref="MessageBox.Buttons"/> 给定的集合里。切按钮组合之后，
    /// 上一次选的默认按钮可能<b>已经不相符了</b>（例如从 YesNoCancel 切到 Ok，
    /// 而默认按钮还停在 <see cref="MessageBoxResult.Yes"/>）。
    /// 契约对这种情况的要求是桥<b>静默按平台默认处理</b>，所以本页不"修"它 ——
    /// 但要让它<b>看得见</b>：配置摘要里会把"当前默认按钮"与"是否相符"一起打出来。
    /// </para>
    /// </summary>
    void ApplyConfig()
    {
        _box.Title = _useTitle ? "Mxui 消息框示例" : null;
        _box.Message = _useMessage ? "要保存对「文档1」的更改吗？" : null;
        _box.Detail = _useDetail ? "如果不保存，更改将丢失。" : null;
        _box.Icon = IconCycle[_iconIndex];
        _box.DefaultResult = DefaultCycle[_defaultIndex];

        // ★ 四个按钮文案照档位原样写进去，**本页刻意不做任何归一**。
        //   "null 与空串都按没给处理"是**桥的责任**（契约里写死的约定）——
        //   示例页要是自己先归一了，桥漏掉这一步就永远验不出来。
        //   尤其"空串"那一档，本页要的就是把空串原样送到桥手上。
        var text = TextCycle[_textIndex];
        _box.OkText = text.Ok;
        _box.CancelText = text.Cancel;
        _box.YesText = text.Yes;
        _box.NoText = text.No;

        Refresh();
    }

    /// <summary>把开关状态刷成按钮文案，并重算配置摘要。</summary>
    void Refresh()
    {
        _buttonsOk.Content = Mark(_box.Buttons == MessageBoxButtons.Ok) + "确定 Ok";
        _buttonsOkCancel.Content = Mark(_box.Buttons == MessageBoxButtons.OkCancel) + "确定/取消 OkCancel";
        _buttonsYesNo.Content = Mark(_box.Buttons == MessageBoxButtons.YesNo) + "是/否 YesNo";
        _buttonsYesNoCancel.Content = Mark(_box.Buttons == MessageBoxButtons.YesNoCancel) + "是/否/取消 YesNoCancel";

        _toggleTitle.Content = $"标题 Title：{(_useTitle ? "有" : "null")}";
        _toggleDetail.Content = $"次级 Detail：{(_useDetail ? "有" : "null")}";
        _cycleIcon.Content = $"图标 Icon：{_box.Icon}";
        _cycleDefault.Content = $"默认按钮：{_box.DefaultResult}{(_box.DefaultResult == MessageBoxResult.None ? "（不干预）" : "")}";
        _toggleOwner.Content = $"owner：{(_passOwner ? "传本窗口" : "传 null")}";
        _toggleMessage.Content = $"正文 Message：{(_useMessage ? "有" : "null")}";
        _cycleText.Content = $"按钮文案：{TextCycle[_textIndex].Tag}";

        // 摘要刻意用短名：按钮文字不参与测量，长了会被平台裁掉，而本行要看的是**全部**字段。
        // 文案那一项只放**档位标签**（"兜底 / 自定义 / 英文 / 空串★ / 超长★"）：
        // 放真实文案的话，"超长"那一档会把后面的"默认按钮是否相符"整个挤掉。
        _configReadout.Content = Short(
            $"Buttons={_box.Buttons} Icon={_box.Icon} 默认={_box.DefaultResult} 文案={TextCycle[_textIndex].Tag}"
            + $" owner={(_passOwner ? "窗口" : "null")}"
            + $" 标题={(_useTitle ? "有" : "无")} 正文={(_useMessage ? "有" : "无")}"
            + $" Detail={(_useDetail ? "有" : "无")}"
            + (IsDefaultConsistent() ? "" : " ⚠默认按钮与按钮组合不相符（桥会静默按平台默认处理）"));
    }

    /// <summary>
    /// 当前 <see cref="MessageBox.DefaultResult"/> 是否落在 <see cref="MessageBox.Buttons"/> 的集合里。
    /// <see cref="MessageBoxResult.None"/> 恒算相符（它的语义就是"不干预"）。
    ///
    /// <para>
    /// 本方法<b>只是给回显用的</b>，不参与任何"修正" —— 契约要求桥静默降级，
    /// 示例这边也不该偷偷替用户改值，否则就验不出桥有没有守住那条规则了。
    /// </para>
    /// </summary>
    bool IsDefaultConsistent() => _box.DefaultResult switch
    {
        MessageBoxResult.None => true,
        MessageBoxResult.Ok => _box.Buttons is MessageBoxButtons.Ok or MessageBoxButtons.OkCancel,
        MessageBoxResult.Cancel => _box.Buttons is MessageBoxButtons.OkCancel or MessageBoxButtons.YesNoCancel,
        MessageBoxResult.Yes => _box.Buttons is MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel,
        MessageBoxResult.No => _box.Buttons is MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel,
        _ => true,
    };

    /// <summary>呈现一次并回填全部回显。</summary>
    async Task ShowOnceAsync()
    {
        var result = await _box.ShowAsync(ResolveOwner());
        Log($"呈现={Describe(result)}");
        _resultReadout.Content = Short($"呈现一次 → {Describe(result)}");
    }

    /// <summary>把一条记录写进"顺序"行（只留最近几条）。</summary>
    void Log(string text)
    {
        _sequence.Add(text);
        if (_sequence.Count > SequenceKeep) _sequence.RemoveAt(0);
        _sequenceReadout.Content = Short(string.Join(" → ", _sequence));
    }

    /// <summary>
    /// 把三态结果翻成人话。<b>三条出路各有各的词</b>，这正是契约要把它们分开的原因 ——
    /// <c>null</c> 是"没拿到结果"（平台不支持 / 这次起不来 / 重入被挡），
    /// <see cref="MessageBoxResult.None"/> 是"关了但没有按钮语义"，
    /// 其余是"用户按了某个按钮"。
    ///
    /// <para>
    /// ★ <b><c>Cancel</c> 与 <c>None</c> 的措辞必须一眼分得开</b> ——
    /// 本页的验收第 ①②条就靠这一行读数。两个都写成"取消"的话，这一页就白做了。
    /// </para>
    /// </summary>
    static string Describe(MessageBoxResult? result) => result switch
    {
        null => "null（没拿到结果：平台不支持 / 这次起不来 / 重入被挡）",
        MessageBoxResult.None => "None（关了但没有按钮语义：Esc / 返回键 / 点外部）",
        MessageBoxResult.Ok => "Ok（按了确定）",
        MessageBoxResult.Cancel => "Cancel（按了取消按钮）",
        MessageBoxResult.Yes => "Yes（按了是）",
        MessageBoxResult.No => "No（按了否）",
        _ => result.Value.ToString(),
    };

    /// <summary>开关记号。</summary>
    static string Mark(bool on) => on ? "● " : "○ ";

    /// <summary>
    /// 截短用于显示。见 <see cref="MaxReadoutChars"/> —— <b>按钮文字不参与测量</b>，
    /// 超长的文本不会换行、也不会撑大自己，平台会直接裁掉。
    /// </summary>
    static string Short(string? text)
    {
        if (text is null || text.Length == 0) return "（空）";
        return text.Length <= MaxReadoutChars ? text : text.Substring(0, MaxReadoutChars) + "…";
    }

    /// <summary>
    /// 造一条说明 / 标签文字。⚠️ 框架还没有文字元素，只能借 <see cref="Button"/> 当标签用
    /// —— 与 <see cref="FileDialogWindow"/> / WebView 示例 同一手法。
    ///
    /// <para>
    /// 不订阅 Click。<b>宽度由父 Grid 的槽位决定</b>（撑满 / 或显式像素列），
    /// 不能指望它"按文字自己撑开" —— 按钮文字不参与测量。
    /// </para>
    /// </summary>
    static Button Caption(string text, double height = 35d) => new() { Content = text, Height = height };
}
