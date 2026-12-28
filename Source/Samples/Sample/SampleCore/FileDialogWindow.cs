using System.IO;
using System.Threading.Tasks;

using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;

namespace SampleCore;

/// <summary>
/// 文件对话框（<see cref="OpenFileDialog"/>）的使用示例 —— <b>把契约的每一条出路都走一遍</b>，
/// 供实机人工验收用。
///
/// <para>
/// <b>① 本页与 WebView 示例 最大的不同：不需要子桥</b>。
/// WebView 的原生载体（<c>WebView2</c>）来自主桥 TFM 之外的包，所以拆成了独立子桥，
/// 宿主必须显式 <c>.Use(() =&gt; new WebViewHandlerProvider())</c>，少写一行就
/// <c>new WebView()</c> 直接抛。而文件对话框的三个原生入口
/// （<c>OpenFileDialog</c> / <c>FolderBrowserDialog</c> / <c>SaveFileDialog</c>）
/// <b>全在 <c>System.Windows.Forms</c> 内</b>，于是它由主桥
/// <c>Mxui.WinForms.ViewHandlerProvider</c> 直接登记，宿主一行都不用加。
/// 这就是选择依据（"原生载体是否来自主桥 TFM 之外的包"）的实际后果。
/// </para>
///
/// <para>
/// <b>② 本页版的版式假设</b>：文件对话框<b>不进视觉树</b>（它是"虚拟对象"档，
/// 继承 <see cref="MxObject"/> 而不是 <see cref="View"/>），所以本页没有"被演示的控件"，
/// 只有一屏<b>仪表 + 遥控器</b>。它与 <see cref="MainWindow"/> / <see cref="ScrollViewerMainWindow"/>
/// 的"内容大于盒子"完全不同 —— 那些页面在演布局，本页在演一次交互的结果。
/// 每一行都是 Auto 行（不需要 Star 行：没有任何东西要"填满剩余高度"）。
/// </para>
///
/// <para>
/// <b>③ <c>owner</c> 是"归属提示"，不是"宿主对象"</b>（契约里定的语义）。
/// 本页把它做成一个开关，因为这两条路的<b>可观察差异</b>正是验收清单的第 ⑦ 条：
/// <list type="bullet">
/// <item>传本窗口 → WinForms 桥用 <c>FindForm()</c> 解析出顶层窗口当 owner，
/// 对话框弹出期间<b>主窗口变灰不可点</b>（模态归属正确）；</item>
/// <item>传 <c>null</c> → 退回"无宿主的模态呈现"。对话框照常弹出，
/// 但归属关系不由本框架保证。</item>
/// </list>
/// 注意 <see cref="Window"/> 本身就是符合契约的 <see cref="IVirtualView"/> ——
/// 传"本窗口"不是特殊照顾，就是把手上的那个视图原样交出去。
/// </para>
///
/// <para>
/// <b>④ ⚠️ 本示例只能跑在已实现 <see cref="IFileDialog"/> 的桥上</b>（当前只有 WinForms）。
/// <c>new OpenFileDialog()</c> 在<b>构造期</b>就向 Provider 要 handler，而
/// <c>MxObject</c> 对"没有 handler"的处理是<b>抛</b> —— 所以在没有桥的平台上，
/// 本页连构造都过不去。因此 <see cref="MxuiApp"/> 在选到本页时会先探测
/// "这个类型解析得到 handler 吗"，得不到就退回综合示例
/// （与 WebView 页同一手法，理由见那里的说明）。
/// </para>
///
/// <para>
/// <b>⑤ 一条给将来踩坑的人留的记号</b>：本页用的是全限定名之外的裸名
/// <c>OpenFileDialog</c>，而 SampleCore 是 <c>net10.0</c> 库、<b>不引用 WinForms</b>，
/// 所以这里不会触发 <c>CS0104</c>。但 WinForms <b>应用</b> 代码（通常必须写
/// <c>using System.Windows.Forms;</c>）里裸名会与
/// <c>System.Windows.Forms.OpenFileDialog</c> 撞车 —— 这是已知的老问题。
/// </para>
/// </summary>
internal class FileDialogWindow : Window
{
    // ==================== 版式常量 ====================

