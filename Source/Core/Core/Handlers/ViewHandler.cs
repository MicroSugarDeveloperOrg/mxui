using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

public abstract class ViewHandler : IViewHandler
{
    internal IViewFocusAdapter? FocusAdapter { get; set; }
    private IDisposable? _focusBinding;
    protected ViewHandler(IPropertyMapper mapper, ICommandMapper? commandMapper = default)
    {
        if (mapper is null)
            throw new ArgumentNullException(nameof(mapper));

        _defaultMapper = mapper;
        _mapper = _defaultMapper;
        _commandMapper = commandMapper;
    }

    /// <summary>
    /// 所有 Handler 共同的属性映射上游。<b>注意这是全局共享的一个实例</b> ——
    /// 往这里注册的键，八个平台的每一个 handler 在装配时都会执行到（见
    /// <see cref="SetVirtualView"/> 里的 <c>UpdateProperties</c>）。
    ///
    /// <para>
    /// 因此注册在这里的映射必须<b>自己判断平台视图类型</b>、类型不符就静默返回，
    /// 不能假定平台视图一定是某个具体类型。另外键名在这里是全局串联的：
    /// 若两个不同控件类型用同一个 <c>nameof</c> 字符串表达了不同含义，
    /// 就会互相误命中 —— 所以往这里加键要克制，只放"所有视图都真该有的东西"。
    /// </para>
    ///
    /// <para>
    /// <see cref="IView.Background"/> 与 <see cref="IView.ClipToBounds"/> 符合这个标准：
    /// 两者都定义在 <see cref="IView"/> 上，所有视图都有，且语义与视图类型无关
    /// （"我这一块填什么"、"我这一块要不要裁到自己的边界"）。
    /// </para>
    ///
    /// <para>
    /// <b>键空间被测试锁住了</b>：<c>Core.ContractTests</c> 里有一条契约测试断言
    /// 本实例的键集合<b>恰好</b>等于
    /// <c>{ nameof(IView.Background), nameof(IView.ClipToBounds) }</c>。
    /// 往这里加键会先让那条测试红掉，等于强制一次 review —— 这正是上面"要克制"
    /// 那条约定从"注释里的规矩"变成"能抓到的失败"的方式。
    /// </para>
    ///
    /// <para>
    /// <b>为什么是 <c>static readonly</c></b>：这是所有 handler 的链式上游的根，
    /// 必须在任何人取快照<b>之前</b>就定型（原因见
    /// <see cref="PropertyMapper.Chained"/> 的注释：下游快照不会因上游后置变更而失效）。
    /// 声明为 <c>readonly</c> 之后，连"整体换掉一个 ViewMapper 实例"这种玩法也被排除，
    /// 于是"上游在静态构造期一次建好"这条约束在类型层面就成立了。
    /// </para>
    /// </summary>
    public static readonly IPropertyMapper<IVirtualView, IViewHandler> ViewMapper = new PropertyMapper<IVirtualView, IViewHandler>
    {
        // 背景填充：所有视图共有，所以挂在全局上游 —— 八个平台的 handler 一次到位，
        // 不需要每个 handler 各自再注册一遍。
        //
        // 这里只做"取值 + 转交"这一步，怎么落地由各 Bridge 的 IBackgroundSetter 决定
        // （见 MapBackground 与 IBackgroundSetter 的注释）。
        [nameof(IView.Background)] = MapBackground,

        // 裁剪到自己的边界：同样所有视图共有，同样挂全局上游（理由见本属性的 XML 注释）。
        // 同样只做"取值 + 转交"，怎么落地由各 Bridge 的 IClipBoundsSetter 决定。
        //
        // 与背景的**唯一**语义差别：本属性的默认值是 true（一个"主张"）而不是 null（"不干预"），
        // 所以这条映射在 handler 装配时必然把 true 送进平台一次 —— 对原生默认值在另一侧的
        // 四个平台（GTK4 / WinUI / iOS / macOS）来说，那一次调用就是"打开裁剪"本身。
        [nameof(IView.ClipToBounds)] = MapClipToBounds,

        // 鼠标光标：同样所有视图共有，同样挂全局上游（理由见 IView.Cursor 的 XML 注释）。
        // 同样只做"取值 + 转交"，怎么落地由各 Bridge 的 ICursorSetter 决定。
        //
        // 与背景的**唯一**语义差别：本属性的默认值是 null（"不干预"），与背景同；
        // 但在框架侧这里先把 null 收敛成 CursorShape.Default 再下发 ——
        // 因为 ICursorSetter.SetCursor 的契约是非空枚举值（见该接口注释）。
        [nameof(IView.Cursor)] = MapCursor,

        // 可聚焦：同样所有视图共有，同样挂全局上游（理由见 IView.Focusable 的 XML 注释）。
        // 同样只做"取值 + 转交"，怎么落地由各 Bridge 的 IFocusSetter 决定。
        //
        // ⚠️ 这是键空间白名单自建立以来的第二次扩容（第一次是 Cursor）。
        // 入选理由：①"这个视图能不能被聚焦"在八个平台上是同一个概念（Core 焦点状态
        // 要与原生焦点双向同步，宿主原生默认不可聚焦的平台必须能被打开这个位）；
        // ② 它是布尔属性、无形态、无平台特有取值 —— 满足"语义跨平台一致"的门槛。
        // 契约闸门见 MapperContractTests.ViewMapper_键空间必须保持最小（已同步更新）。
        [nameof(IView.Focusable)] = MapFocusable,
    };

