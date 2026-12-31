using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui;

public partial class Window : View, IWindow, Input.IWindowFocusNavigation, IWindowCornerPreference, IWindowAppId, IWindowX11Type, IWindowActivationPolicy
{
    private bool _closedPermanently;
    private Action? _pendingFrameClose;

    // —— 位置 / 标题 / 内容 ——
    public static readonly BindableProperty<Window, double> XProperty =
        BindableProperty<Window, double>.Create(nameof(X), defaultValue: 0d);
    public double X
    {
        get => GetValue(XProperty);
        set => SetValue(XProperty, value);
    }

    public static readonly BindableProperty<Window, double> YProperty =
        BindableProperty<Window, double>.Create(nameof(Y), defaultValue: 0d);
    public double Y
    {
        get => GetValue(YProperty);
        set => SetValue(YProperty, value);
    }

    public static readonly BindableProperty<Window, string?> TitleProperty =
        BindableProperty<Window, string?>.Create(nameof(Title), defaultValue: null);
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly BindableProperty<Window, IVirtualView?> ContentProperty =
        BindableProperty<Window, IVirtualView?>.Create(
            nameof(Content),
            defaultValue: null,
            propertyChanged: (w, old, newValue) =>
            {
                if (newValue is not null) newValue.Parent = w;
                if (old is not null) old.Parent = null;
                w.InvalidateMeasure();
            });
    public IVirtualView? Content
    {
        get => GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    // —— 自定义标题栏 ——
    // 语义见 IWindow.TitleBarContent 的注释。三条实现要点：
    // ① 标题带是 Core 布局的一部分：Measure 用 TitleBarHeight 作高度约束量它，
    //    Arrange 把它摆进 (0, 0, 内容宽, TitleBarHeight)，SetFrame 落到它自己的 handler 上，
    //    由各桥创建的标题栏宿主（chrome host）接纳 —— 与 Content 走同一条 SetFrame 链路。
    // ② 标题带不在客户区坐标系内（各平台客户区口径都已把标题带排除在外），
    //    所以这里的 Arrange 矩形是"相对标题栏宿主"的坐标，不与 Content 的矩形叠加换算。
    // ③ TitleBarHeight 由平台回写（仿 ClientWidth/ClientHeight 的通道）；
    //    不支持的平台没有映射键，两个属性永远保持默认值 —— 静默降级。

    public static readonly BindableProperty<Window, IVirtualView?> TitleBarContentProperty =
        BindableProperty<Window, IVirtualView?>.Create(
            nameof(TitleBarContent),
            defaultValue: null,
            propertyChanged: (w, old, newValue) =>
            {
                if (newValue is not null) newValue.Parent = w;
                if (old is not null) old.Parent = null;
                w.InvalidateMeasure();
            });
    public IVirtualView? TitleBarContent
    {
        get => GetValue(TitleBarContentProperty);
        set => SetValue(TitleBarContentProperty, value);
    }

    // 客户区尺寸同款通道：桥接层通过 SetValue 回写，Core 布局读取。
    public static readonly BindableProperty<Window, double> TitleBarHeightProperty =
        BindableProperty<Window, double>.Create(nameof(TitleBarHeight), defaultValue: 0d);
    public double TitleBarHeight
    {
        get => GetValue(TitleBarHeightProperty);
        set => SetValue(TitleBarHeightProperty, value);
    }

    // —— 归属关系 ——
    // 语义（级联关闭、平台可选的跟随显示 / Z 序、与退出策略的分工）
    // 见 IWindow.Owner 的注释。
    //
    // 这里**刻意不写 propertyChanged 回调**，与 TopMost / Icon 等同类属性一致：
    // MxObject 已经重写了 OnBindablePropertyValueChanged，值一变就会自动
    // Handler?.UpdateValue(nameof(Owner))。桥接层收到这条通知后可以做"跟随显示 / Z 序"
    // 这类需要平台配合的部分 —— WinForms 已映射原生 Owner，其他桥按能力实现；
    // 没注册该键的桥静默无效果，不抛。
    //
    // 级联关闭**完全不需要**桥接层参与 —— 那是登记册在 Core 侧现场读 Owner 算出来的
    // （见 WindowManager.CascadeCloseOwned），所以八个桥即使一行都不改，
    // 也能完整获得级联关闭能力。这是"纯 Core 策略"这条设计的直接好处，
    // 也是"为什么偏偏只有级联关闭活着"的原因：另两件事没有 Core 侧可算的判据。
    public static readonly BindableProperty<Window, IWindow?> OwnerProperty =
        BindableProperty<Window, IWindow?>.Create(nameof(Owner), defaultValue: null);

    /// <inheritdoc cref="IWindow.Owner" />
    public IWindow? Owner
    {
        get => GetValue(OwnerProperty);
        set => SetValue(OwnerProperty, value);
    }

    public float GetDisplayDensity()
    {
        DisplayDensityRequest request = new();
        Handler?.Invoke(nameof(IWindow.GetDisplayDensity), request);
        return request.Result;
    }

    // —— 屏幕 ——
    // 只留"本窗口在哪块屏"这一条：枚举 / 点查询 / 变化通知都是操作系统级能力，
    // 挂在 Display 的静态面上，不走这条通道（划分理由见 IWindow 的注释）。
    // 兜底方向刻意与 IsBackdropSupported 相反、与 IsTitleBarCustomSupported 一致：
    // "平台没有这个概念"（键没注册、或 handler 为 null）返回 null 而不是抛。

    /// <summary>
    /// 本窗口当前所在的那块屏；平台报不出（或桥接层未注册该键）时返回 <c>null</c>。
    /// 不依赖窗口是否已上屏 —— 未显示时平台给的多半是"窗口创建时所在的屏"。
    /// </summary>
    public Display? GetCurrentDisplay()
    {
        if (Handler is null) return null;

        var req = new CurrentDisplayRequest();
        if (!Handler.Invoke(nameof(IWindow.GetCurrentDisplay), req)) return null;
        return req.Result;
    }

    // —— 当前屏变化的跟踪状态（见 IWindow.CurrentDisplayChanged）——
    //
    // 只缓存"上一次解析出来的屏 Id"，不缓存 Display 本身：Display 是快照值对象，
    // 同一块屏的几何 / 缩放会变（改分辨率、改缩放），持有旧快照去比较会得出一堆
    // 假变化。比较身份（Id）才是"换没换屏"的正确判据。
    string? _currentDisplayId;
    bool _currentDisplayResolved;

    /// <inheritdoc />
    public event EventHandler<CurrentDisplayChangedEventArgs>? CurrentDisplayChanged;

    /// <summary>
    /// 位置变化之后重算"本窗口在哪块屏"，<b>真的换屏了</b>才对外报
    /// <see cref="CurrentDisplayChanged"/>。
    ///
    /// <para>
    /// 三条刻意的规则（都不是随手写的）：
    /// <list type="number">
    /// <item><b>只认非 <c>null</c> 的解析结果</b>：平台报不出当前屏时直接返回。
    /// "报不出来"是能力缺口，把它当成一次"变化"会让订阅方拿到空载荷去做分支判断。</item>
    /// <item><b>第一次解析只建立基线、不上报</b>：窗口刚上屏时本来就没有"上一块屏"，
    /// 报一次会把"初始化"伪装成"变化"。基线一旦建立就长期有效，不随移动清空。</item>
    /// <item><b>按 <c>Id</c> 比较</b>：同一个屏内移动不触发（拖拽中会连续来几十次位置事件，
    /// 每次都报就等于没有这个事件）。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>成本</b>：每次位置变化多一次"按窗口问屏"的原生调用（Win32 是
    /// <c>MonitorFromWindow</c> 级、GTK 是 <c>GetMonitorAtWindow</c> 级，都是常数时间）。
    /// 跨屏拖拽时这个频率是"每个鼠标移动事件一次"，实测无感 ——
    /// 换来的是订阅方不需要自己缓存去重。
    /// </para>
    /// </summary>
    void UpdateCurrentDisplay()
    {
        var current = GetCurrentDisplay();
        if (current is null) return;      // 规则 ①

        if (!_currentDisplayResolved)     // 规则 ②
        {
            _currentDisplayResolved = true;
            _currentDisplayId = current.Id;
            return;
        }

        if (string.Equals(current.Id, _currentDisplayId, StringComparison.Ordinal)) return;   // 规则 ③

        // 上一块屏要给出"上一块"的**当前**快照 —— 从平台重新解析一次，
        // 而不是留一份可能已经过期的旧快照（分辨率 / 缩放都可能在期间变过）。
        var previous = FindDisplayById(_currentDisplayId);
        _currentDisplayId = current.Id;

        // 上一块屏现在已经查不到了（被拔掉 / 被禁用）时不报：构造载荷要求两块屏都非 null。
        // 那一轮的"屏没了"由 IDisplayProvider.Changed 负责表达，两条通路职责不重叠。
        if (previous is null) return;

        CurrentDisplayChanged?.Invoke(this, new CurrentDisplayChangedEventArgs(current, previous));
    }

    /// <summary>按 Id 在全量列表里找回一块屏；找不到（已拔掉）返回 <c>null</c>。</summary>
    static Display? FindDisplayById(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;

        var all = MxuiApplication.SharedApplication?.Displays?.GetAllDisplays();
        if (all is null) return null;

        foreach (var d in all)
        {
            if (string.Equals(d.Id, id, StringComparison.Ordinal)) return d;
        }

        return null;
    }

    // —— P0 状态属性 ——
    public static readonly BindableProperty<Window, WindowState> WindowStateProperty =
        BindableProperty<Window, WindowState>.Create(nameof(WindowState), defaultValue: WindowState.Normal);
    public WindowState WindowState
    {
        get => GetValue(WindowStateProperty);
        set => SetValue(WindowStateProperty, value);
    }

    public static readonly BindableProperty<Window, bool> TopMostProperty =
        BindableProperty<Window, bool>.Create(nameof(TopMost), defaultValue: false);
    public bool TopMost
    {
        get => GetValue(TopMostProperty);
        set => SetValue(TopMostProperty, value);
    }

    public static readonly BindableProperty<Window, bool> ShowActivatedProperty =
        BindableProperty<Window, bool>.Create(nameof(ShowActivated), defaultValue: true);

    /// <summary>Whether the next modeless show may activate the window. Defaults to true.
    /// A false value still permits later activation by the user. Native modal windows ignore it.</summary>
    public bool ShowActivated
    {
        get => GetValue(ShowActivatedProperty);
        set => SetValue(ShowActivatedProperty, value);
    }

    public static readonly BindableProperty<Window, bool> CanActivateProperty =
        BindableProperty<Window, bool>.Create(nameof(CanActivate), defaultValue: true);

    /// <summary>Whether this modeless desktop window may take activation and keyboard focus.
    /// Defaults to true. When false, pointer commands still work. Some Linux compositors
    /// can override the native hint. On macOS, set this before the first modeless show
    /// so AppKit can use a nonactivating panel. Single-window platforms and native modal
    /// windows ignore this policy.</summary>
    public bool CanActivate
    {
        get => GetValue(CanActivateProperty);
        set => SetValue(CanActivateProperty, value);
    }

    public static readonly BindableProperty<Window, bool> ShowInTaskbarProperty =
        BindableProperty<Window, bool>.Create(nameof(ShowInTaskbar), defaultValue: true);
    public bool ShowInTaskbar
    {
        get => GetValue(ShowInTaskbarProperty);
        set => SetValue(ShowInTaskbarProperty, value);
    }

    public static readonly BindableProperty<Window, ImageSource?> IconProperty =
        BindableProperty<Window, ImageSource?>.Create(nameof(Icon), defaultValue: null);
    public ImageSource? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    // MinWidth / MinHeight / MaxWidth / MaxHeight 已上移到 View（定义在 IView 上），
    // 这里不再重复声明 —— 2026-09-18 之前 Window 自己有一套 `BindableProperty<Window, double>`，
    // 与 View 侧同名成员共存会让"设了 A 生效的是 B"这类缺陷有地方长出来。合并的理由见 IWindow.cs。
    //
    // 合并后行为不变的部分：WindowMapper 仍按**属性名**（"MinWidth"/"MinHeight"/"MaxWidth"/"MaxHeight"）
    // 找到各桥的 MapMinSize / MapMaxSize；View 那侧新增的 propertyChanged → InvalidateMeasure
    // 对窗口也成立（改下限顺带重放一趟布局，正是想要的）。
    // 唯一的行为增量：下限现在也会参与布局根的 Measure/Arrange —— 但 Window.MeasureOverride
    // 返回的是自身请求尺寸、ArrangeOverride 又只认客户区，所以对窗口实际没有副作用。
    //
    // ⚠️ 窗口侧的"用户拖不小"这条能力**八桥成色不一**（WinForms / GTK3 / macOS / Wasm 落地、
    // GTK4 只有下限、WinUI / Android / iOS 空）—— 那是平台能力差异，不是本属性不生效：
    // 布局这一侧八平台一致。清单见 IWindow.cs 的同名注释。

    // —— P1 外观 / 尺寸 / 启动位置 ——
    public static readonly BindableProperty<Window, ResizeMode> ResizeModeProperty =
        BindableProperty<Window, ResizeMode>.Create(nameof(ResizeMode), defaultValue: ResizeMode.CanResize);
    public ResizeMode ResizeMode
    {
        get => GetValue(ResizeModeProperty);
        set => SetValue(ResizeModeProperty, value);
    }

    public static readonly BindableProperty<Window, WindowStyle> WindowStyleProperty =
        BindableProperty<Window, WindowStyle>.Create(nameof(WindowStyle), defaultValue: WindowStyle.Sizable);
    /// <summary>Native window decoration/style preference. With default title visibility,
    /// None removes system chrome. User TitleBarContent remains application content;
    /// TitleBarVisibility controls the final visibility of that title band.</summary>
    public WindowStyle WindowStyle
    {
        get => GetValue(WindowStyleProperty);
        set => SetValue(WindowStyleProperty, value);
    }

    public static readonly BindableProperty<Window, double> OpacityProperty =
        BindableProperty<Window, double>.Create(nameof(Opacity), defaultValue: 1d);
    public double Opacity
    {
        get => GetValue(OpacityProperty);
        set => SetValue(OpacityProperty, value);
    }

    public static readonly BindableProperty<Window, StartPosition> StartPositionProperty =
        BindableProperty<Window, StartPosition>.Create(nameof(StartPosition), defaultValue: StartPosition.CenterScreen);
    public StartPosition StartPosition
    {
        get => GetValue(StartPositionProperty);
        set => SetValue(StartPositionProperty, value);
    }

    public static readonly BindableProperty<Window, bool> IsVisibleProperty =
        BindableProperty<Window, bool>.Create(nameof(IsVisible), defaultValue: false);
    public bool IsVisible
    {
        get => GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }

    // —— P2 Core：通用概念 ——
    public static readonly BindableProperty<Window, bool> ControlBoxProperty =
        BindableProperty<Window, bool>.Create(nameof(ControlBox), defaultValue: true);
    public bool ControlBox
    {
        get => GetValue(ControlBoxProperty);
        set => SetValue(ControlBoxProperty, value);
    }

    public static readonly BindableProperty<Window, bool> MaximizeBoxProperty =
        BindableProperty<Window, bool>.Create(nameof(MaximizeBox), defaultValue: true);
    public bool MaximizeBox
    {
        get => GetValue(MaximizeBoxProperty);
        set => SetValue(MaximizeBoxProperty, value);
    }

    public static readonly BindableProperty<Window, bool> MinimizeBoxProperty =
        BindableProperty<Window, bool>.Create(nameof(MinimizeBox), defaultValue: true);
    public bool MinimizeBox
    {
        get => GetValue(MinimizeBoxProperty);
        set => SetValue(MinimizeBoxProperty, value);
    }

    // 客户区尺寸：只读对外，桥接层通过 SetValue 回写
    public static readonly BindableProperty<Window, double> ClientWidthProperty =
        BindableProperty<Window, double>.Create(nameof(ClientWidth), defaultValue: 0d);
    public double ClientWidth
    {
        get => GetValue(ClientWidthProperty);
        set => SetValue(ClientWidthProperty, value);
    }

    public static readonly BindableProperty<Window, double> ClientHeightProperty =
        BindableProperty<Window, double>.Create(nameof(ClientHeight), defaultValue: 0d);
    public double ClientHeight
    {
        get => GetValue(ClientHeightProperty);
        set => SetValue(ClientHeightProperty, value);
    }

    // —— 行为 ——
    public void Activate() => Handler?.Invoke(nameof(IWindow.Activate));

    /// <summary>
    /// 关闭窗口。
    ///
    /// <para>
    /// <b>这里<b>不</b>出册</b>：关闭可能被 <see cref="Closing"/> 取消
    /// （WinForms 的 <c>FormClosing</c> 支持 <c>e.Cancel</c>）。真正的出册时机是平台回报
    /// "窗口确实关掉了"、走到 <see cref="OnClosed"/> 那一刻。若在这里就摘牌，
    /// 一次被取消的关闭会让登记册凭空少掉一个还活着的窗口 —— 而这正是"孤儿窗口"
    /// 的镜像问题（登记册说没了、屏幕上还在）。
    /// </para>
    /// </summary>
    public void Close()
    {
        if (DispatcherProcessing.AfterDrawing is not null && Handler is { } handler)
        {
            if (_pendingFrameClose is not null) return;
            void Complete()
            {
                if (_pendingFrameClose != Complete) return;
                _pendingFrameClose = null;
                if (ReferenceEquals(Handler, handler)) handler.Invoke(nameof(IWindow.Close));
            }
            if (DispatcherProcessing.TryDeferClose(Complete))
            {
                _pendingFrameClose = Complete;
                return;
            }
        }
        _pendingFrameClose = null;
        Handler?.Invoke(nameof(IWindow.Close));
    }

    /// <summary>
    /// 显示窗口。
    ///
    /// <para>
    /// <b>先登记、再交给平台</b>，顺序不能反：登记册要与平台真相在"窗口上屏"这一刻就一致，
    /// 而平台侧的 Show 可能<b>同步</b>触发 Activated 等事件 —— 那时窗口还没进册的话，
    /// <see cref="OnActivated"/> 会记下一个"册子里根本不存在的激活窗口"。
    /// </para>
    ///
    /// <para>
    /// <b>登记是自动的，应用不需要手动 Register</b>。这是本设计的关键取舍：
    /// 若登记要靠应用显式调用，"忘了登记"就成了新的孤儿来源 —— 等于用手写
    /// <c>Register()</c> 替换手写 <c>Closed += ...</c>，错误照犯。详见 <see cref="IWindowManager"/>。
    /// </para>
    /// </summary>
    /// <exception cref="InvalidOperationException">平台关闭后已销毁此窗口。临时隐藏可使用 <see cref="Hide"/>。</exception>
    public void Show()
    {
        ThrowIfClosedPermanently();

        MxuiApplication.SharedApplication?.Windows?.Register(this);
        Handler?.Invoke(nameof(IWindow.Show));
    }

    public void Hide()
    {
        if (Manager is { } manager) ReturnToOwner(manager);
        Handler?.Invoke(nameof(IWindow.Hide));
    }

    // —— 事件 ——
    public event EventHandler<WindowClosingEventArgs>? Closing;
    public event EventHandler? Closed;
    public event EventHandler? Activated;
    public event EventHandler? Deactivated;
    public event EventHandler? LocationChanged;
    /// <summary>The window became visible. On some platforms no drawing surface or client size exists yet: use SizeChanged
    /// for the size and DrawingScene.RequestAnimationFrame to act right before the first picture.</summary>
    public event EventHandler? Shown;
    public event EventHandler? Hidden;

    // —— 平台已就绪（契约见 IPlatformInitialized）——
    //
    // 放在 Window 上而不是 View 上：这个时刻**只对原生窗口成立** —— 八个桥的上报点全部是
    // 窗口视图（五个 handler 是 `ViewHandler<IWindow, …>`，三个移动端是
    // `mainView is IWindow windowView`），没有任何一个桥会为"某个控件"报这件事。
    // 挂在 View 上会让每个控件都长出一个永不触发的成员（2026-09-30 收窄；这里曾有一份
    // "View 实现 + 顺虚拟树级联下发给全部控件"的方案，已连级联一并移除，取舍见该接口注释）。
    //
    // 状态是**普通只读属性**而非依赖属性：它没有绑定场景，"变了"这件事的通知渠道是事件
    //（与 WebView 上那个只读依赖属性的差异仅在此，语义同源）。

    /// <inheritdoc />
    public event EventHandler? PlatformInitialized;

    /// <inheritdoc />
    public bool IsPlatformInitialized { get; private set; }

    /// <inheritdoc />
    public void OnPlatformInitialized()
    {
        // 幂等：就绪是单调的，报了就不回退；重复调用不得让订阅方重复执行动作。
        // 桥侧还各有一道"本窗口只报一次"的挡板，两层是刻意的（见接口注释）。
        if (IsPlatformInitialized) return;

        IsPlatformInitialized = true;
        PlatformInitialized?.Invoke(this, EventArgs.Empty);
    }

    public void OnClosing(WindowClosingEventArgs e)
    {
        if (MxuiApplication.SharedApplication?.Windows is WindowManager { ForceClosing: true })
        {
            // Keep the native request uncancelled even if a listener sets Cancel unconditionally.
            RaiseClosing(new WindowClosingEventArgs(false));
        }
        else RaiseClosing(e);
        if (e.IsCancelable && e.Cancel) { if (_dialog is { } dialog) dialog.Result = null; }
        else PrepareClose();
    }

    /// <summary>
    /// 平台确认窗口已关闭时调用 —— <b>出册的唯一入口</b>（见 <see cref="Close()"/> 的说明）。
    ///
    /// <para>
    /// <b>顺序：先出册，再通知应用层</b>。理由是登记册要成为"平台真相"，就得在应用代码
    /// 观察到这件事之前已经更新完毕 —— 应用在 <see cref="Closed"/> 里读
    /// <c>Windows.All</c> 时应当看到"这个窗口已经不在册"，而不是"还在"。
    /// </para>
    ///
    /// <para>
    /// 由此带来一个<b>可预期的顺序后果</b>：出册会触发级联关闭（见
    /// <see cref="IWindow.Owner"/>），所以"主窗口被关掉"时，被它拥有的子窗口
    /// 会<b>先</b>各自走完关闭流程，然后主窗口的 <see cref="Closed"/> 才被触发。
    /// 也就是说在 <c>Closed</c> 处理器里看到的是"框架已经清理完毕"的稳定状态。
    /// </para>
    /// </summary>
    public void OnClosed(EventArgs e)
    {
        _pendingFrameClose = null;
        _closedPermanently |= Handler is INativeWindowLifetime { CanShowAfterClose: false };
        Input.TextCompositionKeys.CancelHeld(this);
        _windowEnvironmentClosed = true;
        IsVisible = false;
        _windowEnvironment?.EndWindow();
        MarkOwnedClosingDecided(); // before the manager closes the now-orphaned owned windows
        MxuiApplication.SharedApplication?.Windows?.Unregister(this);
        try { Closed?.Invoke(this, e); }
        finally { CompleteDialog(); }
    }

    public void OnActivated(EventArgs e)
    {
        MxuiApplication.SharedApplication?.Windows?.SetActive(this);
        Activated?.Invoke(this, e);
    }

    public void OnDeactivated(EventArgs e)
    {
        Input.TextCompositionKeys.CancelHeld(this);
        MxuiApplication.SharedApplication?.Windows?.ClearActive(this);
        Deactivated?.Invoke(this, e);
    }

    /// <summary>
    /// 窗口位置变化的上报入口（由桥接层在原生位置事件里调用）。
    ///
    /// <para>
    /// 除了转发 <see cref="LocationChanged"/>，这里还顺带重算"本窗口在哪块屏" ——
    /// 因为<b>跨屏拖动是"当前屏变了"的唯一常规途径</b>，而 Core 已经是唯一知道
    /// 怎么解析当前屏的地方（见 <see cref="UpdateCurrentDisplay"/>）。
    /// 各桥不需要为此多接一根线：照常汇报位置即可。
    /// </para>
    /// </summary>
    public void OnLocationChanged(EventArgs e)
    {
        LocationChanged?.Invoke(this, e);
        UpdateCurrentDisplay();
    }
    public void OnShown(EventArgs e)
    {
        IsVisible = true;
        _windowEnvironmentClosed = false;
        _windowEnvironment?.ResumeWindow();
        Shown?.Invoke(this, e);
    }
    public void OnHidden(EventArgs e)
    {
        IsVisible = false;
        try { Hidden?.Invoke(this, e); }
        finally { if (!_closeAccepted) CompleteDialog(); } // a closing window reports Hidden first on some platforms
    }

    // ---- 焦点（契约见 IWindow.FocusedView）----

    /// <inheritdoc />
    public IView? FocusedView
    {
        get
        {
            // Validate the shared focus record on every lookup; no scan of unrelated surfaces.
            if (CurrentFocusedView is { } focused)
                return !focused.IsDisposed && focused.IsFocused && BelongsToWindow(focused) ? focused : null;
            // Compatibility path for third-party IView implementations without View's focus state.
            var content = GetValue(ContentProperty);
            if (content is null) return null;
            return FindFocused(content);

            static IView? FindFocused(IVirtualView node)
            {
                if (node is IView { IsFocused: true } v) return v;
                if (node is IPanel panel)
                    foreach (var child in panel.Children)
                    {
                        var hit = FindFocused(child);
                        if (hit is not null) return hit;
                    }
                return null;
            }
        }
    }

    private bool BelongsToWindow(IView view)
    {
        var depth = 0;
        for (IVirtualView? node = view as IVirtualView; node is not null; node = node.Parent)
        {
            if (ReferenceEquals(node, this)) return true;
            if (node is IWindow || ++depth > 1024) return false;
        }
        return false;
    }

    // ---- 键盘（路由契约见 IWindow 的键盘段注释）----
    //
    // ⚠️ 这里**不再声明** KeyDown / KeyUp 事件字段 —— 它们继承自 View（= IView 的那一份）。
    // 曾在 Window 上又声明一遍，后果是"经 IView 引用订阅的处理器永远不触发"
    // （基类字段与派生字段各存一份订阅），编译器只给 CS0108 隐藏警告，
    // 而 Release 下 TreatWarningsAsErrors 会让构建直接失败。声明只许一份。
    // 两个 On* 是 override（View 里为 virtual）：窗口覆写的是**路由**，不是存储。

    /// <inheritdoc />
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (IsDisposed || e.Handled) return;
        // ① 焦点视图 → 沿可视树向上冒泡。任一层 Handled 即停。
        //    没有 FocusedView 时直接落到后续层（窗口是按键的天然兜底接收者）。
        var target = FocusedView;
        if (e.IsComposing || e.Key == Input.Key.ImeProcessed)
        {
            if (target is Input.ITextInputPreeditTarget nativePreedit) nativePreedit.CancelOwnedPreedit();
            else if (target is IVirtualView { Handler: Input.ITextCompositionKeySource composedPreedit }) composedPreedit.TryHandleCompositionKey(e);
            return;
        }
        if (target is not null)
        {
            if (target is IVirtualView composed && composed.Handler is Input.ITextCompositionKeySource keys && keys.TryHandleCompositionKey(e)) return;
            if (target is IVirtualView native && native.Handler is Input.IKeyboardCompositionSource composition)
                e.IsComposing |= composition.IsComposing;
            if (e.IsComposing && target is Input.ITextInputPreeditTarget preedit) preedit.CancelOwnedPreedit();
            if (e.IsComposing) return;
            if (Input.TextCompositionKeys.SuppressOrphanedKey(e, this)) return;
            if (target is ITextBox) e.IsTextInputReserved |= Input.KeyboardCommandPolicy.IsEditorKey(e);
        }
        else if (Input.TextCompositionKeys.SuppressOrphanedKey(e, this)) return;

        // ⓪ 隧道阶段（Avalonia 式）：窗口 → 焦点视图，先于窗口级默认行为与任何视图自身的处理。
        TunnelKey(target, e, down: true);
        if (e.Handled || IsDisposed) return;
        var traversal = MatchWindowBinding(e, traversalOnly: true);

        // Factory-native descendants have no Core View identity. Let their native
        // traversal run before any window fallback; their boundary callback returns
        // here through IWindowFocusNavigation only when the subtree is exhausted.
        if (!e.IsTextInputReserved && !e.IsRepeat && traversal is not null && HasNativeFocusScope(Content)) return;

        if (target is not null)
        {
            BubbleKey(target, e, down: true, stopAt: this);
            if (e.Handled || e.IsLeftToPlatform || IsDisposed || !BelongsToWindow(target) || !ReferenceEquals(FocusedView, target)) return;
        }

        // ② 焦点遍历（WindowBindings，默认 Tab／Shift+Tab；不要求已有焦点 —— 没焦点时落到第一个控件）：
        //    按键语义本身已被消费，所以移动焦点后不再落窗口级事件。
        if (!e.IsTextInputReserved && !e.IsRepeat && traversal is not null &&
            TraverseFocus(reverse: ReferenceEquals(traversal.Command, MoveFocusPreviousCommand)))
        {
            e.Handled = true;
            return;
        }

        // ③ 窗口级。事件的触发交给基类（C# 只允许声明那个事件的类触发它 ——
        //    这里不能写 KeyDown?.Invoke，基类的 OnKeyDown 正是那件事）。
        RaiseKeyDown(e);
        if (!e.Handled && !IsDisposed) TryInvokeInputBinding(e);
        // ④ 其余窗口绑定（默认：全屏时 Esc 退出全屏），以及应用改绑到自己命令的手势。
        if (!e.Handled && !IsDisposed && MatchWindowBinding(e, traversalOnly: false) is { Command: { } command } binding)
        {
            var parameter = binding.CommandParameter;
            if (command.CanExecute(parameter)) { e.Handled = true; if (!e.IsRepeat || binding.AllowRepeat) command.Execute(parameter); }
        }
    }