    /// <summary>按钮行高。桌面鼠标目标。</summary>
    const double ButtonHeight = 34d;

    /// <summary>行 / 列间距。</summary>
    const double Spacing = 6d;

    /// <summary>页边距。</summary>
    const double PagePadding = 10d;

    /// <summary>回显行高。刻意窄 —— 回显行不参与交互，只是"看"。</summary>
    const double ReadoutHeight = 26d;

    /// <summary>
    /// 回显里"标签"那一列的宽。<b>必须显式给</b>：标签本身是 <see cref="Button"/>，
    /// 而按钮文字<b>不参与测量</b> ⇒ <c>Auto</c> 列量出来是 0，标签会整个消失。
    /// 这与 <see cref="ScrollViewerMainWindow"/> 里"∞ 约束下必须显式给宽"是同一类陷阱。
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
    /// <see cref="OpenFileDialog"/> 本体。<b>整页只有这一个"被演示对象"</b>，
    /// 其余控件全是它的仪表与遥控器。
    ///
    /// <para>
    /// ★ 它在<b>字段初始化器</b>里就被构造出来了，也就是在窗口构造的最开始 ——
    /// 所以"本平台有没有 <see cref="IFileDialog"/> 的 handler"在<b>这一行</b>就决定成败。
    /// 见类注释第 ④ 条（探针在 <see cref="MxuiApp"/> 里）。
    /// </para>
    ///
    /// <para>
    /// ★ <b>整个示例只 <c>new</c> 这一个实例、反复用它呈现</b>，这是刻意的：
    /// 验收清单第 ⑥ 条要的就是"同一个实例能不能被反复呈现"，
    /// 每按一次就新建一个对象的话，那条问题就被掩盖过去了。
    /// </para>
    /// </summary>
    readonly OpenFileDialog _dialog = new();

    /// <summary>上一次成功选中过的第一项 —— 供"再读一次"重开流（验 <c>OpenReadAsync</c> 可重复）。</summary>
    PickedFile? _lastPicked;

    // ==================== 示例自己的开关（都不是框架的东西） ====================

    /// <summary>抽象起始位置的轮转档位。<see cref="FilePickerLocation.Unspecified"/> 放在第一位，好切回"不干预"。</summary>
    static readonly FilePickerLocation[] LocationCycle =
    {
        FilePickerLocation.Unspecified,
        FilePickerLocation.Pictures,
        FilePickerLocation.Documents,
        FilePickerLocation.Desktop,
        FilePickerLocation.Downloads,
        FilePickerLocation.Computer,
    };

    int _locationIndex = 1;

    FilterPreset _filter = FilterPreset.Images;

    /// <summary>是否把本窗口当 <c>owner</c> 传出去。见类注释第 ③ 条。</summary>
    bool _passOwner = true;

    FilePickerViewMode _viewMode = FilePickerViewMode.List;

    bool _commitButtonText;

    /// <summary>顺序调用的记录（只留最近 <see cref="SequenceKeep"/> 条）。</summary>
    readonly List<string> _sequence = new();

    // ==================== 回显控件（是字段而不是局部变量：多个更新函数都要写它们） ====================

    readonly Button _supportReadout = new() { Content = "（探测中）", Height = ReadoutHeight };
    readonly Button _configReadout = new() { Content = "（尚未刷新）", Height = ReadoutHeight };
    readonly Button _resultReadout = new() { Content = "（还没呈现过）", Height = ReadoutHeight };
    readonly Button _filesReadout = new() { Content = "（没有选中项）", Height = ReadoutHeight };
    readonly Button _contentReadout = new() { Content = "（没有可读的项）", Height = ReadoutHeight };
    readonly Button _sequenceReadout = new() { Content = "（还没调用过）", Height = ReadoutHeight };

    // ==================== 遥控器 ====================

