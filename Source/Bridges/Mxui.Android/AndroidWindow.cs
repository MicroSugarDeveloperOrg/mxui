using Android.Views;
using AppContext = Android.Content.Context;
using AndroidDrawable = Android.Graphics.Drawables.Drawable;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// 统一包装 Activity（主窗口）和 Dialog（子窗口），提供 IWindow 映射所需的统一操作接口。
/// Android 无桌面 Window 概念：主窗口 = Activity，子窗口 = Dialog。
/// </summary>
public partial class AndroidWindow : IDisposable
{
    private readonly Activity? _activity;
    private Dialog? _dialog;
    private string? _dialogTitle;
    private bool _disposed;
    internal Action? ActivityClosed { get; set; }
    // Borrow the original themed drawable; clearing the Window background leaves
    // scrolled pixels uncleared when a GLSurfaceView is composed in a separate surface.
    private AndroidDrawable? _defaultBackground;
    private bool _hasExplicitBackground;
    // The separate application title band uses the native theme below custom pixels.
    // Overlay omits this fill; user-declared title content is always painted above it.
    internal global::Android.Graphics.Color? ClientTitleBackground =>
        (_defaultBackground as global::Android.Graphics.Drawables.ColorDrawable)?.Color;
    internal WindowEnvironmentSnapshot EnvironmentSnapshot { get; set; }

    /// <summary>主窗口模式：包装 Activity</summary>
    public AndroidWindow(Activity activity)
    {
        _activity = activity ?? throw new ArgumentNullException(nameof(activity));
        _defaultBackground = Window?.DecorView?.Background;
        ConfigureInputPaneLayout();
    }

    /// <summary>子窗口模式：包装 Dialog</summary>
    public AndroidWindow(Dialog dialog)
    {
        _dialog = dialog ?? throw new ArgumentNullException(nameof(dialog));
        _defaultBackground = Window?.DecorView?.Background;
        ConfigureInputPaneLayout();
    }

    private void ConfigureInputPaneLayout()
    {
        // Let client-area/insets layout make room for IME. Android's automatic
        // pan can otherwise move the title band and its safe-area origin too.
        // Preserve an application's explicit native adjustment and state flags.
        if (Window is { Attributes: { } attributes } window &&
            (attributes.SoftInputMode & SoftInput.MaskAdjust) == SoftInput.AdjustUnspecified)
            window.SetSoftInputMode((attributes.SoftInputMode & ~SoftInput.MaskAdjust) | SoftInput.AdjustResize);
    }

    public Activity? Activity => _activity;
    public Dialog? Dialog => _dialog;
    public bool IsActivity => _activity is not null;
    public bool IsDialog => _dialog is not null;

    /// <summary>底层 Android Window（Activity.Window 或 Dialog.Window）</summary>
    public Window? Window => _activity?.Window ?? _dialog?.Window;

    /// <summary>上下文（Activity 或 Dialog 自身的 Context）</summary>
    public AppContext? Context => (AppContext?)(object?)_activity ?? (AppContext?)(object?)_dialog?.Context;

    // —— 统一操作 ——

    /// <summary>
    /// 把某个视图设为 Activity / Dialog 的内容。
    ///
    /// <para>
    /// <b>幂等</b>：已经是当前内容视图时直接返回，不重复挂载。
    /// </para>
    ///
    /// <para>
    /// 为什么需要这个幂等：内容视图的挂载有两个潜在入口 ——
    /// <c>WindowHandler.AttachContent</c>（随 <c>Content</c> 属性映射走，是完整"附着"动作，
    /// 还要挂 insets 监听器与 LayoutChange 并回写客户区）与
    /// <c>ApplicationLifeCycle.StartApplication</c>（启动时兜底）。
    /// <c>Activity.SetContentView</c> 对<b>已被自己持有</b>的视图再调一次，
    /// 会走 <c>DecorView.addView</c> 把同一个 View 重新 attach，
    /// 实测视图层级里因此出现多个平级的 FrameLayout 兄弟节点（本该只有 Mxui 根视图一个）。
    /// </para>
    /// </summary>
    public void SetContentView(NAndroid.Views.View view)
    {
        // NAndroid.Resource.Id.Content 就是 android.R.id.content，
        // 拿它的直接子视图与待设视图比对：同一个就不动。
        if (ReferenceEquals(ContentView, view) || ContentView is ViewGroup { ChildCount: 1 } frame && ReferenceEquals(frame.GetChildAt(0), view)) return;

        if (_activity is not null) _activity.SetContentView(view);
        else _dialog?.SetContentView(view);
    }

    public NAndroid.Views.View? ContentView
    {
        get => _activity?.FindViewById<NAndroid.Views.View>(NAndroid.Resource.Id.Content)
               ?? _dialog?.FindViewById<NAndroid.Views.View>(NAndroid.Resource.Id.Content);
    }

    public string? Title
    {
        get => _activity?.Title ?? _dialogTitle;
        set
        {
            var title = value ?? string.Empty;
            if (_activity is not null) _activity.Title = title;
            else if (_dialog is not null) _dialog.SetTitle(title);
            _dialogTitle = title;
        }
    }

    public void Show()
    {
        if (_dialog is not null) _dialog.Show();
    }

    public void Hide()
    {
        if (_dialog is not null) _dialog.Hide();
        else _activity?.MoveTaskToBack(true);
    }

    public void Close()
    {
        if (_dialog is not null) { _dialog.Dismiss(); return; }
        _activity?.Finish();
    }

    public void Activate() { }

    // —— Window 级属性 ——
    public float Alpha
    {
        get
        {
            var attrs = Window?.Attributes;
            return attrs?.Alpha ?? 1f;
        }
        set
        {
            if (Window is { } win)
            {
                var attrs = win.Attributes ?? new WindowManagerLayoutParams();
                attrs.Alpha = value;
                win.Attributes = attrs;
            }
        }
    }