    // ---- 窗口级用户行为：手势在 WindowBindings 里，可改键、删除或改绑到应用自己的命令 ----
    private Input.InputBindingCollection? _windowBindings;
    private System.Windows.Input.ICommand? _moveFocusNext, _moveFocusPrevious, _exitFullScreen;
    /// <summary>Moves focus to the next tab stop (default Tab).</summary>
    public System.Windows.Input.ICommand MoveFocusNextCommand => _moveFocusNext ??= new WindowCommand(() => TraverseFocus(false), () => true);
    /// <summary>Moves focus to the previous tab stop (default Shift+Tab).</summary>
    public System.Windows.Input.ICommand MoveFocusPreviousCommand => _moveFocusPrevious ??= new WindowCommand(() => TraverseFocus(true), () => true);
    /// <summary>Leaves full screen (default Escape while full screen).</summary>
    public System.Windows.Input.ICommand ExitFullScreenCommand => _exitFullScreen ??= new WindowCommand(() => { IsFullScreen = false; return true; }, () => IsFullScreen);
    /// <summary>Gestures of the window's own behaviours. Bindings to <see cref="MoveFocusNextCommand"/> and
    /// <see cref="MoveFocusPreviousCommand"/> run after the focused view and its ancestors left the key unhandled, before
    /// the window's KeyDown event; the others (and any binding the application points at its own command) after the
    /// window's InputBindings. <see cref="Input.InputBindingCollection.ResetToDefaults"/> restores Tab, Shift+Tab, Escape.</summary>
    public Input.InputBindingCollection WindowBindings => _windowBindings ??= new(() => !IsDisposed, () => new Input.InputBinding[]
    {
        new Input.KeyBinding { Gesture = new Input.KeyGesture(Input.Key.Tab), Command = MoveFocusNextCommand },
        new Input.KeyBinding { Gesture = new Input.KeyGesture(Input.Key.Tab, Input.ModifierKeys.Shift), Command = MoveFocusPreviousCommand },
        new Input.KeyBinding { Gesture = new Input.KeyGesture(Input.Key.Escape), Command = ExitFullScreenCommand },
    });
    private Input.KeyBinding? MatchWindowBinding(KeyEventArgs e, bool traversalOnly)
    {
        // Indexed, not foreach: the warm key route must not allocate.
        var bindings = WindowBindings;
        for (var index = 0; index < bindings.Count; index++)
            if (bindings[index] is Input.KeyBinding { IsEnabled: true } key && key.Matches(e) &&
                (ReferenceEquals(key.Command, _moveFocusNext) || ReferenceEquals(key.Command, _moveFocusPrevious)) == traversalOnly)
                return key;
        return null;
    }
    private sealed class WindowCommand(Func<bool> execute, Func<bool> canExecute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => canExecute();
        public void Execute(object? parameter) => execute();
    }