    readonly Button _modeOpen = new() { Height = ButtonHeight };
    readonly Button _modeFolder = new() { Height = ButtonHeight };
    readonly Button _modeSave = new() { Height = ButtonHeight };

    readonly Button _toggleMultiple = new() { Height = ButtonHeight };
    readonly Button _toggleFilters = new() { Height = ButtonHeight };
    readonly Button _toggleLocation = new() { Height = ButtonHeight };
    readonly Button _toggleOwner = new() { Height = ButtonHeight };
    readonly Button _toggleViewMode = new() { Height = ButtonHeight };
    readonly Button _toggleCommitText = new() { Height = ButtonHeight };

    readonly Button _actShow = new() { Content = "呈现一次 ShowAsync()", Height = ButtonHeight };
    readonly Button _actTwice = new() { Content = "连续呈现两次", Height = ButtonHeight };
    readonly Button _actReenter = new() { Content = "后台双发（重入）", Height = ButtonHeight };
    readonly Button _actReadAgain = new() { Content = "再读一次第一个文件", Height = ButtonHeight };
    readonly Button _actSave = new() { Content = "提交示例文本（Save）", Height = ButtonHeight };

    public FileDialogWindow()
    {
        Title = "Mxui FileDialog";
        ShowInTaskbar = true;
        Width = 1000;
        // 高度按"内容正好装下"给：全部 Auto 行量出来约 690 逻辑像素（含内边距）。
        // 刻意不留大块空白 —— 本页在 150% 缩放下 830 逻辑高会变成 1245 物理像素，
        // 在 1080p 的机器上直接顶出屏幕外（实机抓图时窗口底边跑到了 y=1283）。
        Height = 710;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;

        // 底色只给**窗口**一处，根 Grid 与所有内层容器一律 null ——
        // 于是"这块颜色是谁画的"只有一个答案。刻意不设 Backdrop：
        // 本页的主题是一次交互的结果，窗口特效只会多一个干扰项。
        Background = new SolidColorBrush(Colors.DarkGray);

        // ==================================================================
        //  初始配置：一次呈现能同时验掉多件事（多选 + 过滤器 + 抽象起点）
        // ==================================================================
        _dialog.Title = "Mxui 文件对话框示例";
        _dialog.AllowMultiple = true;
        ApplyFilterPreset();
        _dialog.SuggestedStartLocation = LocationCycle[_locationIndex];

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
        AddRow(Caption("FileDialog · 系统文件对话框（主桥直接提供，不需要子桥）"));

        // ==================================================================
        //  第 1 行：形态（三个按钮 = 三份配置，互斥）
        // ==================================================================
        //
        // ★ 形态在 WinForms 上不是"一个属性"，而是**换原生对象**
        //   （OpenFileDialog / FolderBrowserDialog / SaveFileDialog 三个互不继承的类）。
        //   桥侧为此把其余配置全部重放一遍 —— 所以本页要专门验"切形态之后配置还在不在"：
        //   先设标题与过滤器，再切到 Save，看看保存对话框上还有没有它们。
        var modeRow = new Grid { ColumnSpacing = Spacing, Background = null };
        modeRow.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < 4; i++)
            modeRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        _modeOpen.Click += (_, _) => ApplyMode(FileDialogMode.Open);
        _modeFolder.Click += (_, _) => ApplyMode(FileDialogMode.SelectFolder);
        _modeSave.Click += (_, _) => ApplyMode(FileDialogMode.Save);

        Place(modeRow, _modeOpen, 0, 0);
        Place(modeRow, _modeFolder, 0, 1);
        Place(modeRow, _modeSave, 0, 2);
        Place(modeRow, Caption("形态 = 换原生对象，其余配置由桥重放", ButtonHeight), 0, 3);
        AddRow(modeRow);

