using Microsoft.UI.Xaml.Controls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinUI.Extensions;
using WinRT.Interop;
using IButtonHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IButton, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Controls.Button>>;


namespace MicroSugar.Mxui.WinUI;

public class ButtonHandler : ViewHandler<IButton, PlatformView<Button>>, IButtonHander, IBackgroundSetter, IForegroundSetter, IIntrinsicSizeReporter
{
    public ButtonHandler()
        : base(ButtonMapper, ButtonCommandMapper)
    {
    }

    public static IPropertyMapper<IButton, IButtonHander> ButtonMapper = new PropertyMapper<IButton, IButtonHander>(ViewHandler.ViewMapper)
    {
        [nameof(IButton.Content)] = MapContent,
        [nameof(IButton.IsEnabled)] = MapIsEnabled,
        [nameof(IButton.Width)] = MapWidth,
        [nameof(IButton.Height)] = MapHeight,

        // 前景键在本桥自己的 ButtonMapper 上（不在全局 ViewMapper 里），
        // 映射体共用 Core 的 ForegroundMapping.Map。理由见 IForegroundSetter。
        [nameof(IButton.Foreground)] = ForegroundMapping.Map,

        // 字体同样在本桥自己的 ButtonMapper 上，落地是下面那个映射体（没有共享的 Core 助手：
        // 目标控件类型与复位方式各桥不同 —— WinUI 用 ClearValue，GTK 用 CssProvider……）。
        [nameof(IButton.TextStyle)] = MapTextStyle,

    };

    public static ICommandMapper<IButton, IButtonHander> ButtonCommandMapper = new CommandMapper<IButton, IButtonHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Button> CreatePlatformElement()
    {
        Button button = new();
        var handle = button.Handle;
        return new PlatformView<Button>(button, handle, default!);
    }

    protected override void ConnectHandler(IButton virtualView, PlatformView<Button> platformView)
    {
        // 点击上报：原生事件 → VirtualView.OnClick()（平台 → 虚拟的既定上报模式，
        // 与 WindowHandler 的 CloseRequest → OnClosing 同一结构）。
        if (platformView.View is { } button) button.Click += Button_Click;
    }

    protected override void DisconnectHandler(IButton virtualView, PlatformView<Button> platformView)
    {
        CancelPendingMeasure();
        if (platformView.View is { } button) button.Click -= Button_Click;
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 WinUI 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— 写 <c>Button.Background</c>
    /// （<c>Control.Background</c> 是框架内建的依赖属性，直接收 <c>Brush</c>）。</item>
    /// <item>渐变 / 贴图 / 其它形态 —— <b>降级为不干预</b>（清除本地值，让主题重新接管）。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么不复用容器那条四形态通道</b>（<see cref="PanelHandler"/> 的
    /// <c>ToWinUIFillBrush</c> 已在手边，调它就能连渐变与贴图一起白拿）：
    /// 因为那会让 <c>Button</c> 的能力矩阵<b>跟着容器漂</b> —— 容器每支持一种新形态，
    /// 按钮就顺手多出一种未经设计的外观，而按钮的每种形态都需要各自考虑
    /// "悬停/按下时模板会怎么处理它"。按钮的形态支持是<b>一条独立的决策</b>，
    /// 所以这里显式只认纯色，而不是把容器的通道整条借过来。
    /// 要扩到渐变时，落点就是这里：加一个 case，并逐条确认交互态下的表现。
    /// </para>
    ///
    /// <para>
    /// <b>交互态由控件的默认模板接管，框架不覆盖模板</b>：WinUI 的 <c>Button</c> 默认样式里
    /// <c>PointerOver</c> / <c>Pressed</c> 等视觉状态会直接把 <c>ContentPresenter.Background</c>
    /// 设成主题资源，所以我们写的底色在<b>静止态</b>生效，鼠标移上去会回到主题的悬停色。
    /// 那不是失效 —— 是控件本来的交互反馈；要连悬停也保持自定义色，得替换整个控件模板，
    /// 那超出了"设一个背景"的语义范围。八个平台里 WinUI 的按钮模板干预最强，
    /// 所以只有这里需要写清楚。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } button) return;

        if (!brush.TryGetSolid(out var c))
        {
            // null（不干预）/ 渐变 / 贴图 / 认不出的形态：清除本地值，
            // 让主题（ThemeResource）重新接管 —— 与容器侧的降级动作保持一致。
            button.ClearValue(Control.BackgroundProperty);
            return;
        }

        var color = Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B);

        // 值没变就不重新分配 —— 每次映射都 new 一个 Brush 会让按钮无谓地重绘。
        if (button.Background is Microsoft.UI.Xaml.Media.SolidColorBrush existing
            && existing.Color == color)
            return;