    /// <summary>The tunnel phase: tunnel handlers from the window down to the focused view.</summary>
    private void TunnelKey(IView? target, KeyEventArgs e, bool down)
    {
        RaiseTunnelKey(e, down);
        if (target is not null && !IsDisposed) TunnelFrom(target, e, down, 0);
    }
    // Root first by recursion (allocation-free on the warm key route).
    private void TunnelFrom(IView node, KeyEventArgs e, bool down, int depth)
    {
        if (ReferenceEquals(node, this) || depth > 1024) return;
        if (node is IVirtualView vv && vv.Parent is IView parent) TunnelFrom(parent, e, down, depth + 1);
        if (!IsDisposed && node is View view) view.RaiseTunnelKey(e, down);
    }

    /// <inheritdoc />
    public override void OnKeyUp(KeyEventArgs e)
    {
        if (!IsDisposed && Input.TextCompositionKeys.KeyUp(e, this)) return;
        if (IsDisposed || e.Handled || e.IsComposing || e.Key == Input.Key.ImeProcessed) return;
        var target = FocusedView;
        TunnelKey(target, e, down: false);
        if (e.Handled || IsDisposed) return;
        if (target is not null)
        {
            BubbleKey(target, e, down: false, stopAt: this);
            if (e.Handled || IsDisposed || !BelongsToWindow(target) || !ReferenceEquals(FocusedView, target)) return;
        }
        base.OnKeyUp(e);
    }

