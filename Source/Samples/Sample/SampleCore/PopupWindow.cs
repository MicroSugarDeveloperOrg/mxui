using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;

namespace SampleCore;

/// <summary>
/// 浮层（<see cref="IPopup"/>）的实机验证载体。
///
/// <para>
/// <b>它验的是什么</b>：一轮运行要能看出下面这些事，每一件都对应契约里的一条：
/// <list type="number">
/// <item><b>浮层能打开</b> —— 点"下方"那颗按钮，按钮下面应浮出一个白色菜单块。</item>
/// <item><b>六个档位的方向对不对</b> —— 下方/上方/左侧/右侧应各在其位；
///       "居中"与"覆盖"在多数平台上会<b>降级</b>（macOS 与两个 GTK 只认四条边，
///       会退化为下方；WinUI 把居中交给系统挑）—— 降级是契约允许的，不是故障。</item>
/// <item><b>轻量关闭</b> —— <c>StaysOpen = false</c>（默认）时，点浮层外面或按 Esc
///       应让它消失；切到"保持打开"后则<b>只有</b>点浮层里的"关闭浮层"才关。</item>
/// <item><b>关闭事件回来了</b> —— 上面那颗"事件"读数应随每次打开/关闭递增。
///       若它不涨，说明桥接层没把关闭回报给 Core，
///       后果是 <see cref="IPopup.IsOpen"/> 卡在 true、浮层<b>第二次就打不开</b>。</item>
/// <item><b>内容由 Core 布局</b> —— 浮层里那颗"尺寸"读数应报出真实宽高而不是 0。
///       为 0 说明 Measure/Arrange 没跑到，内容会塌成一团。</item>
/// <item><b>能越出窗口边界</b> —— 把这个窗口拖到屏幕底边，再点最下面那颗锚点：
///       浮层应当翻到上方或探出窗口外，而不是被裁掉一截。</item>
/// <item><b>背景填充与背景材质</b> —— 切到"亚克力/云母"再开浮层，浮层内容应当透出
///       一层半透明材质；切回"无"则恢复不透明白底。**多数平台会静默无效果**
///       （只有原生浮层有独立合成目标的平台才做得到，见
///       <see cref="Popup.IsBackdropSupported"/>），这是契约允许的降级。</item>
/// <item><b>宿主描边能被去掉</b> —— GTK3 / GTK4 的原生 popover 由主题画一圈 1px 描边，
///       而内容根自己已经画了一圈 <c>Border</c>，于是那里会出现<b>第二圈线</b>。
///       第 ⑧ 颗开关切换它：默认"已去除"（各平台观感由此拉齐），切回"保留"可对照。
///       其余平台的原生浮层本来就不画描边，那颗开关会如实报出"本平台无"
///       而不是给一个点了没反应的假开关（见
///       <see cref="Popup.IsBorderToggleSupported"/>）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>关于"浮层背景色能不能透明"</b>：浮层要能越出宿主窗口（见第 6 条），平台就会把它
/// 放进<b>自己的顶层窗口</b>，而顶层窗口的逐像素透明在多数平台上做不到。
/// 本样例的浮层底色是<b>透明</b>（2026-09-18 起，用于实机测试）：
/// 预期 GTK3 / GTK4 / Wasm / Android 透出浮层后面的内容（GTK 需要合成器在跑）；
/// 其余平台会看到浮层窗口自己的底色或原生浮层的自带外观 —— 这是平台降级，不是故障。
/// 平台都能兑现的是较弱的"<b>半透明材质</b>"，这正是第 7 条要验的东西。
/// </para>
///
/// <para>
/// <b>为什么每颗锚点各配一个浮层</b>：这样六个档位可以<b>同时打开</b>摆在一起对照，
/// 比"一颗按钮切换档位"直观得多。代价是多几行构造代码，对验证来说划算。
/// </para>
///
/// <para>
/// <b>降级行为</b>：不支持的平台（本次尚未铺到移动端）上
/// <see cref="IPopup.IsPopupSupported"/> 返回 false，点按钮<b>什么都不发生</b>
/// （缺键不映射，绝不抛异常）。上面那颗"本平台支持浮层"的读数会如实报出来。
/// </para>
/// </summary>
public class PopupWindow : Window
{
    // 平台侧高级调整出口：SampleCore 是跨平台代码，不引用任何平台命名空间；
    // 各平台宿主若想对样例浮层做平台专属实验（如 WinForms 的色键透明 opt-in，
    // 见 Sample.Winforms/Program.cs），在入口处给这个委托赋值即可。
    // null = 不做任何平台调整。每个浮层造出来时调用一次（早于 Open）。
    // 赋值方在各平台宿主入口（跨工程），所以必须是 public；初始化为 null 以免 CS0649 误报。
    public static Action<Popup>? PlatformPopupTweaks = null;