        // ==================================================================
        //  第 2 行：六个配置开关（两排三列）+ 注释
        // ==================================================================
        var config = new Grid { ColumnSpacing = Spacing, RowSpacing = Spacing, Background = null };
        for (int i = 0; i < 3; i++)
            config.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
        for (int i = 0; i < 3; i++)
            config.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        _toggleMultiple.Click += (_, _) =>
        {
            _dialog.AllowMultiple = !_dialog.AllowMultiple;
            Refresh();
        };

        _toggleFilters.Click += (_, _) =>
        {
            _filter = NextFilter(_filter);
            ApplyFilterPreset();
            Refresh();
        };

        _toggleLocation.Click += (_, _) =>
        {
            _locationIndex = (_locationIndex + 1) % LocationCycle.Length;
            _dialog.SuggestedStartLocation = LocationCycle[_locationIndex];
            Refresh();
        };

        _toggleOwner.Click += (_, _) =>
        {
            _passOwner = !_passOwner;
            Refresh();
        };

        _toggleViewMode.Click += (_, _) =>
        {
            _viewMode = _viewMode == FilePickerViewMode.List
                ? FilePickerViewMode.Thumbnail
                : FilePickerViewMode.List;
            _dialog.ViewMode = _viewMode;
            Refresh();
        };

        _toggleCommitText.Click += (_, _) =>
        {
            _commitButtonText = !_commitButtonText;
            _dialog.CommitButtonText = _commitButtonText ? "就用这个" : null;
            Refresh();
        };

        Place(config, _toggleMultiple, 0, 0);
        Place(config, _toggleFilters, 0, 1);
        Place(config, _toggleLocation, 0, 2);
        Place(config, _toggleOwner, 1, 0);
        Place(config, _toggleViewMode, 1, 1);
        Place(config, _toggleCommitText, 1, 2);

        // 这一行是**预期的无效果**，得写出来，否则会被当成漏了实现。
        var configNote = Caption(
            "视图模式 / 确认文案在 WinForms 上如实无落地位（设了没效果是预期，不是漏了）；选文件夹形态连标题都只有 Description 可落",
            ReadoutHeight);
        Grid.SetRow((BindableObject)configNote, 2);
        Grid.SetColumn((BindableObject)configNote, 0);
        Grid.SetColumnSpan((BindableObject)configNote, 3);
        config.Children.Add(configNote);
        AddRow(config);