    // 从 start 沿 Parent 链逐层触发（含 start 本身）：down 选 OnKeyDown / OnKeyUp。
    //
    // ⚠️ stopAt 是本窗口自己：Content 的 Parent 就是窗口，而窗口也实现 IView ——
    // 不在这里截断的话，冒泡会走到 window.OnKeyDown(...) 造成路由重入（无限递归）。
    // 窗口级事件由调用方在第 ③ 层统一触发，不经过冒泡链。
    static void BubbleKey(IView start, KeyEventArgs e, bool down, IView stopAt)
    {
        IView? node = start;
        var depth = 0;
        while (node is not null && !e.Handled && ++depth <= 1024)
        {
            if (ReferenceEquals(node, stopAt)) return;
            if (node is MxObject { IsDisposed: true }) return;
            if (stopAt is IWindow owner && !ReferenceEquals(owner.FocusedView, start)) return;
            // a view's bindings run before its own handling; the focused view's may take its reserved editing keys.
            if (down && (node is View view ? view.PreprocessKey(e, ReferenceEquals(node, start)) : node is Input.IInputBindingHost scope && scope.TryInvokeInputBinding(e))) return;
            if (down) node.OnKeyDown(e);
            else node.OnKeyUp(e);
            // A callback may move focus without claiming the key. Do not redirect that
            // same event into another editor/workspace or its command bindings.
            if (stopAt is IWindow window && !ReferenceEquals(window.FocusedView, start)) return;
            // Parent 声明在 IVirtualView 上，且 IView 与 IVirtualView 互不继承 —— 两个 is 都要。
            node = node is IVirtualView vv && vv.Parent is IView parent ? parent : null;
        }
    }