    // —— 全局开关，由窗口底部的按钮切换 ——
    bool _staysOpen;
    bool _hasArrow = true;

    // 背景材质（亚克力 / 云母）。八平台只有一部分认这个开关，其余静默无效果 ——
    // 见 Popup.IsBackdropSupported 的说明。
    WindowBackdropKind _backdrop = WindowBackdropKind.None;

    // 宿主自己那圈描边的显隐。初值 true = 去掉（与 2026-09-18 起的观感一致）：
    // 内容根（见 BuildPopupContent 的 frame）自己画了一圈 Border，宿主再画一圈就是双线。
    // 八平台只有 GTK3 / GTK4 的原生 popover 有这回事，其余宿主本来就不画描边 ——
    // 见 Popup.IsBorderToggleSupported 的说明。
    bool _hidePopupBorder = true;

    // 事件计数：打开与关闭各计一次。这是"桥接层有没有把关闭回报给 Core"的探针 ——
    // 只涨 Opened 不涨 Closed 就意味着 IsOpen 会卡住（见类型注释第 4 条）。
    int _openedCount;
    int _closedCount;

    Button _supportReadout = null!;
    Button _statusReadout = null!;
    Button _eventReadout = null!;
    Button _borderButton = null!;

    public PopupWindow()
    {
        Title = "浮层（Popup）验证";
        Width = 720;
        Height = 620;
        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.CanResize;
        Backdrop = WindowBackdropKind.Mica;
        Background = null;

        var root = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 10,
            Padding = new Thickness(20),
            Background = null
            // ⚠️ Windows 当前是暗色主题时（AppsUseLightTheme=0）这条 Background = 浅灰
            // 会让 Button 的白色文字"贴"在浅灰背景上，肉眼几乎看不见 —— 不是框架 bug，
            // 是 WinUI 跟随 OS 主题、按钮文字色固定为白色。验证办法：把 Background 注释掉
            // 重新编一遍，看内容是否恢复（对照截图 `with_bg.png` / `without_bg.png`）。
            // 想要"浅色背景 + 黑字"的三条路：
            //   1. Windows 设置里关暗色模式；
            //   2. 把这里改成深色背景（与 OS 主题匹配）；
            //   3. 框架层加 `IWindow.RequestedTheme`，让应用强制 Light（待用户决策）。
            //Background = new SolidColorBrush(Color.FromArgb(255, 245, 246, 248)),
        };

