using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>
/// 浮层控件：挂在锚点旁边、不参与宿主窗口布局的临时内容层。
/// 语义、能力边界与"为什么不是 <see cref="IWindow"/>"见 <see cref="IPopup"/>。
///
/// <para>
/// <b>尺寸由内容决定</b>（与 <see cref="Window"/> 相反）：窗口的大小是平台给的，
/// 浮层的大小默认来自 <see cref="Child"/> 的期望尺寸 —— 下拉菜单多长多宽应当由
/// 菜单项自己说了算。除非显式设了 <see cref="IView.Width"/> /
/// <see cref="IView.Height"/>，那时以显式值为准。
/// </para>
///
/// <para>
/// <b>位置不由 Core 算</b>：本类只把"锚点是谁、期望哪个方向、偏移多少"交给平台，
/// 由桥接层用各自的原生浮层原语摆放。理由见 <see cref="PopupPlacement"/> 的说明。
/// </para>
/// </summary>
public class Popup : View, IPopup
{
    // —— 内容 ——

    public static readonly BindableProperty<Popup, IVirtualView?> ChildProperty =
        BindableProperty<Popup, IVirtualView?>.Create(
            nameof(Child),
            defaultValue: null,
            propertyChanged: (p, old, newValue) =>
            {
                if (newValue is not null) newValue.Parent = p;
                if (old is not null) old.Parent = null;
                p.InvalidateMeasure();
            });
    public IVirtualView? Child
    {
        get => GetValue(ChildProperty);
        set => SetValue(ChildProperty, value);
    }

    // —— 摆放 ——

    // 锚点只是"相对谁摆"的参照，不是本浮层的子视图 ——
    // 所以这里**不**写 Parent 赋值（那会把锚点从它原来的父容器里抢走）。
    public static readonly BindableProperty<Popup, IVirtualView?> PlacementTargetProperty =
        BindableProperty<Popup, IVirtualView?>.Create(nameof(PlacementTarget), defaultValue: null);
    public IVirtualView? PlacementTarget
    {
        get => GetValue(PlacementTargetProperty);
        set => SetValue(PlacementTargetProperty, value);
    }

    public static readonly BindableProperty<Popup, PopupPlacement> PlacementProperty =
        BindableProperty<Popup, PopupPlacement>.Create(
            nameof(Placement), defaultValue: PopupPlacement.Bottom,
            // Pointer placement is drawn-popup only; native platform popups place against their target view.
            validateValue: static (_, value) => value >= PopupPlacement.Bottom && value <= PopupPlacement.Center);
    public PopupPlacement Placement
    {
        get => GetValue(PlacementProperty);
        set => SetValue(PlacementProperty, value);
    }

    public static readonly BindableProperty<Popup, double> HorizontalOffsetProperty =
        BindableProperty<Popup, double>.Create(nameof(HorizontalOffset), defaultValue: 0d);
    public double HorizontalOffset
    {
        get => GetValue(HorizontalOffsetProperty);
        set => SetValue(HorizontalOffsetProperty, value);
    }

    public static readonly BindableProperty<Popup, double> VerticalOffsetProperty =
        BindableProperty<Popup, double>.Create(nameof(VerticalOffset), defaultValue: 0d);
    public double VerticalOffset
    {
        get => GetValue(VerticalOffsetProperty);
        set => SetValue(VerticalOffsetProperty, value);
    }

    // —— 观感 / 行为 ——

    public static readonly BindableProperty<Popup, bool> HasArrowProperty =
        BindableProperty<Popup, bool>.Create(nameof(HasArrow), defaultValue: true);
    public bool HasArrow
    {
        get => GetValue(HasArrowProperty);
        set => SetValue(HasArrowProperty, value);
    }

    public static readonly BindableProperty<Popup, bool> StaysOpenProperty =
        BindableProperty<Popup, bool>.Create(nameof(StaysOpen), defaultValue: false);
    public bool StaysOpen
    {
        get => GetValue(StaysOpenProperty);
        set => SetValue(StaysOpenProperty, value);
    }

    public static readonly BindableProperty<Popup, bool> FlipOnOverflowProperty =
        BindableProperty<Popup, bool>.Create(nameof(FlipOnOverflow), defaultValue: true);
    public bool FlipOnOverflow
    {
        get => GetValue(FlipOnOverflowProperty);
        set => SetValue(FlipOnOverflowProperty, value);
    }