    bool Input.IWindowFocusNavigation.TryMoveFocusFrom(IView source, bool reverse)
        => !IsDisposed && source is not MxObject { IsDisposed: true } && BelongsToWindow(source) && TraverseFocus(reverse, source);

    private static bool HasNativeFocusScope(IVirtualView? node, int depth = 0)
    {
        if (node is null || depth > 1024 || node is MxObject { IsDisposed: true }) return false;
        if (node is Input.INativeFocusScope { HasNativeFocus: true }) return true;
        if (node is IPanel panel)
            foreach (var child in panel.Children)
                if (HasNativeFocusScope(child, depth + 1)) return true;
        return false;
    }

    /// <summary>
    /// Tab 遍历：把焦点移到 Content 子树里"下一个/上一个"可聚焦的视图。
    /// 遍历序为深度优先的文档序（Children 顺序，即绘制层次顺序），循环回绕。
    /// 当前没有焦点视图时：正向落到第一个、反向落到最后一个可聚焦视图。
    /// </summary>
    /// <returns>焦点移动了为 <c>true</c>；子树里没有可聚焦视图（或只有当前这一个）为 <c>false</c>。</returns>
    bool TraverseFocus(bool reverse, IView? source = null)
    {
        var focusables = new List<IView>();
        var content = Content;
        if (content is not null) CollectFocusable(content, focusables);
        if (focusables.Count == 0) return false;

        // 定位当前焦点在遍历序里的位置。不在表里（焦点视图 Focusable=false 但被平台
        // 原生聚焦了，不进表；或焦点在别的窗口 —— 进程级唯一焦点不在本树）按"未开始遍历"处理。
        var current = source ?? FocusedView;
        int index = -1;
        // Native content hosted inside a drawing surface is not in Content's native
        // child list. At its boundary continue after the owning surface, not from zero.
        var depth = 0;
        for (IVirtualView? ancestor = current as IVirtualView; ancestor is not null && depth++ < 1024; ancestor = ancestor.Parent)
        {
            index = focusables.FindIndex(v => ReferenceEquals(v, ancestor));
            if (index >= 0) break;
        }

        // 只有一个可聚焦视图且它已持有焦点：Tab 无处可去，如实报告失败。
        if (focusables.Count == 1 && index == 0) return false;

        int next = reverse
            ? (index <= 0 ? focusables.Count - 1 : index - 1)
            : (index + 1) % focusables.Count;

        var destination = focusables[next];
        if (destination is Input.INativeFocusScope scope)
        {
            var previousFocus = FocusedView;
            if (scope.TryEnterFocus(reverse)) return true;
            // Native focus/activation callbacks may redirect focus or retire this
            // surface. A failed entry must not focus a detached view or undo that transfer.
            if (IsDisposed || destination is MxObject { IsDisposed: true } || !BelongsToWindow(destination)) return false;
            if (!ReferenceEquals(FocusedView, previousFocus)) return true;
        }
        return destination.Focus();

        static void CollectFocusable(IVirtualView node, List<IView> into)
        {
            if (node is IView { Focusable: true } v) into.Add(v);
            if (node is IPanel panel)
                foreach (var child in panel.Children)
                    CollectFocusable(child, into);
        }
    }

