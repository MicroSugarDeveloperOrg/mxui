using CoreGraphics;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// 窗口"内容区"宿主视图：钉在根视图的安全区（Safe Area）上，作为 mxui 的布局根。
///
/// ── 为什么需要它 ─────────────────────────────────────────────────────────────
/// iOS 的 UIWindow 是**整屏**的：顶部含状态栏 / Dynamic Island，底部含 Home Indicator。
/// 而 mxui 的"窗口内容区"语义应当对齐桌面平台的 client area —— 也就是这些系统区域
/// **之外**的可用矩形。
///
/// 之前内容视图是直接 AddSubview 到 vc.View 上的，坐标原点因此等于**屏幕左上角**。
/// 示例里 Button 没有指定位置（默认 (0,0)），结果就正好压在状态栏下面：
/// 文字和灵动岛/时钟重叠，且该区域被系统占用，点不到。
///
/// ── 做法 ────────────────────────────────────────────────────────────────────
/// 用这个宿主视图当布局根，以 Auto Layout 把它钉死在 SafeAreaLayoutGuide 的四边。
/// 宿主因此拿到安全区矩形的实际 frame，而它内部的子视图仍按 mxui 现有的手工 Frame
/// 方式摆放 —— 于是子视图的 (0,0) 就等于安全区左上角，正好落在灵动岛下方。
///
/// 用约束而不是手工算 frame（例如读 SafeAreaInsets 再赋值），是为了让旋转、来电横幅、
/// 分屏、不同机型（刘海 / 灵动岛 / iPad / 无 Home Indicator 的老机型）造成的 inset
/// 变化全部由 UIKit 自动重算，不需要再手写回调去同步。
///
/// ── 它同时是"客户区尺寸"的来源 ──────────────────────────────────────────────
/// Core 的 <c>IWindow.ClientWidth/ClientHeight</c> 定义的正是"客户区（不含标题栏与边框）"，
/// macOS 用 <c>NSWindow.ContentView.Frame</c> 实现同一语义。iOS 对应的就是这块安全区矩形，
/// 因此宿主在 <see cref="LayoutSubviews"/> 中把 bounds 通过 <see cref="BoundsResolved"/>
/// 回写上去 —— 在此之前 iOS 从未回写过这两个属性，上层无从知道内容区到底多大。
///
/// ── 两点注意 ────────────────────────────────────────────────────────────────
/// 1. 只把**宿主自己**设成 TranslatesAutoresizingMaskIntoConstraints = false。
///    内容视图必须保持 true，否则它由 MapWidth / MapHeight 手工设置的 Frame 会失效
///    （Auto Layout 会用 0 尺寸约束覆盖掉它，表现为内容消失或撑满）。
/// 2. ClipsToBounds = true 让"能画出来的范围"和"能点到的范围"严格一致：
///    UIView 的命中测试本来就以 superview 的 bounds 为界，不裁剪的话会出现
///    "看得见但点不到"的溢出内容，反而更难排查。
/// </summary>
internal sealed partial class SafeAreaContentHost : UIView
{
    private bool? _appliedDark;

    internal static UIUserInterfaceStyle StyleFor(bool? dark) => dark switch
    {
        true => UIUserInterfaceStyle.Dark,
        false => UIUserInterfaceStyle.Light,
        null => UIUserInterfaceStyle.Unspecified
    };

    internal void ApplyApplicationTheme(bool? dark)
    {
        if (dark == _appliedDark) return;
        _appliedDark = dark;
        OverrideUserInterfaceStyle = StyleFor(dark);
    }

    private SafeAreaContentHost()
    {
        TranslatesAutoresizingMaskIntoConstraints = false;
        ClipsToBounds = true;
    }

    private NSLayoutConstraint[]? _safeConstraints, _edgeConstraints;
    private bool _autoSafeAreaPadding = true;
    private UIView? _topScrim, _bottomScrim;

    /// <summary>TopLevel.AutoSafeAreaPadding: false pins the host to the window edges (content under the bars).</summary>
    internal void SetAutoSafeAreaPadding(bool value)
    {
        if (_autoSafeAreaPadding == value || _safeConstraints is null || _edgeConstraints is null) return;
        _autoSafeAreaPadding = value;
        NSLayoutConstraint.DeactivateConstraints(value ? _edgeConstraints : _safeConstraints);
        NSLayoutConstraint.ActivateConstraints(value ? _safeConstraints : _edgeConstraints);
        Superview?.SetNeedsLayout();
    }