    // 「平台就绪」与本类无关：那个契约只对原生窗口成立（见 IPlatformInitialized），
    // 浮层不是窗口，所以它既没有 PlatformInitialized 也没有"该不该随宿主窗口一起报"的问题。
    //
    // 这里曾有过一个 `ParticipatesInPlatformReadyCascade => false` 的改写（2026-09-30 移除）：
    // 那时就绪事件挂在 View 上、会顺虚拟树往下级联，而浮层的原生宿主是**独立顶层**、
    // 弹出之前根本不存在 —— 所以必须把浮层声明成级联的终点，免得窗口上屏时把"已就绪"
    // 谎报给浮层里的控件。契约收窄到 Window 之后，"谎报"这件事在结构上就不可能发生了：
    // 级联连同它的例外一起消失，不需要在这里留任何标记。

    // —— 开关状态 ——

    bool _isOpen;

    public bool IsOpen => _isOpen;

    public event EventHandler? Opened;
    public event EventHandler? Closed;

    public void Open()
    {
        if (_isOpen) return;   // 幂等：重复 Open 不该开两次（那会开出两个原生浮层）

        // A mapped command may still lack a usable anchor. Only OnOpened confirms visibility.
        Handler?.Invoke(PopupCommands.Open);
    }

    public void Close()
    {
        if (!_isOpen) return;

        // ★ 只下命令，**不**在这里清状态 —— 与 Window.Close() 同款。
        //
        // 清状态与"发 Closed 事件"是同一件事，必须一起做、且只能由平台回执走
        // OnClosed 那一条路做。曾经这里在 Invoke 之后立刻 `_isOpen = false`，
        // 后果是：平台异步回执到达时，OnClosed 开头的幂等守卫（`if (!_isOpen) return;`）
        // 直接把这次回执吞掉 —— 于是**代码调用 Close 时 Closed 永远不触发**，
        // 而 IPopup.Closed 的文档明确承诺过这条路径也会触发。
        //
        // 这跟 Open() 的"没注册就不改状态"是同一个姿态：命令下出去不等于事情发生了，
        // 状态只能由平台回执来改。八桥的关闭路径（含 Wasm）都会回到 OnClosed。
        Handler?.Invoke(PopupCommands.Close);
    }

    /// <inheritdoc />
    public void OnOpened(EventArgs e)
    {
        _isOpen = true;
        Opened?.Invoke(this, e);
    }

    /// <inheritdoc />
    public void OnClosed(EventArgs e)
    {
        if (!_isOpen) return;
        _isOpen = false;
        Closed?.Invoke(this, e);
    }

    /// <inheritdoc />
    public bool IsPopupSupported()
    {
        if (Handler is null) return false;

        var request = new PopupSupportRequest();
        if (!Handler.Invoke(nameof(IPopup.IsPopupSupported), request)) return false;
        return request.Result;
    }

    // —— 背景材质（走能力接口，不进 IPopup 契约）——
    //
    // 为什么不做成 IPopup 的成员：只有一部分平台的原生浮层有独立合成目标，
    // "在内容之下铺材质"在那里才有意义。往契约里加成员是破坏性变更（八桥 + 测试桩都要补），
    // 而能力接口各桥自选 —— 见 IPopupBackdropSetter 的类型注释。
    //
    // ★ 为什么这里是**方法**，而 IWindow.Backdrop 是**属性**（两者共用同一个
    // WindowBackdropKind，形状却不同 —— 很容易被当成不一致，所以记在这里）：
    // 窗口的材质是**契约成员**（八平台都必须实现，配 IWindow.IsBackdropSupported(kind)
    // 逐档查询"这个档位本平台认不认"）；浮层的材质是**能力接口**
    // （只有部分平台声明，其余静默无效果）。本框架对能力接口一律用
    // "IsXxxSupported + 转发方法"这一种形状（WebView 的 EvaluateScriptAsync 同款）——
    // 既然不进契约，也就不能做成依赖属性，否则会在不支持它的平台上产生一个
    // "能设值、能读回、但什么都不发生"的假属性。

    /// <summary>
    /// 本平台能否给浮层铺合成器材质（亚克力 / 云母）。
    /// 为 <c>false</c> 时 <see cref="SetBackdrop"/> 静默无效果。
    ///
    /// <para>
    /// <b>这不是"能不能透明"的查询</b>：浮层要能越出宿主窗口边界，就会被平台放进
    /// 自己的顶层窗口，而顶层窗口的逐像素透明在多数平台上做不到。
    /// 本属性回答的是"能不能给到<b>半透明材质</b>"这个较弱的、但平台真能兑现的能力。
    /// 详见 <see cref="IPopupBackdropSetter"/> 的类型注释。
    /// </para>
    /// </summary>
    public bool IsBackdropSupported => Handler is IPopupBackdropSetter;