    // —— 布局：窗口是视觉树的根 ——
    // 窗口自身的尺寸由 OS / 平台决定，不从布局推导；它的职责是把客户区
    // （ClientWidth/ClientHeight）作为可用空间传给 Content，让布局从这里往下走。

    /// <summary>
    /// 窗口客户区内、围绕 <see cref="Content"/> 的间隙。默认 <see cref="Thickness.Zero"/>。
    ///
    /// 与 <see cref="Panel.Padding"/> 同源：容器内侧间隙，Measure 把客户区先扣 Padding 再量 Content，
    /// Arrange 把 Content 摆进扣掉 Padding 的 contentRect。允许负值（重叠布局）。
    /// 同时影响测量与排布，所以失效走 <see cref="View.InvalidateMeasure"/>。
    ///
    /// <para>
    /// <b>为什么是依赖属性</b>：同 <see cref="Panel.PaddingProperty"/>。赋相同值不重复失效
    /// 由 <see cref="BindableObject"/> 的 <c>SetValue</c> 内建相等比较接管。
    /// 本属性<b>不上映射通道</b> —— Padding 在 Core 侧扣除，平台只收已算好的 <c>SetFrame</c>。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<Window, Thickness> PaddingProperty =
        BindableProperty<Window, Thickness>.Create(
            nameof(Padding),
            defaultValue: Thickness.Zero,
            propertyChanged: (w, _, _) => w.InvalidateMeasure());