        button.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(color);
    }

    /// <summary>
    /// <see cref="IButton.Foreground"/> 的 WinUI 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：<b>一切 <c>Color</c> 值</b>（转成一个
    /// <c>SolidColorBrush</c> 写进 <c>Control.Foreground</c>）。
    /// 这里<b>没有降级分支</b> —— 前景收 <c>Color</c> 而不是 <c>Brush</c> 的收益即在此：
    /// 本平台是八个平台里<b>唯一</b>能收画刷的（<c>Foreground</c> 是 <c>Brush</c> 类型），
    /// 但正因为别的平台都只能收颜色，签名才定成颜色，于是这里也不必为
    /// "画不了渐变"写一条分支（理由见 <see cref="IForegroundSetter"/>）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不像背景那样逐形态判断</b>：背景那里要判"是不是纯色"、判不出来还得
    /// 清除本地值让主题接管；前景是单一形态，判无可判，直接写。
    /// </para>
    ///
    /// <para>
    /// <b>不参与模板的交互态（与背景同一条注意事项）</b>：WinUI 的 <c>Button</c>
    /// 默认模板在视觉状态里用主题资源设内容的前景，所以我们写的值在<b>静止态</b>生效，
    /// 悬停/按下时可能被模板顶回主题色。要连这些状态一起锁住只能替换整个控件模板，
    /// 那超出了"设一个文字颜色"的语义范围（与 <c>SetBackground</c> 的说明一致）。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 本平台未经运行时验证</b>：改动侧的机器没有可跑的 WinUI 运行时，
    /// 这里只有编译期检查。上面两条（静止态生效、交互态被模板接管）是从
    /// 控件的默认模板结构推出来的，与背景侧当初的判断同源 ——
    /// 背景侧的那条在别处已被实测印证，但这一条请在有运行时的机器上复跑确认。
    /// 若观感与预期不符，要动的地方就是这里。
    /// </para>
    ///
    /// <para>
    /// <b>禁用态</b>：模板在禁用状态给内容套的是自己的禁用前景资源，
    /// 所以禁用时不会用我们的颜色 —— 这一条与 WinForms 实测的结论同类
    ///（"灰着的按钮看着还是灰的"）。
    /// </para>
    ///
    /// <para>
    /// <b>"不干预"是 <c>ClearValue</c> 而不是写一个具体颜色</b>：清掉本地值，
    /// 让主题的 <c>ThemeResource</c> 重新接管（与 <c>SetBackground</c> 的降级动作同一个做法）。
    /// </para>
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } button) return;

        if (color is not { } c)
        {
            // null（不干预）：清掉本地值，让主题（ThemeResource）重新接管 ——
            // 主题的前景色是随交互态变化的资源，所以"不干预"必须交还给主题，而不是钉一个色。
            button.ClearValue(Control.ForegroundProperty);
            return;
        }

        var winColor = Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B);

        // 值没变就不重新分配 —— 每次映射都 new 一个 Brush 会让按钮无谓地重绘。
        if (button.Foreground is Microsoft.UI.Xaml.Media.SolidColorBrush existing
            && existing.Color == winColor)
            return;

        button.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(winColor);
    }

    // 点击上报：原生事件 → VirtualView.OnClick()。
    //
    // 上报的是<b>平台原始数据</b>（见 ClickEventArgs）：WinUI 的 Click 把鼠标点击与
    // 键盘激活（空格 / Enter）合并到同一个事件，RoutedEventArgs 本身不带坐标，
    // 所以 NativeEvent 传 e，IsKeyboardOriginated 暂时报 false ——
    // WinUI 没有直接可读的判据，需要时会走 KeyDown/KeyUp 追踪，那是后续议题。
    void Button_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        => (VirtualView as IButton)?.OnClick(ClickEventArgs.FromNativeEvent(sender, e));

    static void MapContent(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        // Content 可能是字符串或 UIElement，使用引用相等性比较
        if (!Equals(button.Content, virtualView.Content)) button.Content = virtualView.Content;
    }

    /// <summary>
    /// <see cref="IButton.TextStyle"/> 的 WinUI 落地：转交 <see cref="WinUIFonts.Apply"/>。
    ///
    /// <para>
    /// <b>为什么映射体只有一行</b>：同一套落地还要用在 <see cref="IntrinsicMeasureHost"/> 的
    /// 树内探针上（量尺寸的那个按钮必须带同样的字体），两处各写一遍就会长歪 —— 见
    /// <see cref="WinUIFonts.Apply"/> 的说明。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>改字体会改变内容尺寸</b>，但<b>重新测量的时机不在这里</b>：由 Core 负责
    ///（<c>Button</c> 把失效排在 Handler 下发之后，见 <see cref="IButton.TextStyle"/>）。
    /// 本方法只管把字体写进原生控件。
    /// </para>
    /// </summary>
    static void MapTextStyle(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        WinUIFonts.Apply(button, virtualView.TextStyle);
    }

    // 读的是<b>合成启用态</b>（用户意图 且 命令可执行），不是 IButton.IsEnabled 那个纯用户意图。
    // 通知键名仍是 IsEnabled —— Core 在合成值变化时用同一个键下发，所以本文件不知道
    // 命令的存在，也不需要知道（理由见 IButton.IsEnabledEffective）。
    static void MapIsEnabled(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        if (button.IsEnabled != virtualView.IsEnabledEffective) button.IsEnabled = virtualView.IsEnabledEffective;
    }


    // WinUI 的 FrameworkElement.Width / Height 初值是 NaN，而任何与 NaN 的比较
    // （包括 Math.Abs(NaN - x) > 1e-6）结果都是 false。只用 epsilon 判断会跳过首次赋值，
    // 于是按钮永远停在内容自然尺寸、不会被布局撑开。NaN 必须先单独判掉。
    static bool SizeDiffers(double current, double target) =>
        double.IsNaN(current) || Math.Abs(current - target) > 1e-6;

    static void MapWidth(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        double w = virtualView.Width;
        if (SizeDiffers(button.Width, w)) button.Width = w;
    }

    static void MapHeight(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        double h = virtualView.Height;
        if (SizeDiffers(button.Height, h)) button.Height = h;
    }

    static void MapSetFrame(IButtonHander viewHandler, IButton virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(button, rect.X);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(button, rect.Y);
        if (SizeDiffers(button.Width, rect.Width)) button.Width = rect.Width;
        if (SizeDiffers(button.Height, rect.Height)) button.Height = rect.Height;
    }


    /// <summary>
    /// <see cref="IIntrinsicSizeReporter"/> 的 WinUI 落地：交给
    /// <see cref="IntrinsicMeasureHost"/> 的**树内探针**去量（那个类型里写了装置的形状、
    /// 两个硬约束与"为什么不能量离场副本"）。
    ///
    /// <para>
    /// <b>为什么量的不是这个活跃按钮</b>：本桥落帧走 <c>Canvas.SetLeft/SetTop</c> +
    /// <c>button.Width</c> / <c>button.Height</c>（见 <see cref="MapSetFrame"/>），而 XAML 家族里
    /// <b>显式的宽高会夹住 <c>Measure</c> 的结果</b> ⇒ 量活跃按钮就是把"画"上一趟写下去的
    /// 宽高回声成"量"的结果、尺寸自我固化（WinForms 桥 <c>PreferredSize</c> 实测栽过的坑）。
    /// 所以探针是**另一个**干净按钮，且测量侧绝不写它的宽高。
    /// </para>
    ///
    /// <para>
    /// <b>历史</b>：本方法原先量的是"离场（off-tree）副本"，被实测证伪 —— 没有 <c>XamlRoot</c>
    /// 的按钮对段落内容<b>恒报宽 0</b>（有限约束 / <c>ApplyTemplate()</c> / 复用副本 / 直接量
    /// <c>ContentPresenter</c> 全都一样），于是"接了却恒答不出"。
    /// </para>
    ///
    /// <para>
    /// <b>没有窗口 / 尚未进树时答"答不出"</b>（返回 <see langword="false"/>，Core 退回缺省 0）——
    /// 与上一版行为一致，且不抛（本接口在 Core 的 <c>Measure</c> 同步链上）。
    /// </para>
    /// </summary>
    bool IIntrinsicSizeReporter.TryGetIntrinsicSize(out Size size)
    {
        size = Size.Zero;
        if (PlatformView?.View is not { } button) return false;

        var measured = IntrinsicMeasureHost.TryMeasure(
            button, button.Content, VirtualView?.TextStyle ?? new FontDescriptor(), out size, out var missingRoot);

        // The window's initial layout may reuse this button's cached zero size.
        // Retry only a measurement that ran before the button joined its XAML tree.
        if (!missingRoot) CancelPendingMeasure();
        else if (_pendingMeasure is null)
        {
            _pendingMeasure = button;
            (s_waiting ??= new()).Add(new(this));
            button.Loaded += OnMeasureReady;
        }
        return measured;
    }

    private Button? _pendingMeasure;

    // Weak, because a button that never joins a window has no other end of its wait.
    [ThreadStatic] private static List<WeakReference<ButtonHandler>>? s_waiting;

    private void CancelPendingMeasure()
    {
        if (_pendingMeasure is not { } button) return;
        _pendingMeasure = null;
        button.Loaded -= OnMeasureReady;
    }

    // Every invalidation runs a whole layout at once. The first button of a XAML tree that is
    // loaded therefore retries all waiting buttons of that tree, in one layout before the first frame.
    private void OnMeasureReady(object sender, Microsoft.UI.Xaml.RoutedEventArgs args)
    {
        if (!ReferenceEquals(sender, _pendingMeasure)) return;
        var tree = ((Button)sender).XamlRoot;
        CancelPendingMeasure();
        if (VirtualView is not { } first) return;

        var views = new List<IView> { first };
        for (var i = (s_waiting?.Count ?? 0) - 1; i >= 0; i--)
        {
            if (s_waiting![i].TryGetTarget(out var handler) && handler._pendingMeasure is { } pending)
            {
                if (!ReferenceEquals(pending.XamlRoot, tree)) continue;
                handler.CancelPendingMeasure();
                if (handler.VirtualView is { } view) views.Add(view);
            }
            s_waiting.RemoveAt(i);
        }

        object root = first;
        while (root is IVirtualView { Parent: IView parent }) root = parent;
        var batch = root as View;
        batch?.BeginInit();
        try { foreach (var view in views) view.InvalidateMeasure(); }
        finally { batch?.EndInit(); }
    }
}