    /// <summary>TopLevel.SystemBarColor: fills behind the status bar and home indicator (outside the safe area), below
    /// the content; null removes the fills.</summary>
    internal void SetSystemBarColor(UIColor? color)
    {
        if (Superview is not { } root) return;
        if (color is null) { _topScrim?.RemoveFromSuperview(); _bottomScrim?.RemoveFromSuperview(); _topScrim = _bottomScrim = null; return; }
        (_topScrim ??= Scrim(root, top: true)).BackgroundColor = color;
        (_bottomScrim ??= Scrim(root, top: false)).BackgroundColor = color;
    }
    private UIView Scrim(UIView root, bool top)
    {
        var scrim = new UIView { TranslatesAutoresizingMaskIntoConstraints = false, UserInteractionEnabled = false };
        root.InsertSubviewBelow(scrim, this);
        NSLayoutConstraint.ActivateConstraints(new[]
        {
            scrim.LeadingAnchor.ConstraintEqualTo(root.LeadingAnchor), scrim.TrailingAnchor.ConstraintEqualTo(root.TrailingAnchor),
            top ? scrim.TopAnchor.ConstraintEqualTo(root.TopAnchor) : scrim.TopAnchor.ConstraintEqualTo(root.SafeAreaLayoutGuide.BottomAnchor),
            top ? scrim.BottomAnchor.ConstraintEqualTo(root.SafeAreaLayoutGuide.TopAnchor) : scrim.BottomAnchor.ConstraintEqualTo(root.BottomAnchor),
        });
        return scrim;
    }

    /// <summary>
    /// 宿主尺寸解析后的回调，参数是宿主自身的 bounds（单位 pt）。
    ///
    /// 由 <c>WindowHandler.AttachContent</c> 挂上，用于把"窗口客户区尺寸"回写到
    /// <see cref="IWindow.ClientWidth"/> / <see cref="IWindow.ClientHeight"/> ——
    /// Core 里这两个属性的语义正是"客户区（不含标题栏与边框）"，而 iOS 的
    /// 客户区就是这块安全区矩形，所以宿主是唯一权威的来源。
    ///
    /// 之所以在 <see cref="LayoutSubviews"/> 里回调，而不是挂载时读一次：
    /// 挂载时视图可能还没进窗口，bounds 还是 0；约束要到布局阶段才解出真实尺寸。
    /// 放在这里还能顺带覆盖旋转、来电横幅、分屏等会改变安全区的场景。
    /// </summary>
    internal Action<CGRect>? BoundsResolved { get; set; }
    internal IReadOnlyList<WindowLayoutFeature>? WindowLayoutFeatures { get; private set; }
    partial void ReconnectWindowLayoutFeatures();
    partial void ResolveWindowLayoutFeatures();

    /// <summary>
    /// 硬件键盘按键回调：参数是 Core 的按键事件参数与"是按下还是抬起"。
    ///
    /// 由 <c>WindowHandler.AttachContent</c> 挂上，转交给 <c>IView.OnKeyDown</c> /
    /// <c>OnKeyUp</c>（Core 再路由到焦点视图并冒泡）。与 <see cref="BoundsResolved"/>
    /// 同一种形态：宿主只负责"收到原生事件"，不判断该怎么用。
    /// </summary>
    internal Action<KeyEventArgs, bool>? KeyEvent { get; set; }

    /// <summary>
    /// 键盘事件要到达本视图，它必须能成为第一响应者 —— UIKit 的
    /// <c>Presses*</c> 回调只沿<b>响应者链</b>递送，默认 <c>UIView</c> 是 <c>false</c>，
    /// 也就是压根收不到。这是 iOS 键盘桥最容易漏的一步。
    /// </summary>
    public override bool CanBecomeFirstResponder => true;

    /// <summary>
    /// 进窗口时主动抢第一响应者。只有当"没有别的视图更该拿焦点"时才抢 ——
    /// 用 <c>BecomeFirstResponder()</c> 的返回值判断：已有第一响应者时
    /// UIKit 会拒绝，此时不应强行夺焦（例如桥里将来出现的原生输入控件）。
    /// </summary>
    public override void MovedToWindow()
    {
        base.MovedToWindow();
        ReconnectWindowLayoutFeatures();
        if (Window is not null && !IsFirstResponder) BecomeFirstResponder();
    }