    /// <inheritdoc cref="PaddingProperty" />
    public Thickness Padding
    {
        get => GetValue(PaddingProperty);
        set => SetValue(PaddingProperty, value);
    }

    /// <summary>布局可用空间 = 客户区尺寸。平台没回写客户区时退回窗口宽高。</summary>
    protected override Size GetAvailableSize()
    {
        double w = ClientWidth > 0d ? ClientWidth : Width;
        double h = ClientHeight > 0d ? ClientHeight : Height;
        return new Size(w, h);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var inner = GetAvailableSize().Deflate(Padding);

        // 标题带先量：高度约束是平台回写的 TitleBarHeight（未启用时为 0，
        // 测量结果自然塌缩，不会污染布局）。宽度与内容区一致。
        if (TitleBarContent is IView titleView)
            titleView.Measure(TitleBarLayout.Height > 0 ? Math.Max(0, TitleBarLayout.ContentBounds.Width - Padding.Horizontal) : inner.Width,
                TitleBarLayout.Height > 0 ? TitleBarLayout.ContentBounds.Height : TitleBarHeight);

        // Standard SizeToContent: learn the frame / detect a user resize, then size the window to the content.
        ObserveSizeToContentClient();
        if (Content is IView sizedContent) ApplySizeToContent(sizedContent, inner);
        if (Content is IView contentView)
            contentView.Measure(inner.Width, inner.Height);

        // 窗口大小不由内容决定 —— 返回自身尺寸，避免布局把窗口"撑开"或"缩没"。
        return new Size(Width, Height);
    }

    protected override void ArrangeOverride(Size finalSize)
    {
        var inner = GetAvailableSize().Deflate(Padding);

        if (TitleBarContent is IView titleView)
        {
            // 矩形是"相对标题栏宿主"的坐标（见 TitleBarContentProperty 的说明）：
            // 各桥的宿主原点就是标题带原点，系统按钮的横向让位已由宿主自身完成。
            titleView.Arrange(new Rect(
                Padding.Left,
                0d,
                Math.Max(0d, TitleBarLayout.Height > 0 ? TitleBarLayout.ContentBounds.Width - Padding.Horizontal : inner.Width),
                Math.Max(0d, TitleBarLayout.Height > 0 ? TitleBarLayout.ContentBounds.Height : TitleBarHeight)));
        }

        if (Content is IView contentView)
        {
            contentView.Arrange(new Rect(
                Padding.Left,
                Padding.Top,
                Math.Max(0d, inner.Width),
                Math.Max(0d, inner.Height)));
        }
    }

    protected override void OnBindablePropertyValueChanged(
        BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);