    /// <summary>
    /// 给浮层内容之下铺一层合成器材质（亚克力 / 云母）。
    ///
    /// <para>
    /// 材质画在<b>浮层内容之下</b>，与内容自己的填充互不冲突（内容不透明就把材质整个盖住）。
    /// 想给浮层一个纯色/渐变填充请用 <see cref="IView.Background"/>，那是另一件事。
    /// </para>
    ///
    /// <para>
    /// 本平台不支持时静默无效果，<b>绝不抛异常</b>（与 <see cref="Open"/> 同一姿态）。
    /// 取值说明见 <see cref="WindowBackdropKind"/>：浮层只消费材质子集，
    /// 传 <see cref="WindowBackdropKind.None"/> 或子集之外的取值表示撤下材质。
    /// </para>
    /// </summary>
    public void SetBackdrop(WindowBackdropKind kind)
    {
        if (Handler is IPopupBackdropSetter setter) setter.SetPopupBackdrop(kind);
    }

    // —— 宿主描边的显隐（同样走能力接口，不进 IPopup 契约）——
    //
    // 与 SetBackdrop 同款处置、同款理由：只有一部分平台的原生浮层会自己画一圈描边，
    // "去掉它"在那里才有意义 —— 在 WinUI / Android / Wasm 上这个能力不是降级，
    // 而是天然无事可做。详见 IPopupBorderSetter 的类型注释。

    /// <summary>
    /// 本平台能否控制浮层宿主自己那圈描边的显隐。
    /// 为 <c>false</c> 时 <see cref="SetBorderVisible"/> 静默无效果。
    ///
    /// <para>
    /// <b>这不是"浮层有没有边框"的查询</b>：内容根自己画的边框由 <see cref="Border"/>
    /// 决定，八平台一致，与本属性无关。本属性回答的是"宿主自己那圈线能不能由我们控制"。
    /// </para>
    /// </summary>
    public bool IsBorderToggleSupported => Handler is IPopupBorderSetter;

    /// <summary>
    /// 控制浮层宿主自己那圈描边的显隐 —— 用来把各平台的浮层观感拉齐。
    ///
    /// <para>
    /// <b>为什么需要它</b>：GTK3 / GTK4 的 <c>Gtk.Popover</c> 由主题给一圈 1px 描边，
    /// 而 WinUI / Android / Wasm 的原生浮层自己什么都不画。于是"内容根画了一圈
    /// <see cref="Border"/>"的界面在 GTK 两桥上会多出第二圈线，与另几个平台对不上。
    /// 传 <c>false</c> 即可去掉宿主那圈线，让内容根画的边框成为唯一的那圈。
    /// </para>
    ///
    /// <para>
    /// 本平台不支持时静默无效果，<b>绝不抛异常</b>（与 <see cref="SetBackdrop"/> 同一姿态）。
    /// <b>不调用本方法 = 不干预</b>：宿主外观（主题给的描边与阴影）原样保留 ——
    /// 框架不擅自改写平台的视觉语言。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="IView.Background"/> 相互独立</b>：透明背景清的是宿主的底色
    /// （GTK 两桥的 <c>ApplyPopoverTransparentCss</c>），本方法管的是宿主的描边，
    /// 两者可以各用各的，也可以同时用（同时用时浮层只剩内容自己画的东西）。
    /// </para>
    /// </summary>
    public void SetBorderVisible(bool visible)
    {
        if (Handler is IPopupBorderSetter setter) setter.SetPopupBorderVisible(visible);
    }

    // —— 布局：内容自己量自己摆，尺寸默认由内容决定 ——

    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is not IView childView)
            return new Size(Width, Height);

        // 浮层没有父面板给约束：有显式尺寸就用显式尺寸，否则给无穷大让内容自己撑开。
        double availableWidth = Width > 0d ? Width : double.PositiveInfinity;
        double availableHeight = Height > 0d ? Height : double.PositiveInfinity;

        childView.Measure(availableWidth, availableHeight);

        return new Size(
            Width > 0d ? Width : childView.DesiredSize.Width,
            Height > 0d ? Height : childView.DesiredSize.Height);
    }

    protected override void ArrangeOverride(Size finalSize)
    {
        // 原点就是浮层自己的左上角 —— 各桥的浮层宿主原点与本矩形原点一致，
        // 不需要像 Window 那样换算客户区与标题带。
        if (Child is IView childView)
            childView.Arrange(new Rect(0d, 0d, finalSize.Width, finalSize.Height));
    }
}