    // —— 硬件键盘（B 通道）——
    //
    // 职责边界（与八个桥一致）：宿主只把原生按键**原样**报出去（不解析焦点、
    // 不做快捷键匹配），并如实回传"有没有被 Core 拦截"；焦点视图 → 冒泡 → 窗口级、
    // Tab 遍历，全部在 Core 里完成。
    //
    // 这里覆盖的是 UIResponder 的 Presses* 系列（iOS 13.4+ 的硬件键盘通道）。
    // 不用 UIKeyCommand：那是"逐条声明要监听哪几个组合键"，既报不全也拦不住默认行为，
    // 与"窗口级按键路由"的诉求正好相反。

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        // 未被 Core 拦截才交回 UIKit。**必须交回** —— 否则系统级的组合键
        //（Cmd+H 回主屏、Cmd+Tab 切换应用）会一起失效，那对用户是"键盘坏了"。
        if (!RoutePresses(presses, isDown: true)) base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!RoutePresses(presses, isDown: false)) base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        // 取消（来电、切后台、手势抢占）一律按抬起处理：跟踪态里留着它就会变成幽灵键。
        // 无条件交回 UIKit —— 取消不是应用能"拦"的事件。
        RoutePresses(presses, isDown: false);
        base.PressesCancelled(presses, evt);
    }

    /// <summary>把一批原生按下/抬起交给 Core。返回"其中有没有被拦截的"。</summary>
    bool RoutePresses(NSSet<UIPress> presses, bool isDown)
    {
        // UIPress.Key / UIKey 是 iOS 13.4 才引入的（更早的版本只能靠 UIKeyCommand），
        // 而本桥最低支持 13.0 ⇒ 在这里做一次运行时守卫，旧系统上如实"什么都不做"。
        // 顺带这一句也让编译器认清 UIPress.Key 的可用性（CA1416 在守卫之内自动安静）。
        if (!OperatingSystem.IsIOSVersionAtLeast(13, 4)) return false;

        bool handled = false;
        foreach (var press in presses)
        {
            // 非键盘的按压（遥控器方向键、Apple Pencil 等）没有 Key，跳过。
            if (press.Key is not { } nativeKey) continue;

            var key = IosKeyMap.ToKey(nativeKey.KeyCode);

            // 跟踪态要在"译不出"之前更新吗？不 —— 译不出的键 Core 根本不认识，
            // 记进去只会让 A 通道报出一个应用枚举里没有的值（HashSet 里存了也没人查得到），
            // 所以与 B 通道一样在 None 处就停。
            if (key == Input.Key.None) continue;

            if (isDown) KeyboardState.Press(key);
            else KeyboardState.Release(key);

            // UIPress 不提供自动重复信息，如实报 false（而非猜一个 true）。
            var args = new KeyEventArgs(key, IosKeyMap.ToModifiers(nativeKey.ModifierFlags));
            KeyEvent?.Invoke(args, isDown);
            handled |= args.Handled;
        }
        return handled;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        ResolveWindowLayoutFeatures();

        // 值没变时 BindableProperty 自身会短路，所以这里不必再比一次。
        BoundsResolved?.Invoke(Bounds);
    }

    /// <summary>
    /// 取得（必要时创建）<paramref name="rootView"/> 下的内容宿主。
    /// 宿主是幂等的：重复调用只会返回同一个实例，不会叠加视图层级。
    /// </summary>
    /// <param name="rootView">窗口根视图控制器的 View，即整屏视图。</param>
    internal static SafeAreaContentHost GetOrCreate(UIView rootView)
    {
        ArgumentNullException.ThrowIfNull(rootView);

        foreach (var sub in rootView.Subviews)
        {
            if (sub is SafeAreaContentHost existing) return existing;
        }

        var host = new SafeAreaContentHost();
        rootView.AddSubview(host);

        // 四边对齐安全区。这里刻意不在创建时读取 SafeAreaInsets —— 此刻视图可能
        // 还没进窗口，读到的会是 0；交给约束在布局阶段解析即可。
        host._safeConstraints = new[]
        {
            host.TopAnchor.ConstraintEqualTo(rootView.SafeAreaLayoutGuide.TopAnchor),
            host.LeadingAnchor.ConstraintEqualTo(rootView.SafeAreaLayoutGuide.LeadingAnchor),
            host.TrailingAnchor.ConstraintEqualTo(rootView.SafeAreaLayoutGuide.TrailingAnchor),
            host.BottomAnchor.ConstraintEqualTo(rootView.SafeAreaLayoutGuide.BottomAnchor),
        };
        // AutoSafeAreaPadding=false (TopLevel): the same host pinned to the window edges instead.
        host._edgeConstraints = new[]
        {
            host.TopAnchor.ConstraintEqualTo(rootView.TopAnchor), host.LeadingAnchor.ConstraintEqualTo(rootView.LeadingAnchor),
            host.TrailingAnchor.ConstraintEqualTo(rootView.TrailingAnchor), host.BottomAnchor.ConstraintEqualTo(rootView.BottomAnchor),
        };
        NSLayoutConstraint.ActivateConstraints(host._safeConstraints);

        return host;
    }
}