        // 客户区尺寸是平台回写的（见各平台 WindowHandler）。它一变，整棵树都要重新布局 ——
        // 这是"窗口拉伸后内容跟着动"的唯一入口，桌面平台尤其依赖。
        // 标题带高度同款：平台在装配与尺寸变化时回写，一变标题带与内容都要重排。
        if (property == ClientWidthProperty || property == ClientHeightProperty
            || property == TitleBarHeightProperty || property == TitleBarLayoutProperty)
            InvalidateMeasure();
    }

    // —— 背景 ——
    // 窗口背景已收敛到 IView.Background（见 View.Background），不再单独定义。
    // 这样窗口与任意容器的背景写法完全一致，且共用同一条平台映射通道。
    // 注意语义变化：过去的 BackgroundColor = null 意为"用系统默认背景色"，
    // 现在不设 Background 才是"不干预"（保留平台默认外观）。

    // —— 原生应用菜单（标准 NativeMenu）
    public static readonly BindableProperty<Window, INativeMenu?> NativeMenuProperty =
        BindableProperty<Window, INativeMenu?>.Create(nameof(NativeMenu), defaultValue: null,
            propertyChanged: static (window, old, menu) => { (old as NativeMenu)?.SetOwner(null); (menu as NativeMenu)?.SetOwner(window); });
    /// <inheritdoc cref="IWindow.NativeMenu"/>
    public INativeMenu? NativeMenu
    {
        get => GetValue(NativeMenuProperty);
        set => SetValue(NativeMenuProperty, value);
    }

    // —— 材质 / 背景（默认 WindowBackdropKind.None = 纯系统默认）
    public static readonly BindableProperty<Window, WindowBackdropKind> BackdropProperty =
        BindableProperty<Window, WindowBackdropKind>.Create(nameof(Backdrop), defaultValue: WindowBackdropKind.None);
    /// <inheritdoc cref="IWindow.Backdrop"/>
    public WindowBackdropKind Backdrop
    {
        get => GetValue(BackdropProperty);
        set => SetValue(BackdropProperty, value);
    }

    /// <summary>
    /// 查询指定材质是否支持。结果完全由 platform 端的 Handler 决定（基于真实 OS 能力）。
    /// Core 只负责把请求转发给 Handler 并读取 Result；不做任何兜底判断。
    /// 若 Handler 未装配或未处理，Result 访问会抛 InvalidOperationException 暴露真实根因。
    /// </summary>
    public bool IsBackdropSupported(WindowBackdropKind kind)
    {
        var req = new BackdropSupportRequest(kind);
        Handler?.Invoke(nameof(IWindow.IsBackdropSupported), req);
        return req.Result;
    }

    // —— 窗口形状（异形窗口的第一块：圆角）——
    // 语义与平台差异见 IWindow.CornerRadius 的注释。重点三条：
    // ① 本属性只负责"裁"，被裁角落露什么是 Backdrop 的职责，两者正交；
    // ② 不支持的平台静默无效果（缺键 → 不映射，与 IsInputTransparent 的处理一致）；
    // ③ 支持度用 IsShapeSupported 查询，按能力降级（比如 Win 上降级为
    //    WidgetWindow 那种"透明 + Border 画圆角"的内容级方案）。
    /// <summary>Standard Win32Properties.WindowCornerPreference: an explicit DWM rounding (Windows 11) that takes precedence over
    /// the rounding CornerRadius implies; a window Shape still owns its outline.</summary>
    /// <summary>Standard X11Properties.NetWmWindowType: the X11 window type hint (GTK3).</summary>
    public static readonly BindableProperty<Window, X11NetWmWindowType> NetWmWindowTypeProperty =
        BindableProperty<Window, X11NetWmWindowType>.Create(nameof(NetWmWindowType), X11NetWmWindowType.Normal,
            validateValue: static (_, value) => value is >= X11NetWmWindowType.Normal and <= X11NetWmWindowType.Desktop);
    public X11NetWmWindowType NetWmWindowType { get => GetValue(NetWmWindowTypeProperty); set => SetValue(NetWmWindowTypeProperty, value); }
    /// <summary>Standard WaylandProperties.AppId: the Wayland app_id of this window (GTK on Wayland).</summary>
    public static readonly BindableProperty<Window, string?> AppIdProperty = BindableProperty<Window, string?>.Create(nameof(AppId), null);
    public string? AppId { get => GetValue(AppIdProperty); set => SetValue(AppIdProperty, value); }
    public static readonly BindableProperty<Window, WindowCornerPreference> CornerPreferenceProperty =
        BindableProperty<Window, WindowCornerPreference>.Create(nameof(CornerPreference), WindowCornerPreference.Default,
            validateValue: static (_, value) => value is >= WindowCornerPreference.Default and <= WindowCornerPreference.RoundSmall);
    public WindowCornerPreference CornerPreference { get => GetValue(CornerPreferenceProperty); set => SetValue(CornerPreferenceProperty, value); }
    public static readonly BindableProperty<Window, double> CornerRadiusProperty =
        BindableProperty<Window, double>.Create(nameof(CornerRadius), defaultValue: 0d);
    public double CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    /// <summary>
    /// 查询指定档位的窗口形状能力是否支持。结果完全由 platform 端的 Handler 决定
    /// （基于真实 OS 能力）。Core 只负责把请求转发给 Handler 并读取 Result；
    /// 不做任何兜底判断。若 Handler 未装配或未处理，Result 访问会抛
    /// InvalidOperationException 暴露真实根因。
    /// </summary>
    public bool IsShapeSupported(WindowShapeKind kind)
    {
        var req = new ShapeSupportRequest(kind);
        Handler?.Invoke(nameof(IWindow.IsShapeSupported), req);
        return req.Result;
    }

    // —— 自由形状（异形窗口 ②：任意并集轮廓）——
    // 模型与坐标约定见 WindowShape；语义（视觉+输入一起裁、与圆角/穿透的关系）
    // 见 IWindow.Shape。与 CornerRadius 同一条降级策略：不支持的平台不注册本键，
    // 静默无效果，应用用 IsShapeSupported(Region) 查询后自行组合。
    public static readonly BindableProperty<Window, WindowShape?> ShapeProperty =
        BindableProperty<Window, WindowShape?>.Create(nameof(Shape), defaultValue: null);
    public WindowShape? Shape
    {
        get => GetValue(ShapeProperty);
        set => SetValue(ShapeProperty, value);
    }

    /// <summary>
    /// 查询当前运行环境是否支持自定义标题栏。
    ///
    /// <para>
    /// <b>与 <see cref="IsBackdropSupported"/> 的兜底方向不同</b>：材质查询未处理时
    /// 读 <c>Result</c> 会抛（暴露真实根因）；本查询把"桥没注册这个键"直接当作
    /// <b>不支持</b>（返回 <c>false</c>）而不抛 —— 因为"平台没有标题栏概念"
    /// （移动端、Wasm）是常态而非故障，调用方应当把它当正常的能力分支处理。
    /// </para>
    /// </summary>
    public bool IsTitleBarCustomSupported()
    {
        if (Handler is null) return false;
        var req = new TitleBarSupportRequest();
        if (!Handler.Invoke(nameof(IWindow.IsTitleBarCustomSupported), req)) return false;
        return req.Result;
    }

    // —— 输入命中（桌面挂件骨架的第一块）
    // 默认 false = 正常接收输入。语义见 IWindow.IsInputTransparent 的注释 ——
    // 重点是它是"整窗"开关，且与 Backdrop/Opacity 的视觉语义严格正交。
    public static readonly BindableProperty<Window, WindowInputRegion?> InputRegionProperty =
        BindableProperty<Window, WindowInputRegion?>.Create(nameof(InputRegion), defaultValue: null);
    public WindowInputRegion? InputRegion
    {
        get => GetValue(InputRegionProperty);
        set => SetValue(InputRegionProperty, value);
    }
    public static readonly BindableProperty<Window, bool> IsInputTransparentProperty =
        BindableProperty<Window, bool>.Create(nameof(IsInputTransparent), defaultValue: false);
    public bool IsInputTransparent
    {
        get => GetValue(IsInputTransparentProperty);
        set => SetValue(IsInputTransparentProperty, value);
    }

}