    /// <summary>
    /// <see cref="IView.Background"/> 的框架侧处理：把 <see cref="Brush"/> 原样转交给平台。
    ///
    /// <para>
    /// <b>为什么框架侧不替平台做"统一判定"</b>（这条与最初的设想相反，2026-09 修正）：
    /// 加入线性渐变之前，这里做的是 <c>view.Background.AsSolidColor()</c> ——
    /// 因为"哪种 Brush 能落地"当时对八个平台<b>是同一个答案</b>（只有纯色）。
    /// 但渐变一来这个前提就没了：CSS 系平台天然会画渐变，
    /// 而 WinForms 的 <c>Panel</c> 连背景画笔属性都没有，必须自己挂 <c>Paint</c> 自绘。
    /// 支持矩阵一分裂，"框架侧统一判定"就退化成"替所有平台挑一个最小公倍数"，
    /// 结果是把每个平台都拉到最弱那个的水平 —— 与"混合框架要榨出平台原生能力"的立场相悖。
    /// </para>
    ///
    /// <para>
    /// 所以本方法现在的职责收缩成两件事：<b>取值</b>、<b>转交</b>。
    /// 这也修正了本文件早先的一条判断：那时写的是"将来加入渐变时……
    /// 平台侧的签名不必变"，而实际演进结论是<b>签名必须变</b> ——
    /// <see cref="IBackgroundSetter.SetBackground"/> 已由 <c>Color?</c> 改为
    /// <see cref="Brush"/>，否则平台永远拿不到渐变。
    /// 留下这段记录，是因为"当时为什么那样想"与"后来为什么改"同样重要。
    /// </para>
    ///
    /// <para>
    /// <b>平台侧如何接管</b>：平台 handler 实现 <see cref="IBackgroundSetter"/> 即可 ——
    /// 框架侧在 <see cref="IViewHandler"/> 这层拿不到平台视图的具体类型
    /// （<see cref="IPlatformView.View"/> 是无类型的 <c>object?</c>），
    /// 所以用能力查询代替类型判断。两个原则：handler 没声明能力就静默不画背景；
    /// handler 认不出的 Brush 形态也降级为不干预。
    /// 两条都不是错误，而是可降级 —— 与 <see cref="LayoutCommands"/> 的态度一致。
    /// </para>
    /// </summary>
    static void MapBackground(IViewHandler handler, IVirtualView virtualView)
    {
        // 平台侧没声明自己会画背景，就什么都不做（可降级能力，与 LayoutCommands 的态度一致）。
        if (handler is not IBackgroundSetter setter) return;

        // IVirtualView 只承诺 Handler / Parent（见 IVirtualView 的定义），
        // Background 在 IView 上，所以这里必须转一次。
        // 框架里所有能上屏的视图都实现了 IView，转不过去说明是个不含布局语义的视图，直接跳过。
        if (virtualView is not IView view) return;

        setter.SetBackground(view.Background);
    }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的框架侧处理：把 <c>bool</c> 原样转交给平台。
    ///
    /// <para>
    /// 与 <see cref="MapBackground"/> 完全同形（能力查询 + 静默降级），
    /// <b>唯一的实质差别是这里必然送出一个非默认的平台值</b>：
    /// <see cref="IView.ClipToBounds"/> 的默认值是 <c>true</c> 而不是 <c>null</c>，
    /// 于是 handler 装配时（<see cref="SetVirtualView"/> 会执行全部注册的映射动作）
    /// 这一条一定会被走到一次。<b>那一次调用是有意义的</b> ——
    /// GTK4 / WinUI / iOS / macOS 四桥的原生默认值在"不裁"一侧，
    /// 收到这个 <c>true</c> 才是它们打开裁剪的时机。
    /// </para>
    ///
    /// <para>
    /// <b>为什么框架侧不替平台判断"能不能裁"</b>：八个平台的支持矩阵本来就不同
    /// —— WinForms 物理上关不掉、GTK3 没有已验证的关闭路径、GTK4 双向都行。
    /// 在框架侧统一判定只会把每个平台拉到最弱那个的水平（与
    /// <see cref="MapBackground"/> 里"渐变"那条判断同一结论）。
    /// 所以这里只做"取值 + 转交"，能不能落地由各 Bridge 的
    /// <see cref="IClipBoundsSetter"/> 实现自己决定，并在那边写明降级原因。
    /// </para>
    /// </summary>
    static void MapClipToBounds(IViewHandler handler, IVirtualView virtualView)
    {
        // 与背景同一条闸门：平台侧没声明能力就什么都不做（可降级能力，不抛不警告）。
        // 遇到"设了没效果"时，判据是**先查目标 handler 有没有声明 IClipBoundsSetter**，
        // 而不是去查映射键 —— 键一定在（它在全局上游上）。
        if (handler is not IClipBoundsSetter setter) return;

        // IVirtualView 只承诺 Handler / Parent；ClipToBounds 在 IView 上，所以必须转一次。
        // 转不过去说明这是个不含布局语义的视图（没有 LayoutRect 可言），直接跳过。
        if (virtualView is not IView view) return;

        setter.SetClipToBounds(view.ClipToBounds);
    }