        // ==================================================================
        //  第 3 行：呈现动作
        // ==================================================================
        var actions = new Grid { ColumnSpacing = Spacing, Background = null };
        actions.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < 5; i++)
            actions.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));

        _actShow.Click += async (_, _) => await ShowOnceAsync();

        // 验收第 ⑥ 条：同一个实例连续呈现两次。
        //
        // ★ 两条出路都要说清楚，因为它们在平台之间**真的不一样**：
        //   · 桌面桥（WinForms 的 CommonDialog）可以被反复 ShowDialog ⇒ 第二次照常能弹；
        //   · 浏览器**要求"每次打开选择器都要有新的用户手势"**（Chromium 的 transient
        //     activation 只活 5 秒），而这里第二次调用发生在上一次的 await 之后 ——
        //     用户在第一个对话框里挑文件花掉的时间早就超过 5 秒，于是浏览器拒绝打开，
        //     桥如实返回 null。**这不是桥的缺陷，是浏览器的硬限制**：它不给
        //     "凭代码凭空打开第二次"这条路。
        //   所以本按钮在 Wasm 上的正确结果是「第1次=选中 N 项 / 第2次=null」。
        //   想验"同一实例可反复呈现"，正确的做法是**再点一次本按钮**（那是一次新的手势）。
        _actTwice.Click += async (_, _) =>
        {
            var first = await _dialog.ShowAsync(ResolveOwner());
            Log($"第1次={Describe(first)}");

            var second = await _dialog.ShowAsync(ResolveOwner());
            Log($"第2次={Describe(second)}");

            _resultReadout.Content = Short(
                $"连续两次 → 第1次 {Describe(first)} / 第2次 {Describe(second)}"
                + (second is null
                    ? "（第二次没拿到结果：浏览器要求每次打开选择器都要有新的用户手势）"
                    : string.Empty));

            await ReportFilesAsync(second ?? first);
        };

        // 重入护栏：同一实例不允许并发呈现，正在呈现时再次调用**返回 null**（不是"取消"）。
        //
        // 为什么用后台线程双发：UI 线程上 ShowDialog 会阻塞到对话框关闭，
        // 从按钮处理器里根本发不出第二次。而后台线程两次调用都会经 IMxuiDispatcher
        // 投到 UI 线程 —— 第一次真的弹出（UI 线程停在 ShowDialog 里泵消息），
        // 排在后面的那一次被桥里的 _isShowing 挡下，于是拿到 null。
        // 这一步**能被观察到**，才是这条护栏的意义。
        _actReenter.Click += async (_, _) =>
        {
            var first = Task.Run(() => _dialog.ShowAsync(ResolveOwner()));
            var second = Task.Run(() => _dialog.ShowAsync(ResolveOwner()));

            var results = await Task.WhenAll(first, second).ConfigureAwait(true);

            _resultReadout.Content = Short(
                $"后台双发 → [{Describe(results[0])}] / [{Describe(results[1])}]（其中一次应为 null）");

            var picked = results.FirstOrDefault(result => result is { IsCanceled: false });
            await ReportFilesAsync(picked);
        };

        // 验收第 ② 条：OpenReadAsync 必须可重复调用（契约要求每次返回一条**新**流）。
        // 每次按下都重新开一次，读得出内容才说明"流不是一次性的"。
        _actReadAgain.Click += async (_, _) =>
        {
            if (_lastPicked is null)
            {
                _contentReadout.Content = "内容：先成功选一个文件，再按这个按钮";
                return;
            }

            await ReadAsync(_lastPicked, "再读");
        };

        Place(actions, _actShow, 0, 0);
        Place(actions, _actTwice, 0, 1);
        Place(actions, _actReenter, 0, 2);
        Place(actions, _actReadAgain, 0, 3);
        AddRow(actions);

        _actSave.Click += async (_, _) =>
        {
            var file = _lastPicked;
            if (file is null || !file.CanSave)
            {
                _contentReadout.Content = "保存：先用 Save 选择目标（Open/文件夹不推断写入权限）";
                return;
            }
            if (!_actSave.IsEnabled) return;
            _actSave.IsEnabled = false;
            try
            {
                using var source = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("Mxui shared FileDialog sample\n真实内容保存 / UTF-8\n"));
                var saved = await file.SaveAsync(source);
                _contentReadout.Content = Short($"保存：{saved.Status} {saved.Error?.Message}"
                    + (saved.Status == PickedFileSaveStatus.DownloadRequested ? "（仅请求浏览器下载，未确认落盘）" : string.Empty));
                Log($"保存={saved.Status}");
            }
            finally { _actSave.IsEnabled = true; }
        };
        Place(actions, _actSave, 0, 4);

        // ==================================================================
        //  第 4 行：回显（六行"标签 + 值"）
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
        AddReadout("选中", _filesReadout);
        AddReadout("内容", _contentReadout);
        AddReadout("顺序", _sequenceReadout);
        AddRow(readouts);

        // ==================================================================
        //  第 5 行：实机验收清单（本页存在的理由，写在自己脸上）
        // ==================================================================
        AddRow(Caption("实机验收清单（按顺序点一遍）", ReadoutHeight));
        AddRow(Caption("① 三种形态都要真的弹出来；② 选中后按「再读一次」两遍都读得出内容", ReadoutHeight));
        AddRow(Caption("③ 取消 → 结果必须是「已取消（空列表）」，不是 null（null = 没这功能/这次起不来）", ReadoutHeight));
        AddRow(Caption("④ 多选开 → 框选多个，「选中」行要列出全部文件名", ReadoutHeight));
        AddRow(Caption("⑤ Save 后点击「提交示例文本」写入真实 UTF-8 内容；浏览器报告 DownloadRequested，原生选择器可能先创建空目标", ReadoutHeight));
        AddRow(Caption("⑥ 再点一次本按钮仍能弹（同一实例可复用）；「连续呈现两次」的第二次在 Wasm 上拿不到结果（浏览器要求每次打开都要有新的用户手势）", ReadoutHeight));
        AddRow(Caption("⑦ owner 传本窗口 → 主窗口在对话框期间必须变灰；切「传 null」再对比一次", ReadoutHeight));
        AddRow(Caption("⑧ 切到 Save 形态后看：标题与过滤器还在（桥在换对象时重放了全部配置）", ReadoutHeight));

        // ==================================================================
        //  ★ 把根视图挂上窗口 —— 少了这一行，窗口照常起来、底色照常画出来，
        //    但客户区**一片空白**（没有任何子控件被创建），而且不报任何错。
        //    本页第一版就漏了这一行，是实机抓图 + 枚举子窗口（child hwnd count = 0）
        //    才定位到的：编译干净、标题正确、背景色正确，唯独内容是空的。
        // ==================================================================
        Content = root;

        // ==================================================================
        //  初始状态
        // ==================================================================

        // 能力位在**构造期**就能问：IsSupported 问的是"handler 有没有实现能力接口"，
        // 与"这次呈现起不起得来"无关。它是"主桥有没有登记 IFileDialog"的可读答案。
        _supportReadout.Content = $"IsSupported = {_dialog.IsSupported}（handler 是否实现 IFileDialogPresenter）";

        Refresh();
    }

    /// <summary>
    /// 交给 <c>ShowAsync</c> 的宿主。<b>本窗口本身就是合法的 <see cref="IVirtualView"/></b> ——
    /// 见类注释第 ③ 条：契约里的 owner 是"归属提示"，不是"某个平台特有的宿主对象"，
    /// 解析成 Form / Activity / ViewController 是各桥的责任。
    /// </summary>
    IVirtualView? ResolveOwner() => _passOwner ? this : null;

    /// <summary>切形态。<c>SuggestedFileName</c> 只在保存模式下有落地位，所以顺手跟着切。</summary>
    void ApplyMode(FileDialogMode mode)
    {
        _dialog.Mode = mode;

        // 打开 / 选文件夹模式下用户选的是**已存在**的项，没有"建议一个新名字"这回事
        // （契约如此）。这里保留赋值也能工作，但会让人误以为它在打开模式下也生效，
        // 所以按模式清掉。
        _dialog.SuggestedFileName = mode == FileDialogMode.Save ? "mxui-新建文件.txt" : null;

        Refresh();
    }

    /// <summary>把开关状态刷成按钮文案，并重算配置摘要。</summary>
    void Refresh()
    {
        _modeOpen.Content = Mark(_dialog.Mode == FileDialogMode.Open) + "打开文件 Open";
        _modeFolder.Content = Mark(_dialog.Mode == FileDialogMode.SelectFolder) + "选择文件夹 SelectFolder";
        _modeSave.Content = Mark(_dialog.Mode == FileDialogMode.Save) + "保存文件 Save";

        _toggleMultiple.Content = $"多选 AllowMultiple：{( _dialog.AllowMultiple ? "开" : "关")}";
        _toggleFilters.Content = $"过滤器 Filters：{FilterLabel(_filter)}";
        _toggleLocation.Content = $"起始位置：{LocationCycle[_locationIndex]}";
        _toggleOwner.Content = $"owner：{(_passOwner ? "传本窗口" : "传 null")}";
        _toggleViewMode.Content = $"视图模式 ViewMode：{_viewMode}";
        _toggleCommitText.Content = $"确认文案 CommitButtonText：{(_commitButtonText ? "就用这个" : "平台默认")}";

        // 摘要刻意用短名：按钮文字不参与测量，长了会被平台裁掉，而本行要看的是**全部**字段。
        _configReadout.Content = Short(
            $"Mode={_dialog.Mode} 多选={(_dialog.AllowMultiple ? 1 : 0)}"
            + $" 过滤={FilterLabel(_filter)} 起点={LocationCycle[_locationIndex]}"
            + $" owner={(_passOwner ? "窗口" : "null")} 视图={_viewMode}"
            + $" 建议名={_dialog.SuggestedFileName ?? "无（仅 Save 有效）"}");
    }

    /// <summary>呈现一次并回填全部回显。</summary>
    async Task ShowOnceAsync()
    {
        var result = await _dialog.ShowAsync(ResolveOwner());
        Log($"呈现={Describe(result)}");
        _resultReadout.Content = Short($"呈现一次 → {Describe(result)}");
        await ReportFilesAsync(result);
    }

    /// <summary>
    /// 把结果里的选中项摊到"选中"行上，并**自动读第一项的内容** ——
    /// 那是"选完之后到底拿到了什么"的唯一直接证据。
    /// </summary>
    async Task ReportFilesAsync(FileDialogResult? result)
    {
        if (result is null || result.IsCanceled || result.Files.Count == 0)
        {
            _lastPicked = null;
            _filesReadout.Content = "选中：（没有选中项）";
            _contentReadout.Content = "内容：（没有可读的项）";
            return;
        }

        _lastPicked = result.Files[0];

        // 全部文件名都列出来（多选时这一行就是验收证据），首项另外给出 Path ——
        // Path 与 Name 分开的契约理由：Android / Wasm 没有路径但有文件名。
        var names = string.Join(" , ", result.Files.Select(file => file.Name));
        _filesReadout.Content = Short(
            $"{result.Files.Count} 项：[{names}] 首项 path=[{_lastPicked.Path ?? "null"}] CanSave={_lastPicked.CanSave}");

        await ReadAsync(_lastPicked, "首次读");
    }

    /// <summary>
    /// 开一条流读第一项。<b>每次调用都重新开一条新流</b>，这是契约对
    /// <see cref="PickedFile.OpenReadAsync"/> 的明文要求（可重复调用），
    /// 所以本方法可以被同一个 <see cref="PickedFile"/> 反复调到。
    /// </summary>
    async Task ReadAsync(PickedFile file, string tag)
    {
        Stream? stream;
        try
        {
            stream = await file.OpenReadAsync();
        }
        catch (Exception exception)
        {
            // 契约是"绝不抛"（返回的 Task 也不得以异常收场），所以这里要是真的抛了，
            // 那是一个**缺陷**，得让它显眼地留在屏幕上，而不是被安静吞掉。
            _contentReadout.Content = Short(
                $"内容：OpenReadAsync 抛了 {exception.GetType().Name} —— 违反「绝不抛」的契约");
            return;
        }

        if (stream is null)
        {
            // Save 模式下指向一个尚不存在的路径时，这就是**正确**答案
            // （契约里 null 的含义是"打不开"，不是"出错了"）。
            _contentReadout.Content = "内容：OpenReadAsync → null（打不开；Save 指向新建目标时这是正确答案）";
            return;
        }

        using (stream)
        {
            // 可定位的流能直接问长度；不可定位的（内容流）只能读到哪算哪。
            long? total = stream.CanSeek ? stream.Length : null;

            var head = new byte[16];
            int read = await stream.ReadAsync(head, 0, head.Length);

            // 头部按十六进制打：绝大多数文件的前 16 字节不是可打印文本，
            // 直接显示会变成一串问号或空框。"读出来了"这件事要看得见。
            _contentReadout.Content = Short(
                $"内容（{tag}）：读到 {read}/{head.Length} 字节"
                + (total is { } length ? $"，总长 {length}" : "，总长未知（流不可定位）")
                + $"，头部 {Convert.ToHexString(head, 0, read)}");
        }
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
    /// 空列表是"用户取消"，非空是"选中了"。
    /// </summary>
    static string Describe(FileDialogResult? result)
        => result is null
            ? "null（没拿到结果）"
            : result.IsCanceled
                ? "取消（空列表）"
                : $"选中 {result.Files.Count} 项";

    /// <summary>开关记号。</summary>
    static string Mark(bool on) => on ? "● " : "○ ";

    /// <summary>过滤器档位的按钮文案。</summary>
    static string FilterLabel(FilterPreset preset) => preset switch
    {
        FilterPreset.None => "空（不过滤）",
        FilterPreset.Images => "图片|*.png;*.jpg",
        FilterPreset.Text => "文本|*.txt",
        FilterPreset.MultiDotted => "压缩包|*.tar.gz",
        _ => "只要 image/png",
    };

    /// <summary>过滤器档位轮转。</summary>
    static FilterPreset NextFilter(FilterPreset preset) => preset switch
    {
        FilterPreset.None => FilterPreset.Images,
        FilterPreset.Images => FilterPreset.Text,
        FilterPreset.Text => FilterPreset.MultiDotted,
        FilterPreset.MultiDotted => FilterPreset.MimeOnly,
        _ => FilterPreset.None,
    };

    /// <summary>
    /// 把当前档位写进 <see cref="_dialog"/> 的过滤器集合。五个档位各演一件事：
    /// </summary>
    void ApplyFilterPreset()
    {
        var filters = _dialog.Filters;
        filters.Clear();

        switch (_filter)
        {
            case FilterPreset.None:
                // 集合本身为空 → 本平台落成空 Filter 串 → 平台行为是"显示所有文件"。
                // 刻意**不**拼 "|*.*" 这类畸形串（那会让过滤掉一切，比不过滤更糟）。
                break;

            case FilterPreset.Images:
                filters.Add(FileTypeFilter.FromExtensions("图片", ".png", ".jpg"));
                break;

            case FilterPreset.Text:
                // 扩展名刻意**不带点**：契约接受两种写法，补前导点是桥的责任。
                // 桥不补的话这里会拼出 `*txt` —— 一个匹配不到任何文件的模式，
                // 而症状是"过滤器一选就空了"，不是报错。
                filters.Add(FileTypeFilter.FromExtensions("文本", "txt"));
                break;

            case FilterPreset.MultiDotted:
                // 多后缀（".tar.gz"）要平台显式打开支持，否则会退化成 "*.gz"。
                // 桥只在真的出现多后缀时才碰那个开关，本档就是它的触发器。
                filters.Add(FileTypeFilter.FromExtensions("压缩包", ".tar.gz"));
                break;

            default:
                // 只有 MIME、没有扩展名 = **本平台表达不了**（WinForms 的过滤语法只认扩展名），
                // 桥会整条丢弃 —— 于是对话框的下拉里看不到这一条（等价于不过滤）。
                // 这是如实降级，不是漏了。
                var mimeOnly = new FileTypeFilter("只要 image/png（本平台表达不了）");
                mimeOnly.MimeTypes.Add("image/png");
                filters.Add(mimeOnly);
                break;
        }
    }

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
    /// —— 与 WebView 示例 / <see cref="ScrollViewerMainWindow"/> 同一手法。
    ///
    /// <para>
    /// 不订阅 Click。<b>宽度由父 Grid 的槽位决定</b>（撑满 / 或显式像素列），
    /// 不能指望它"按文字自己撑开" —— 按钮文字不参与测量。
    /// </para>
    /// </summary>
    static Button Caption(string text, double height = 28d) => new() { Content = text, Height = height };

    /// <summary>
    /// 过滤器档位。<b>示例自己的开关，不是框架的东西</b> —— 契约里只有
    /// <c>Filters</c> 集合，没有"预设"这回事。
    /// </summary>
    enum FilterPreset
    {
        /// <summary>一个都不加 = 不过滤。</summary>
        None,

        /// <summary>扩展名带点，两个后缀。</summary>
        Images,

        /// <summary>扩展名不带点 —— 验桥补前导点那一步。</summary>
        Text,

        /// <summary>多后缀 —— 验平台的多后缀开关被显式打开。</summary>
        MultiDotted,

        /// <summary>只有 MIME —— 验"本平台表达不了就整条丢弃"的如实降级。</summary>
        MimeOnly,
    }
}