        // —— 三行读数 ——
        //
        // 用 Button 当标签（框架还没有文字元素，与 MainWindow / TitleBarWindow 同一条惯例）。
        // 这些按钮不订阅 Click，是纯粹的"能显示一段字符串的控件"。
        //
        // ⚠️ **必须显式给 Width**：Core 量不出文字的宽（View.MeasureOverride 的默认实现
        // 就是"期望尺寸 = 用户设的 Width/Height"，平台的自然尺寸没有抽象进来），
        // 所以不写 Width 的 Button 量出来是 0。而 Stack 排布时
        // "子视图槽位 = 其 DesiredSize"、交叉轴对齐是 no-op（见 Stack.ArrangeOverride），
        // 于是它会真的被摆成 0 宽 —— GTK 侧的表现就是
        // `Gtk-WARNING: Negative content width (allocation 1)`，文字看不见。
        // 别指望 HorizontalAlignment 救场：它在 Stack 里不生效（Grid 里才生效）。
        _supportReadout = new Button
        {
            Content = "本平台支持浮层：（等待平台回写…）",
            Width = 420,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _statusReadout = new Button
        {
            Content = "状态：尚无浮层打开",
            Width = 420,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _eventReadout = new Button
        {
            Content = "事件：Opened 0 / Closed 0",
            Width = 420,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        root.Children.Add(_supportReadout);
        root.Children.Add(_statusReadout);
        root.Children.Add(_eventReadout);

        // —— 第一行锚点：四条边 ——
        // 下面四颗说明按钮同样必须给 Width，理由见上面三颗读数的注释。
        root.Children.Add(new Button
        {
            Content = "① 下方四个按钮各自开一个浮层，看方向对不对",
            Width = 560,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
        });
        root.Children.Add(BuildAnchorRow(
            ("下方", PopupPlacement.Bottom),
            ("上方", PopupPlacement.Top),
            ("左侧", PopupPlacement.Left),
            ("右侧", PopupPlacement.Right)));

        // —— 第二行锚点：两档可能被降级的 ——
        root.Children.Add(new Button
        {
            Content = "② 这两档多数平台会降级（macOS / GTK 只认四条边）",
            Width = 560,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
        });
        root.Children.Add(BuildAnchorRow(
            ("居中", PopupPlacement.Center),
            ("覆盖", PopupPlacement.Relative)));

        // —— 开关 ——
        root.Children.Add(new Button
        {
            Content = "③ 两个开关：切完再开一次浮层，看行为差别",
            Width = 560,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
        });

        var stayButton = new Button
        {
            Content = "StaysOpen：关（点外部会关）",
            Width = 250,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        stayButton.Click += (_, _) =>
        {
            _staysOpen = !_staysOpen;
            stayButton.Content = _staysOpen
                ? "StaysOpen：开（只能点浮层内部关闭）"
                : "StaysOpen：关（点外部会关）";
        };

        var arrowButton = new Button
        {
            Content = "HasArrow：开",
            Width = 250,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        arrowButton.Click += (_, _) =>
        {
            _hasArrow = !_hasArrow;
            arrowButton.Content = _hasArrow ? "HasArrow：开" : "HasArrow：关";
        };

        var switchRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        switchRow.Children.Add(stayButton);
        switchRow.Children.Add(arrowButton);
        root.Children.Add(switchRow);

        // 拆成三颗而不是一颗长按钮：Button 不能换行，而这段说明有 60 多个字，
        // 塞进一颗里必然超出窗口宽度被裁掉 —— 换行的能力框架还没有，只能靠拆。
        root.Children.Add(new Button
        {
            Content = "④ 切到'保持打开'后，点浮层外部不应关闭",
            Width = 560,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
        });
        root.Children.Add(new Button
        {
            Content = "⑤ 事件读数要随每次开关递增",
            Width = 560,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
        });
        root.Children.Add(new Button
        {
            Content = "⑥ 把窗口拖到屏幕底边再开浮层，应翻上去而不是被裁掉",
            Width = 560,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
        });

        // —— 背景材质（第三个开关）——
        //
        // 放在最末尾而不是塞进上面那行：三颗 250 宽的按钮会超出 720 的窗口宽度，
        // 而按钮不能换行（见下面"拆成三颗"那条注释），只能另起一行。
        root.Children.Add(new Button
        {
            Content = "⑦ 背景材质：切完再开一次浮层，看内容有没有透出材质",
            Width = 560,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
        });

        var backdropButton = new Button
        {
            Content = "背景材质：无",
            Width = 250,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        backdropButton.Click += (_, _) =>
        {
            _backdrop = _backdrop switch
            {
                WindowBackdropKind.None => WindowBackdropKind.Acrylic,
                WindowBackdropKind.Acrylic => WindowBackdropKind.Mica,
                _ => WindowBackdropKind.None,
            };
            backdropButton.Content = $"背景材质：{BackdropName(_backdrop)}";
        };
        root.Children.Add(backdropButton);

        // —— 宿主描边（第四个开关）——
        //
        // 同样另起一行，理由同上（按钮不能换行）。
        // 本能力是能力接口，八平台只有 GTK3 / GTK4 有对象可作用 —— 所以这颗开关的标签
        // 要如实报出<b>本平台有没有这回事</b>，而不是只报开关值：
        // 在 WinUI / Android / Wasm 上原生浮层本来就不画描边，报"已去除"会是个假状态
        //（这正是 Popup.SetBorderVisible 不做成依赖属性的原因，见那里的注释）。
        root.Children.Add(new Button
        {
            Content = "⑧ 宿主描边：切完再开一次浮层，看有没有第二圈线",
            Width = 560,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Left,
        });

        _borderButton = new Button
        {
            // 占位初值。浮层是后面（BuildAnchorRow）才造的，造完会立刻刷成真实读数
            //（见本段末尾那次 RefreshBorderButtonLabel），所以这行只在本窗口构造过程中短暂存在。
            Content = "宿主描边：（开一次浮层后可知）",
            Width = 250,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _borderButton.Click += (_, _) =>
        {
            // 本平台没有这回事时不动开关 —— 让读数在"已去除/保留"之间跳会凭空造出假状态。
            if (_probePopup is { IsBorderToggleSupported: false }) return;

            _hidePopupBorder = !_hidePopupBorder;
            RefreshBorderButtonLabel();
        };
        root.Children.Add(_borderButton);

        // 浮层在构造期就全造好了（见 BuildAnchorRow），所以"本平台有没有这回事"此刻已经查得到 ——
        // 立刻用真实读数取代上面那个"未知"初值。不补这一句的话，在不支持本能力的平台上，
        // 用户点 ⑧ 会被"不动开关"那条 early-return 挡掉、标签就永远停在"未知"。
        RefreshBorderButtonLabel();

        Content = root;

        // 平台宿主调整出口（见 PlatformWindowTweaks 字段注释）：构造收尾时调用一次，
        // 让宿主的调整能压过上面所有默认值 —— SampleCore 自己不引用任何平台命名空间。
        PlatformWindowTweaks?.Invoke(this);
    }

    /// <summary>
    /// 平台侧对<b>本窗口</b>的高级调整出口（与 <see cref="PlatformPopupTweaks"/> 同一先例）：
    /// 各平台宿主在入口处赋值（如 WinForms 的窗口色键透明 opt-in，见
    /// Sample.Winforms/Program.cs），每个 PopupWindow 实例构造收尾时调用一次。
    /// null = 不做任何平台调整。必须是 public（赋值方在跨工程入口）。
    /// </summary>
    public static Action<PopupWindow>? PlatformWindowTweaks = null;

    /// <summary>材质取值 → 给人看的短名（只用于按钮标签）。</summary>
    static string BackdropName(WindowBackdropKind kind) => kind switch
    {
        WindowBackdropKind.Acrylic => "亚克力",
        WindowBackdropKind.Mica => "云母",
        _ => "无",
    };

    /// <summary>
    /// 按当前材质设置调整浮层内容的底色。
    ///
    /// <para>
    /// <b>为什么材质要连内容底色一起改</b>：材质画在内容<b>之下</b>，
    /// 内容若是不透明的，材质一点也看不见 —— 于是"切了材质却毫无变化"，
    /// 看上去像功能没生效。所以选了材质就把内容底色换成半透明，
    /// 让材质透出来；选"无"则恢复不透明白底（也就是本窗口原先的观感）。
    /// </para>
    /// </summary>
    void ApplyContentFill(Border frame)
        => frame.Background = _backdrop == WindowBackdropKind.None
            ? new SolidColorBrush(Colors.White)
            : new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));

    /// <summary>
    /// 造一排锚点按钮，每颗配一个浮层。
    /// </summary>
    StackPanel BuildAnchorRow(params (string Text, PopupPlacement Placement)[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Background = null };

        foreach (var (text, placement) in items)
        {
            var anchor = new Button
            {
                Content = text,
                Width = 110,
                Height = 40,
            };

            var popup = BuildPopup(anchor, placement);

            anchor.Click += (_, _) =>
            {
                // 开之前把几个开关的当前值灌进去 —— 浮层是复用的，
                // 这样才能"切完开关再开一次"就看到差别。
                popup.StaysOpen = _staysOpen;
                popup.HasArrow = _hasArrow;
                // 材质与宿主描边都是能力接口（不是契约成员）：不支持的平台静默无效果，绝不抛异常。
                popup.SetBackdrop(_backdrop);

                // 宿主自己那圈描边的显隐（第 ⑧ 个开关）：GTK3/GTK4 的 popover 由主题给一圈 1px 线，
                // 而内容根（见 BuildPopupContent 的 frame）自己就画了一圈 Border ——
                // 两圈线叠在一起，与 WinUI / Android / Wasm（宿主什么都不画）对不上。
                //
                // ⚠️ 必须灌在这里、而不是 BuildPopup 里：那颗开关是"切完再开一次"才生效的，
                // 而浮层在构造期就全造好了 —— 只写在 BuildPopup 里等于把它钉死在构造那一刻的取值，
                // 之后切开关只有标签在变、平台侧毫无动作（现象正是"切到保留后宿主边框不回来"）。
                popup.SetBorderVisible(!_hidePopupBorder);

                popup.Open();
            };

            row.Children.Add(anchor);
        }

        return row;
    }

    /// <summary>
    /// 造一个浮层：透明底菜单块（描边圆角仍在），里面有三项，最后一项能把浮层关掉。
    /// </summary>
    Popup BuildPopup(Button anchor, PopupPlacement placement)
    {
        var popup = new Popup
        {
            PlacementTarget = anchor,
            Placement = placement,
            // 透明背景（2026-09-18 实机测试）：透明纯色 → 内容根不画填充，
            // 且 GTK 两桥会把 popover 宿主自身的主题底色一并清掉
            //（见 GTK/GTK4 PopupHandler.ApplyPopoverTransparentCss）。
            // 只有 GTK3/GTK4/Wasm/Android 能真的透出浮层后面；WinForms 另有
            // 有损的色键 opt-in（由平台入口经 PlatformPopupTweaks 注入）；
            // 其余平台会看到浮层窗口自己的底色或原生浮层的自带外观，属平台降级。
            Background = new SolidColorBrush(Colors.Transparent),
        };

        // 宿主自己那圈描边的显隐由第 ⑧ 个开关控制，取值在**每次打开前**灌进去
        //（见 BuildAnchorRow 里那个 Click 处理器）—— 不在这里设，理由写在那里。
        PlatformPopupTweaks?.Invoke(popup);

        // 第一个造出来的留作能力探针（见 RefreshSupportReadout）。
        _probePopup ??= popup;

        // 探针就位后，那颗开关的标签才能报出"本平台有没有这回事"。
        RefreshBorderButtonLabel();

        // 先造浮层再造内容：内容里那颗"关闭浮层"要引用 popup 自己，
        // 所以只能是"建好空的 → 造内容 → 回填 Child"这个顺序。
        var frame = BuildPopupContent(popup, placement);
        popup.Child = frame;

        // 内容底色跟着材质走。放在 Opened 里刷（而不是构造时刷一次）：
        // 用户是"切完开关再开一次"来看差别的，所以要按开那一刻的取值重算。
        //popup.Opened += (_, _) => ApplyContentFill(frame);

        popup.Opened += (_, _) =>
        {
            _openedCount++;
            _statusReadout.Content = $"状态：{placement} 已打开";
            RefreshEventReadout();
        };

        popup.Closed += (_, _) =>
        {
            _closedCount++;
            _statusReadout.Content = $"状态：{placement} 已关闭";
            RefreshEventReadout();
        };

        return popup;
    }

    /// <summary>
    /// 浮层里的内容树。刻意放一颗"尺寸"读数 —— 它报出的是浮层自己量出来的宽高，
    /// 为 0 就说明 Core 的 Measure/Arrange 没跑到（见类型注释第 5 条）。
    ///
    /// <para>
    /// 返回具体的 <see cref="Border"/>（而不是 <see cref="IVirtualView"/>）：
    /// 调用方要在每次打开时按当前材质调整它的底色，见 <see cref="ApplyContentFill"/>。
    /// </para>
    /// </summary>
    Border BuildPopupContent(Popup popup, PopupPlacement placement)
    {
        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 6,
            Padding = new Thickness(12),
            Background = null
        };

        stack.Children.Add(new Button
        {
            Content = $"档位：{placement}",
            Width = 160,
            Height = 30,
        });

        stack.Children.Add(new Button
        {
            Content = "菜单项 一",
            Width = 160,
            Height = 30,
        });

        var sizeReadout = new Button
        {
            Content = "尺寸：（未测量）",
            Width = 160,
            Height = 30,
        };
        stack.Children.Add(sizeReadout);

        var closeButton = new Button
        {
            Content = "关闭浮层",
            Width = 160,
            Height = 30,
        };
        closeButton.Click += (_, _) => popup.Close();
        stack.Children.Add(closeButton);

        // 打开后读一次自身尺寸。
        //
        // ⚠️ 读的是 **DesiredSize**，不是 `Width`/`Height` —— 后者是"用户显式设的尺寸"，
        // 本窗口从没设过，于是永远读到 0，读数就永远显示 `0 × 0`，等于没验。
        // 这条读数的意义正是"Core 的 Measure/Arrange 有没有跑到"，
        // 而 Measure 的产出就叫 DesiredSize。
        //
        // 为什么打开时读就够：浮层**没有父容器**，所以 `Child` 一赋值触发的
        // `InvalidateMeasure()` 会走到 `PerformLayout()`（见 View.InvalidateMeasure：
        // 无父即就地算），尺寸在构造期就已经量好了，Opened 里读的是既成事实。
        // 反过来说，若这里读到 0，就是"Measure 根本没跑"，正是要抓的那种故障。
        popup.Opened += (_, _) =>
            sizeReadout.Content = $"尺寸：{popup.DesiredSize.Width:F0} × {popup.DesiredSize.Height:F0}";

        // Border 是 Panel 的子类，没有 Child 这样的单子属性 ——
        // 内容一律走 Children，这与框架里 Border 的其他用法一致。
        var frame = new Border
        {
            Background = null,
            //Background = new SolidColorBrush(Colors.White),
            BorderBrush = new SolidColorBrush(Color.FromArgb(255, 170, 176, 186)),
            BorderThickness = new Thickness(1),
            CornerRadius = 6,
            Padding = new Thickness(4),
        };
        frame.Children.Add(stack);
        return frame;
    }

    void RefreshEventReadout()
        => _eventReadout.Content = $"事件：Opened {_openedCount} / Closed {_closedCount}";

    /// <summary>
    /// 刷新"本平台是否支持浮层"的读数。
    ///
    /// <para>
    /// <b>必须在窗口装配到平台之后调用</b>：这是"能力查询先于设置"这条契约的调用范例。
    /// 构造期 <c>Handler</c> 还没接上，此时查询会返回 <c>false</c> ——
    /// 那是"没接上"不是"不支持"，照它做分支就错了。
    /// 见 MainWindow 里对 <c>IsTitleBarCustomSupported()</c> 的同一条说明。
    /// </para>
    /// </summary>
    public void RefreshSupportReadout()
        => _supportReadout.Content = _probePopup is null
            ? "本平台支持浮层：（没有浮层可查）"
            : $"本平台支持浮层：{_probePopup.IsPopupSupported()}；背景材质：{_probePopup.IsBackdropSupported}";

    /// <summary>
    /// 刷新第 ⑧ 颗开关（宿主描边）的标签。
    ///
    /// <para>
    /// 标签要如实报出<b>三</b>种状态，而不是只报开关值 —— 能力是"有或没有"，
    /// 在 WinUI / Android / Wasm 上原生浮层本来就不画描边，
    /// 这时报"已去除"是个与平台现实脱钩的假读数
    ///（这也正是 <see cref="Popup.SetBorderVisible"/> 不做成依赖属性的原因，
    /// 见该方法的注释）。首次开浮层前没有浮层可查（能力从 Handler 现算），
    /// 所以第三种状态是"未知"。
    /// </para>
    /// </summary>
    void RefreshBorderButtonLabel()
    {
        _borderButton?.Content = _probePopup switch
        {
            null => "宿主描边：（开一次浮层后可知）",
            { IsBorderToggleSupported: false } => "宿主描边：本平台无（原生浮层不画线）",
            _ => _hidePopupBorder ? "宿主描边：已去除" : "宿主描边：保留（主题原样）",
        };
    }

    // 第一个造出来的浮层借来当"能力探针" —— 能力是"有或没有"，
    // 查哪一个浮层得到的答案都一样，所以不必每颗都查一遍。
    Popup? _probePopup;
}