    /// <summary>
    /// <see cref="IView.Cursor"/> 的框架侧处理：把 <see cref="CursorShape"/> 原样转交给平台。
    ///
    /// <para>
    /// <b>与 <see cref="MapBackground"/> / <see cref="MapClipToBounds"/> 完全同形</b>
    /// （能力查询 + 静默降级）。<b>唯一的实质差别</b>：本属性默认值是 <c>null</c>，
    /// 在这里先收敛成 <see cref="CursorShape.Default"/> 再下发 ——
    /// 因为 <see cref="ICursorSetter.SetCursor"/> 的契约是非空枚举值
    /// （见该接口注释里"为什么参数不是可空"那段）。
    /// </para>
    ///
    /// <para>
    /// <b>平台能力差异</b>：iOS / Android 的 handler <b>不实现</b><see cref="ICursorSetter"/>
    /// （手机端无系统光标概念），本方法在那些平台上静默返回 ——
    /// 与 <see cref="ClickEventArgs"/> 注释里"iOS 不报坐标"是同一种诚实降级。
    /// </para>
    /// </summary>
    static void MapCursor(IViewHandler handler, IVirtualView virtualView)
    {
        // 与背景同一条闸门：平台侧没声明能力就什么都不做（可降级能力，不抛不警告）。
        if (handler is not ICursorSetter setter) return;

        // IVirtualView 只承诺 Handler / Parent；Cursor 在 IView 上，所以必须转一次。
        // 转不过去说明这是个不含布局语义的视图，直接跳过。
        if (virtualView is not IView view) return;

        // null 收敛到 Default —— 让 ICursorSetter 拿到的一定是非空枚举值。
        // 这是 ICursorSetter.SetCursor 契约的对应物（见该接口的"为什么参数不是可空"）。
        setter.SetCursor(view.Cursor ?? CursorShape.Default);
    }

    /// <summary>
    /// <see cref="IView.Focusable"/> 的框架侧处理：把布尔值原样转交给平台。
    ///
    /// <para>
    /// 与背景 / 光标同一条闸门：平台侧没声明 <see cref="IFocusSetter"/> 就什么都不做
    /// （可降级能力，不抛不警告）。典型场景：GTK 容器 widget、WinForms Panel
    /// 原生没有"可聚焦"位（或默认为关），声明了本接口才能让 Core 焦点
    /// （<see cref="IView.Focus"/> / Tab 遍历）真正落到原生焦点上；
    /// 原生控件自己就带聚焦位的（按钮、输入框），桥可以不声明 —— 那边的原生默认即正确。
    /// </para>
    /// </summary>
    static void MapFocusable(IViewHandler handler, IVirtualView virtualView)
    {
        // 平台侧没声明能力就什么都不做（可降级能力，不抛不警告）。
        if (handler is not IFocusSetter setter) return;

        // IVirtualView 只承诺 Handler / Parent；Focusable 在 IView 上，所以必须转一次。
        if (virtualView is not IView view) return;

        setter.SetFocusable(view.Focusable);
    }