    public void SetGravity(GravityFlags gravity)
    {
        if (Window is { } win)
        {
            var attrs = win.Attributes ?? new WindowManagerLayoutParams();
            attrs.Gravity = gravity;
            win.Attributes = attrs;
        }
    }

    public void SetSize(int width, int height)
    {
        if (Window is { } win)
        {
            var attrs = win.Attributes ?? new WindowManagerLayoutParams();
            if (width > 0) attrs.Width = width;
            if (height > 0) attrs.Height = height;
            win.Attributes = attrs;
        }
    }

    public void SetPosition(int x, int y)
    {
        if (Window is { } win)
        {
            var attrs = win.Attributes ?? new WindowManagerLayoutParams();
            attrs.X = x;
            attrs.Y = y;
            attrs.Gravity = GravityFlags.Top | GravityFlags.Left;
            win.Attributes = attrs;
        }
    }

    public (int X, int Y) GetPosition()
    {
        var attrs = Window?.Attributes;
        return (attrs?.X ?? 0, attrs?.Y ?? 0);
    }

    public (int Width, int Height) GetSize()
    {
        var attrs = Window?.Attributes;
        return (attrs?.Width ?? 0, attrs?.Height ?? 0);
    }

    // —— 安全区（系统栏占掉的边距） ——
    //
    // 语义与 iOS 的 safeAreaInsets 对齐：**平台回报**给应用"系统在这几条边上占了多少"，
    // 应用据此决定内容要不要避开。工程上唯一的真相源是 WindowInsets（见 WindowHandler），
    // 这里只做"存 + 报"，不做任何推算。
    //
    // 单位统一是 **dp**（逻辑单位），与虚拟窗口的 ClientWidth/ClientHeight 同一套单位 ——
    // 用户拿到就能直接和布局尺寸相加减，不用自己除 density。
    // （px→dp 的换算在 WindowHandler 里走 Dpi.ToDp —— 桥内唯一的密度出口，见 Dpi.cs。）

    /// <summary>上边：状态栏 + ActionBar（若 Activity 带 ActionBar）所占地高度，单位 dp。</summary>
    public double SafeAreaTop { get; internal set; }

    /// <summary>
    /// 下边：导航栏（手势横条 / 三键按钮条）所占高度，单位 dp。
    ///
    /// <para>
    /// 这块区域和其余三边一样<b>计入可用矩形的扣减</b>：客户区高度 =
    /// 帧高 − <c>SafeAreaTop</c> − <c>SafeAreaBottom</c>，再经 <c>MapSetFrame</c>
    /// 把内容根整体平移 <c>SafeAreaTop</c>。合起来的效果是内容落在
    /// <c>[SafeAreaTop, 帧高 − SafeAreaBottom]</c> 这段区间里，横条之下不会有可交互元素。
    /// </para>
    ///
    /// <para>
    /// 详见 <c>WindowHandler.AttachContent</c> 的说明（那里有实机测量的硬数据）。
    /// </para>
    /// </summary>
    public double SafeAreaBottom { get; internal set; }

    /// <summary>左边：系统手势感应区所占地宽度，单位 dp。竖屏通常为 0。计入可用矩形扣减。</summary>
    public double SafeAreaLeft { get; internal set; }

    /// <summary>右边：系统手势感应区所占地宽度，单位 dp。竖屏通常为 0。计入可用矩形扣减。</summary>
    public double SafeAreaRight { get; internal set; }

    /// <summary>
    /// 安全区发生变化时触发（旋转、导航栏显示/隐藏、ActionBar 显隐、进入/退出全屏等）。
    /// 参数是变化后的四个值，单位 dp：
    /// <c>(left, top, right, bottom)</c>。
    ///
    /// <para>
    /// 用事件而不是让调用方轮询：insets 本来就是系统推过来的，没有"某个时刻去读一下"的语义。
    /// </para>
    /// </summary>
    public event EventHandler<(double Left, double Top, double Right, double Bottom)>? SafeAreaChanged;

    /// <summary>
    /// 由 <c>Handlers.WindowHandler</c> 在收到 insets 时调用，统一更新四个值并（有变化才）通知。
    /// 内部使用，不走公开面。
    /// </summary>
    internal void UpdateSafeArea(double left, double top, double right, double bottom)
    {
        // 等值短路：insets 回调会跟着旋转/布局反复触发，值没变就不惊动订阅方 ——
        // 与 BindableProperty 的等值短路同一条约定（避免用户侧收到无意义的重复通知）。
        if (SafeAreaLeft == left && SafeAreaTop == top
            && SafeAreaRight == right && SafeAreaBottom == bottom)
        {
            return;
        }

        SafeAreaLeft = left;
        SafeAreaTop = top;
        SafeAreaRight = right;
        SafeAreaBottom = bottom;
        SafeAreaChanged?.Invoke(this, (left, top, right, bottom));
    }

    // —— 背景色 ——
    public void SetBackgroundDrawable(AndroidDrawable? drawable)
    {
        _hasExplicitBackground = drawable is not null; _explicitBackground = drawable;
        ApplyWindowBackground();
        if (!_disposed && Window is { } window) ApplyBarIcons(window);
    }
    internal void UpdateNativeThemeBackground(AndroidDrawable? drawable, bool light)
    {
        if (_disposed) return;
        _defaultBackground = drawable; _lightTheme = light;
        if (!_hasExplicitBackground) ApplyWindowBackground();
        if (Window is { } window) ApplyBarIcons(window);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _dialog?.Dispose();
    }
}