    /// <summary>
    /// 所有 Handler 共同的命令映射上游。同样全局共享，且同样必须以
    /// <c>static readonly</c> 在静态构造期一次成型 —— 理由见
    /// <see cref="PropertyMapper.Chained"/> 与 <see cref="ViewMapper"/> 的说明。
    ///
    /// <para>
    /// 目前它是<b>空链</b>（不含任何键）：布局类命令（<see cref="LayoutCommands"/>）
    /// 各平台落地方式不同，由各桥自己的平台级 mapper 提供。
    /// 保持空是有意的选择 —— 一旦这里有了键，八个平台的所有 handler 都会执行它。
    /// </para>
    /// </summary>
    public static readonly ICommandMapper<IVirtualView, IViewHandler> ViewCommandMapper = new CommandMapper<IVirtualView, IViewHandler>();

    internal readonly IPropertyMapper _defaultMapper;
    internal readonly ICommandMapper? _commandMapper;
    internal IPropertyMapper _mapper;

    public IVirtualView? VirtualView { get; private protected set; }
    public IPlatformView? PlatformView { get; private protected set; }

    public void SetVirtualView(IVirtualView virtualView)
    {
        _ = virtualView ?? throw new ArgumentNullException(nameof(virtualView));

        if (VirtualView == virtualView)
            return;

        var oldVirtualView = VirtualView;
        _focusBinding?.Dispose(); _focusBinding = null;

        bool setupPlatformView = oldVirtualView == null;

        VirtualView = virtualView;
        if (PlatformView is null)
        {
            //_handlerState = ElementHandlerState.Connecting;
            PlatformView = CreatePlatformElement();
        }
        else
        {
            //_handlerState = ElementHandlerState.Reconnecting;
        }

        if (VirtualView.Handler != this)
            VirtualView.Handler = this;

        // We set the previous virtual view to null after setting it on the incoming virtual view.
        // This makes it easier for the incoming virtual view to have influence
        // on how the exchange of handlers happens.
        // We will just set the handler to null ourselves as a last resort cleanup
        if (oldVirtualView?.Handler != null)
            oldVirtualView.Handler = null;

        if (setupPlatformView)
            ConnectHandler(VirtualView, PlatformView);

        _mapper = _defaultMapper;
        _mapper.UpdateProperties(this, VirtualView);
        if (VirtualView is IView view && FocusAdapter is { } focus)
            _focusBinding = focus.Bind(view, PlatformView);

        // 原生元素已产生、绑定已建立、属性已映射完 —— 到这里"绑定变化"才算兑现
        //（契约与"为什么不是映射之前"见 View.PlatformChanged）。
        (VirtualView as View)?.OnPlatformChanged();
    }

    public void UpdateValue(string property)
    {
        if (VirtualView == null)
            return;

        _mapper?.UpdateProperty(this, VirtualView, property);
    }

    public bool Invoke(string command, object? args = null)
    {
        if (VirtualView == null)
            return false;

        if (_commandMapper?.Invoke(this, VirtualView, command, args) == true) return true;
        return command == nameof(IView.Focus) && PlatformView is { } platform && FocusAdapter?.RequestFocus(platform) == true;
    }

    void IViewHandler.DisconnectHandler()
    {
        _focusBinding?.Dispose(); _focusBinding = null;
        if (PlatformView != null)
        {
            // We set the PlatformView to null so no one outside of this handler tries to access
            // PlatformView. PlatformView access should be isolated to the instance passed into
            // DisconnectHandler
            var oldPlatformView = PlatformView;
            PlatformView = null;
            var oldVirtualView = VirtualView;
            VirtualView = null;
            DisconnectHandler(oldVirtualView!, oldPlatformView);
        }

        //_handlerState = ElementHandlerState.Disconnected;
    }

    private protected abstract IPlatformView OnCreatePlatformElement();
    IPlatformView CreatePlatformElement() => OnCreatePlatformElement();

    private protected abstract void OnConnectHandler(IVirtualView virtualView, IPlatformView platformView);
    void ConnectHandler(IVirtualView virtualView, IPlatformView platformView) => OnConnectHandler(virtualView, platformView);

    private protected abstract void OnDisconnectHandler(IVirtualView virtualView, IPlatformView platformView);
    void DisconnectHandler(IVirtualView virtualView, IPlatformView platformView)
    {
        OnDisconnectHandler(virtualView, platformView);
        platformView.Dispose();
        // VirtualView has already been changed over to a new handler
        if (virtualView != null && virtualView.Handler == this)
            virtualView.Handler = null;

        // 绑定被摘掉：同样是一次"变化"（契约见 View.PlatformChanged）。
        // 放在最后 —— 此刻 Handler 已是 null，回调里读 Handler?.PlatformView 得到 null，
        // 正是"现在没有原生元素了"这个状态。
        (virtualView as View)?.OnPlatformChanged();
    }
}
