using Android.Graphics.Drawables;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.Android.AndroidWindow>>;
using MicroSugar.Mxui.Media;
using System.Runtime.CompilerServices;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;
using Android.Views;

namespace MicroSugar.Mxui.Android;

public partial class WindowHandler : ViewHandler<IWindow, PlatformView<AndroidWindow>>, IWindowHandler, IBackgroundSetter, IClipBoundsSetter
{
    public WindowHandler() : base(WindowMapper, WindowCommandMapper) { }
    private IDisposable? _nativeTheme;

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 Android 落地：<b>两个方向都是无操作</b>。
    ///
    /// <para>
    /// 窗口是<b>顶层表面</b>：它的内容被操作系统裁在窗口之内，八平台一致。
    /// <c>true</c> 是既成事实；<c>false</c>（让内容画到窗口之外）在本平台不可能 ——
    /// 这不是"少给了一个属性"，而是"窗口"这个概念本身的约束。
    /// </para>
    ///
    /// <para>
    /// <b>声明本接口只为把结论写成有据可查的</b>：<c>ClipToBounds</c> 在窗口上不构成可配置项，
    /// 与 <see cref="PanelHandler"/> 在 WinForms / GTK3 上的"如实声明 + 如实降级"同一姿态。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 两个方向都无事可做：窗口内容被操作系统裁在窗口之内，false 无任何表达路径。
    }

    public static IPropertyMapper<IWindow, IWindowHandler> WindowMapper = new PropertyMapper<IWindow, IWindowHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IWindow.TitleBarContent)] = MapClientTitleBar,
        [nameof(IWindowTitleBarVisibility.TitleBarVisibility)] = MapClientTitleBar,
        [nameof(IWindow.RequestedTitleBarHeight)] = MapClientTitleBar,
        [nameof(IWindow.TitleBarLayoutMode)] = MapClientTitleBar,
        [nameof(IWindow.IsFullScreen)] = MapClientTitleBar,
        [nameof(IWindowSystemBars.SystemBarColor)] = MapSystemBars,
        [nameof(IWindowSystemBars.AutoSafeAreaPadding)] = MapSystemBars,
        [nameof(IWindow.Title)] = MapTitle,
        [nameof(IWindow.Content)] = MapContent,
        [nameof(IWindow.X)] = MapX,
        [nameof(IWindow.Y)] = MapY,
        [nameof(IWindow.Width)] = MapWidth,
        [nameof(IWindow.Height)] = MapHeight,
        // P0
        [nameof(IWindow.WindowState)] = MapWindowState,
        [nameof(IWindow.TopMost)] = MapTopMost,
        [nameof(IWindow.ShowInTaskbar)] = MapShowInTaskbar,
        [nameof(IWindow.Icon)] = MapIcon,
        [nameof(IWindow.MinWidth)] = MapMinSize,
        [nameof(IWindow.MinHeight)] = MapMinSize,
        [nameof(IWindow.MaxWidth)] = MapMaxSize,
        [nameof(IWindow.MaxHeight)] = MapMaxSize,
        // P1
        [nameof(IWindow.ResizeMode)] = MapResizeMode,
        [nameof(IWindow.WindowStyle)] = MapWindowStyle,
        [nameof(IWindow.Opacity)] = MapOpacity,
        [nameof(IWindow.StartPosition)] = MapStartPosition,
        // P2 Core
        [nameof(IWindow.MaximizeBox)] = MapMaximizeBox,
        [nameof(IWindow.MinimizeBox)] = MapMinimizeBox,
        // 背景已收敛到 IView.Background，由全局 ViewMapper 分发，不再在这里注册。
        [nameof(IWindow.Backdrop)] = MapBackdrop,
        [nameof(IWindow.NativeMenu)] = MapNativeMenu,
        // 有意不注册 IWindow.IsInputTransparent：移动端没有"多窗口叠放、穿透到下层窗口"的语义，
        // 该属性在此平台静默无效果（缺键 → 不抛异常）。详见 IWindow.IsInputTransparent 的注释。
        // 移动端也没有"独立窗口轮廓形状"的概念（应用整屏即窗口），
        // 圆角由控件级 IBorder.CornerRadius 表达；窗口形状能力（SetWindowRgn / Region 一类）
        // 跨平台支持度极差且代价高，已从框架移除。
    };

    public static ICommandMapper<IWindow, IWindowHandler> WindowCommandMapper = new CommandMapper<IWindow, IWindowHandler>(ViewHandler.ViewCommandMapper)
    {
        [TrayCommands.RefreshMenu] = MapRefreshNativeMenu,
        [nameof(IWindow.GetDisplayDensity)] = MapGetDisplayDensity,
        // 屏幕：只剩这一条跟窗口有关 —— 枚举 / 点查询 / 变化通知都是操作系统级能力，
        // 挂在 MxuiApplication.SharedApplication.Displays 上（由 DisplayProvider 注册），
        // 不经这条通道。落地细节（单位换算、工作区报不出）见 Displays.cs。
        [nameof(IWindow.GetCurrentDisplay)] = MapGetCurrentDisplay,
        [WindowEnvironmentRequest.Command] = MapWindowEnvironment,
        [nameof(IWindow.Activate)] = MapActivate,
        [nameof(IWindow.Close)] = MapClose,
        [nameof(IWindow.Show)] = MapShow,
        [nameof(IWindow.Hide)] = MapHide,
        [WindowCapabilitiesRequest.Command] = MapWindowCapabilities,
        [nameof(IWindow.IsTitleBarCustomSupported)] = MapIsTitleBarCustomSupported,
        [nameof(IWindow.IsBackdropSupported)] = MapIsBackdropSupported,
        [nameof(IWindow.IsShapeSupported)] = MapIsShapeSupported,
    };

    protected override PlatformView<AndroidWindow> CreatePlatformElement()
    {
        var activity = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Inherit MxuiActivity, or set it in OnCreate before calling Mxui Build().Run().");

        var window = new AndroidWindow(activity);
        return new PlatformView<AndroidWindow>(window, nint.Zero, window.Dispose);
    }

    protected override void ConnectHandler(IWindow virtualView, PlatformView<AndroidWindow> platformView)
    {
        // 键盘（B 通道）：登记到 MxuiActivity 或自定义宿主的转发入口，
        // 见 AndroidKeyNotifications 的类注释。
        KeyboardState.Clear();
        AndroidKeyNotifications.Dispatcher = RouteNativeKeyEvent;
        AndroidKeyNotifications.BackDispatcher = RouteNativeBack;
        if (platformView.View is { } window)
        {
            if (window.Activity?.ActionBar is { } bar)
            {
                // WindowTitleBarPolicy owns application chrome while this Activity hosts Mxui.
                _nativeActionBarVisible = bar.IsShowing;
                if (bar.IsShowing) bar.Hide();
            }
            _nativeTheme = AndroidNativeAppearance.BindWindow(window);
        }
    }

    protected override void DisconnectHandler(IWindow virtualView, PlatformView<AndroidWindow> platformView)
    {
        _foldObservation?.Dispose(); _foldObservation = null;
        ReleaseClientTitleBar();
        _nativeTheme?.Dispose(); _nativeTheme = null;
        // 先撤转发登记，且**放在守卫之前** —— 它只持有 handler 引用（不碰原生控件），
        // 而且留着会让被复用的 handler 收两份按键。撤销时比对实例，
        // 免得把"后来者的登记"一并抹掉（与 WinForms 桥 RemoveMessageFilter 的位置一致）。
        if (AndroidKeyNotifications.Dispatcher == RouteNativeKeyEvent)
            AndroidKeyNotifications.Dispatcher = null;
        if (AndroidKeyNotifications.BackDispatcher == RouteNativeBack)
            AndroidKeyNotifications.BackDispatcher = null;
        KeyboardState.Clear();

        // 只清缓存：背景挂在平台 Window 上，随窗口一起销毁，不需要（也不该）在这里反写。
        _background = null;
        // 贴图那一格缓存同理 —— 只断引用，不回收 Bitmap（见 ImageDecoder 的所有权注释）。
        _image.Clear();

        // 撤掉 LayoutChange 订阅：闭包一直引用着 virtualView 与内容帧，窗口断开后没有意义。
        // Detach 自身永不抛（见其注释），所以这里不需要再包一层。
        if (platformView.View is { } window && _layoutChangeSubscriptions.TryGetValue(window, out var subscription))
        {
            subscription.Detach();
            _layoutChangeSubscriptions.Remove(window);
        }
    }

    // —— 键盘（B 通道）：窗口级按键 → Core 路由 ——
    //
    // 职责边界（与八个桥一致）：桥只做两件事 —— ①把原生按键**原样**报给
    // IView.OnKeyDown / OnKeyUp（不解析焦点、不做快捷键匹配）；
    // ②按 Core 的裁决回一个"这次按键要不要从平台侧吃掉"。焦点视图 → 冒泡 → 窗口级、
    // Tab 遍历，全部在 Core 里完成。
    //
    // 入口是宿主的 Activity.DispatchKeyEvent（唯一可及的窗口级按键点，见 AndroidKeyNotifications）。

    /// <summary>
    /// <see cref="AndroidKeyNotifications"/> 的目标方法。
    /// </summary>
    /// <returns><c>true</c> = Core 拦下了这次按键。</returns>
    internal bool RouteNativeKeyEvent(KeyEvent? e)
    {
        // ACTION_MULTIPLE 是"一次事件携带多个字符"的旧式批量输入（软键盘在某些实现上会发），
        // 它没有"某一次按下"的时间语义，如实放过（Core 的 KeyDown 是逐次按下语义）。
        if (e is null) return false;
        var isDown = e.Action == KeyEventActions.Down;
        if (!isDown && e.Action != KeyEventActions.Up) return false;

        var virtualView = VirtualView;
        if (virtualView is null) return false;

        var key = AndroidKeyMap.ToKey(e.KeyCode);
        // 框架没建模的键（系统导航键 Back/Home、遥控器与手柄键、手机键盘专用键…）：
        // 既不报给 Core（不猜），也不拦截（系统按原样处理）——
        // 与 KeyEventArgs.Key 的"译不出报 None"同一条立场。
        if (key == Input.Key.None) return false;

        if (isDown) KeyboardState.Press(key);
        else KeyboardState.Release(key);

        // Android 的 RepeatCount 从 0 起算（0 = 首次按下，之后递增）——
        // 与 WinUI 的 CorePhysicalKeyStatus.RepeatCount（从 1 起）差一，别照抄。
        var args = new KeyEventArgs(key, AndroidKeyMap.ToModifiers(e.MetaState), isDown && e.RepeatCount > 0);
        if (isDown) virtualView.OnKeyDown(args);
        else virtualView.OnKeyUp(args);

        return args.Handled;
    }

    private bool RouteNativeBack()
    {
        if (VirtualView is not { } window) return false;
        var down = new KeyEventArgs(Input.Key.Escape);
        try { window.OnKeyDown(down); }
        finally { window.OnKeyUp(new KeyEventArgs(Input.Key.Escape)); }
        return down.Handled;
    }

    // —— 基础属性映射 ——
    static void MapTitle(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var title = v.Title ?? string.Empty;
        if (w.Title != title) w.Title = title;
        if (h is WindowHandler handler) handler.ConfigureClientTitle(v);
    }

    static void MapContent(IWindowHandler h, IWindow v)
    {
        if (v is null || h is null) return;
        var w = h.PlatformView?.View;
        if (w is null) return;
        if (h is WindowHandler handler) handler.AttachClientWindow(w, v);
    }

    /// <summary>
    /// 每个窗口一份的 LayoutChange 订阅记录 —— <b>为了能把它撤下来</b>。
    ///
    /// <para>
    /// <c>LayoutChange</c> 是<b>事件</b>，不是 <c>SetOnApplyWindowInsetsListener</c> 那样的 setter：
    /// 只有 <c>+=</c> / <c>-=</c>，重复附着<b>不会</b>自动替换（setter 是替换语义，所以 insets 那半
    /// 天然不累积）。而 <c>AttachContent</c> 会随 <c>Content</c> 属性映射重复进入（换内容、
    /// handler 被复用），每次 <c>+=</c> 都多挂一份闭包 —— 那些闭包各自捏着<b>上一轮</b>的
    /// safeArea/frame 值，还被同一个原生监听器重复调用。实测绑定实现：
    /// <c>add_LayoutChange</c> → <c>EventHelper.AddEventHandler</c>、
    /// <c>remove_LayoutChange</c> → <c>EventHelper.RemoveEventHandler</c>（对称，所以 <c>-=</c> 真能摘掉）。
    /// </para>
    ///
    /// <para>
    /// 用 <see cref="ConditionalWeakTable{TKey,TValue}"/> 而不是静态字典：键是窗口，
    /// 窗口被回收时条目自动消失，不会把 <see cref="AndroidWindow"/> 钉在内存里。
    /// </para>
    /// </summary>
    sealed class LayoutChangeSubscription
    {
        public AView? DropView;
        public AndroidDataDropListener? DropListener;
        public AView? Frame;
        public AView? InsetsView;
        public long Version;
        public EventHandler<AView.LayoutChangeEventArgs>? Handler;

        /// <summary>
        /// 把上一次挂上去的委托从它<b>自己的帧</b>上摘掉（幂等，可重复调用）。
        ///
        /// <para>
        /// <b>永不抛</b>：本方法在 <c>AttachContent</c> 的<b>主路径</b>上被调用，
        /// 那里没有 try/catch —— 一旦这里抛出去，会顺着 <c>MapContent</c> 冒到 Core，
        /// 把"换个内容视图"变成一次失败的属性映射。帧可能已被销毁（换窗口 / Activity 重建），
        /// 那种情况下委托本来就会随视图一起消失，撤不掉不算错误。
        /// </para>
        /// </summary>
        public void Detach()
        {
            try { DropView?.SetOnDragListener(null); } catch { } finally { DropView = null; }
            try { DropListener?.Dispose(); } catch { } finally { DropListener = null; }
            ++Version;
            var insetsView = InsetsView; InsetsView = null;
            try { insetsView?.SetOnApplyWindowInsetsListener(null); } catch { }
            try { if (Frame is not null && Handler is not null) Frame.LayoutChange -= Handler; }
            catch { /* 帧已销毁：委托随视图一起消失，无需再撤 */ }
            Frame = null;
            Handler = null;
        }
    }

    static readonly ConditionalWeakTable<AndroidWindow, LayoutChangeSubscription> _layoutChangeSubscriptions = new();

    /// <summary>
    /// 把内容视图设为 Activity/Dialog 的内容，并回写客户区尺寸。
    ///
    /// <para>
    /// 这是 iOS <c>SafeAreaContentHost.BoundsResolved</c> 在 Android 侧的对偶：
    /// Core 的 <c>IWindow.ClientWidth/ClientHeight</c> 定义为"客户区（不含标题栏
    /// 与边框）"。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 客户区 = "可用矩形"（屏幕 − 系统栏四边），起点由 SetFrame 平移（2026-09-15 实测定论，用户报"底部元素出屏幕"）</b>
    /// </para>
    ///
    /// <para>
    /// 从 <b>targetSdk 35 起 Android 强制 edge-to-edge 且无法 opt-out</b>
    /// （本工程未显式指定 <c>TargetSdkVersion</c>，解析成已装 SDK 里最高的一档，实际 35+），
    /// 于是 ActionBar 与导航栏都变成 <b>overlay</b>：浮在内容之上，而
    /// <c>android.R.id.content</c> 自己的矩形仍是<b>整屏</b>（<c>e.Top == 0</c>、
    /// <c>e.Bottom == 屏幕高</c>）。Core 若直接按整屏排版，底部元素就会被推出屏幕。
    /// </para>
    ///
    /// <para>
    /// <b>模拟器实测（1080×1920 / density 2.625 / 带 ActionBar 的主题）</b>，这组数字是结论的依据，
    /// 换设备前先照着量一遍：
    /// <list type="bullet">
    /// <item>状态栏 <c>y=0..63</c>；ActionBar <c>y=63..210</c>（合计 210px = <c>insets.top</c>）；</item>
    /// <item>导航栏 <c>y=1857..1920</c>（63px = <c>insets.bottom</c>）；</item>
    /// <item><b>可用矩形 = <c>y 210..1857</c> = 1647px</b>；</item>
    /// <item><c>LayoutChange</c> 的 frame = <c>1080×1920</c>（<b>整屏</b>，从 y=0 起）。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>导航模式的实测对比</b>（切到三键模式复测过）：帧高<b>仍是整屏不变</b>，
    /// 只是 <c>navigationBars</c> 的高度从 63px 涨到 126px —— 导航栏在<b>两种模式下都是"浮层"</b>，
    /// 都不会把内容挤走。所以这里<b>不需要</b>按导航模式写条件分支，
    /// 三键模式只是 <c>insets.bottom</c> 更大，客户区自然跟着变小。
    /// </para>
    ///
    /// <para>
    /// <b>修法：尺寸与起点分工，缺一不可</b>
    /// <list type="number">
    /// <item><b>尺寸</b>由本方法的 <c>PublishClientArea</c> 负责：
    /// <c>ClientWidth/ClientHeight</c> = 屏幕 − 四边 insets。这是 Core 的布局空间，
    /// 决定 Grid 行高 / Canvas 绝对坐标怎么算。</item>
    /// <item><b>起点</b>由 <c>MxuiPlatformCommands.MapSetFrame</c> 负责：
    /// 对内容根<b>平移</b> <c>insets.top</c>，让 Core 坐标的 (0,0) 落到屏幕可用区起点。</item>
    /// </list>
    /// <b>只做尺寸</b>会把 Content 钉在 y=0 被 ActionBar 盖住、底部空一截；
    /// <b>只做平移</b>会让内容按整屏排布却塞进小容器里，最后一个元素溢出
    /// （实测：容器 1647px、子视图按 1920px 排，底边到 1867px）。
    /// </para>
    ///
    /// <para>
    /// <b>🛑 三版错法，别重犯</b>：
    /// <list type="number">
    /// <item>旧代码把整屏当客户区，<b>又</b>给 <c>content</c> 加 <c>actionBar.Height</c> 的 top padding
    /// —— ActionBar 高度被重复计入（edge-to-edge 下 <c>insets.top</c> 已含它）。</item>
    /// <item>第二版只回写 <c>frameH − top − bottom</c>，<b>没有平移起点</b>
    /// —— 顶部 210px 被 ActionBar 盖掉白白浪费，底部露出窗口背景（实测纯色带 210px）。</item>
    /// <item>第三版在 <c>MapSetFrame</c> 里既平移<b>又收缩</b> —— 尺寸被扣了两次，
    /// 子视图溢出容器 10px。</item>
    /// </list>
    /// 共同病根：<b>没实测就把推断当事实</b>。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不用根视图 <c>SetPadding</c></b>：试过，值确实写进去了（探针确认
    /// <c>POST layout: padding=(0,0,0,63)</c>），但<b>结构上不可能生效</b> ——
    /// 子视图是左上锚定的 <c>FrameLayout.LayoutParams</c>，<c>paddingBottom</c> 不参与定位计算。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不用 AndroidX 的 <c>ViewCompat.OnApplyWindowInsets</c></b>：本工程不依赖
    /// androidx。裸 <c>View.SetOnApplyWindowInsetsListener</c> + <c>View.IOnApplyWindowInsetsListener</c>
    /// 已能拿到同样信息（编译期核对过签名，返回类型是<b>非空</b> <c>WindowInsets</c>）。
    /// </para>
    ///
    /// <para>
    /// 用 LayoutChange 事件（而非 ViewTreeObserver.OnGlobalLayoutListener）：
    /// 前者直接给出新坐标，不用再查 getWidth/getHeight；且按 View 独立触发，不全局泛滥。
    /// 坐标是像素，除以 density 换算成 dp（逻辑单位），与 iOS 的 pt 对齐。
    /// </para>
    ///
    /// <para>
    /// 这里刻意不调 OnSizeChanged——与 iOS 同理：窗口（Activity）尺寸不因内容区变化
    /// 而变化，变化的只是客户区。需要感知客户区变化可订阅 ClientWidth/ClientHeight
    /// 的 PropertyChanged。BindableProperty 的等值短路会过滤掉冗余赋值。
    /// </para>
    /// </summary>
    internal static void AttachContent(AndroidWindow window, AView content, IWindow virtualWindow, WindowHandler? owner = null)
    {
        var dropContent = content;
        var chromeHandler = owner ?? virtualWindow.Handler as WindowHandler;
        if (chromeHandler is not null) content = chromeHandler.ClientRoot(content, virtualWindow);
        window.SetContentView(content);
        var subscription = _layoutChangeSubscriptions.GetValue(window, static _ => new LayoutChangeSubscription());
        subscription.Detach();
        if (MxuiApplication.IsInitialized && MxuiApplication.SharedApplication.DragDrop.IsSupported)
        {
            subscription.DropView = dropContent;
            subscription.DropListener = new AndroidDataDropListener(virtualWindow);
            dropContent.SetOnDragListener(subscription.DropListener);
        }
        var generation = subscription.Version;
        var frameOrigin = new int[2];

        // 系统栏 insets 由监听器异步送进来，而 LayoutChange 可能先到（也可能后到）。
        // 两个来源都要能独立触发一次重算，所以各自记住"我这一半的输入"，谁后到谁负责写客户区。
        // 记录的是像素，与 LayoutChange 给的 e 同一单位，换算只做一次。
        // safeAreaXPx 同时喂两个出口：客户区高度（只用 top）与安全区属性（四条边都用）。
        int safeAreaLeftPx = 0;
        int safeAreaTopPx = 0;
        int safeAreaRightPx = 0;
        int safeAreaBottomPx = 0;
        int frameWidthPx = -1;
        int frameHeightPx = -1;
        bool insetsObserved = false;
        bool? inputPaneVisible = null;
        int? inputPaneBottomPx = null;

        // 把<b>可用区</b>尺寸回写给 Core —— 即"屏幕减去系统栏四边"。
        //
        // <para>
        // 为什么这里就该扣：<c>ClientWidth/ClientHeight</c> 是 Core 的<b>布局空间</b>，
        // 它决定 Content 有多大的地方可排（Grid 的行高、Canvas 的绝对坐标全按它算）。
        // 报整屏的话，子视图会按整屏排布、被塞进一个只有可用区那么大的容器里，
        // 最后一个元素必然溢出（实测过：容器 1647px、子视图按 1920px 排，底边到 1867px）。
        // </para>
        //
        // <para>
        // 与之配套的另半边在 <c>MxuiPlatformCommands.MapSetFrame</c>：
        // 它把内容根<b>平移</b> <c>insets.top</c>，让 Core 坐标的 (0,0) 落到屏幕的可用区起点。
        // <b>一边管尺寸、一边管起点</b>，两边合起来才是完整答案 ——
        // 只做尺寸会钉在 y=0 被 ActionBar 盖住，只做平移会溢出容器。
        // </para>
        //
        // <b>实测硬数据</b>（模拟器 1080×1920 / density 2.625 / 带 ActionBar 的默认主题）：
        // <list type="bullet">
        // <item>状态栏 y=0..63；ActionBar y=63..210（合计 210px = <c>insets.top</c>）；</item>
        // <item>导航栏 y=1857..1920（63px = <c>insets.bottom</c>，浮层不占位但确实不能用于交互）；</item>
        // <item><b>可用矩形 = y 210..1857 = 1647px</b> → <c>ClientHeight = 1647/2.625 = 627.43dp</c>；</item>
        // <item>内容根最终落位 <c>0,210-1080,1857</c> ✅。</item>
        // </list>
        //
        // 导航模式无关：三键模式已实测帧高不变，只是导航栏高度 63→126px
        // （全由 <c>insets.bottom</c> 反映），所以这里<b>不需要</b>按模式写条件分支。
        void PublishClientArea()
        {
            if (generation != subscription.Version) return;
            if (frameWidthPx < 0 || frameHeightPx < 0) return;

            // Publish one allocation: a width callback must not lay out with the
            // previous orientation's height (or the pre-title-bar content bounds).
            var layout = virtualWindow as System.ComponentModel.ISupportInitialize;
            layout?.BeginInit();
            try
            {
                float density = Dpi.Of(content);

                // Math.Max 兜底：极端情形（如 insets 比帧还大）下也不上报负尺寸 ——
                // Core 的布局尺寸约定是"必须有限且非负"（Panel/Grid 里的 Safe() 同一条约定）。
                // px→dp 走 Dpi.ToDp（换算，不是截断 —— 结果保持 double 参与后续算术）。
                double titleInset;
                using (WindowLayout.BeginUpdate(virtualWindow))
                {
                    virtualWindow.ClientWidth =
                        Dpi.ToDp(Math.Max(0, frameWidthPx - window.ContentInsetPx(safeAreaLeftPx) - window.ContentInsetPx(safeAreaRightPx)), density);
                    var availableHeight = Dpi.ToDp(Math.Max(0, frameHeightPx - window.ContentInsetPx(safeAreaTopPx) - window.ContentInsetPx(safeAreaBottomPx)), density);
                    titleInset = chromeHandler?.LayoutClientTitle(virtualWindow, window, virtualWindow.ClientWidth, availableHeight, density) ?? 0;
                    virtualWindow.ClientHeight = Math.Max(0, availableHeight - titleInset);
                }
                var decor = window.Window?.DecorView;
                Rect? bounds = decor is { Width: > 0, Height: > 0 }
                    ? new Rect(0, 0, Dpi.ToDp(decor.Width, density), Dpi.ToDp(decor.Height, density)) : null;
                window.ContentView?.GetLocationInWindow(frameOrigin);
                Rect? pane = inputPaneVisible == false ? Rect.Zero : null;
                if (bounds is { } raw && inputPaneVisible == true && inputPaneBottomPx is > 0)
                {
                    var height = Math.Min(raw.Height, Dpi.ToDp(inputPaneBottomPx.Value, density));
                    pane = new Rect(0, raw.Height - height, raw.Width, height);
                }
                window.EnvironmentSnapshot = new(bounds,
                    new Rect(Dpi.ToDp(frameOrigin[0], density) + window.ContentInsetLeft,
                        Dpi.ToDp(frameOrigin[1], density) + window.ContentInsetTop + titleInset, virtualWindow.ClientWidth, virtualWindow.ClientHeight),
                    insetsObserved ? new Thickness(window.SafeAreaLeft, window.SafeAreaTop, window.SafeAreaRight, window.SafeAreaBottom) : null,
                    bounds, pane, inputPaneVisible);
                virtualWindow.InvalidateWindowEnvironment();
            }
            finally { layout?.EndInit(); }
        }

        if (chromeHandler is not null) chromeHandler._publishClientArea = PublishClientArea;

        // 先撤上一轮挂上去的，再挂新的 —— 见 LayoutChangeSubscription 的说明。
        // 不撤的后果：同一帧的事件上累积 N 份闭包，各自带着上一轮的 safeArea/frame 值，
        // 且每次布局被重复调用 N 遍（实测绑定里 add/remove 是对称的，所以 -= 确实能摘掉）。
        if (window.ContentView is { } contentFrame)
        {
            EventHandler<AView.LayoutChangeEventArgs> onLayoutChange = (_, e) =>
            {
                // 注意 e.Bottom - e.Top 是"帧自身的高度"（不是相对父容器的绝对底边）：
                // e.Top 是该视图在父坐标系里的偏移，相减得到干净的高度。
                frameWidthPx = e.Right - e.Left;
                frameHeightPx = e.Bottom - e.Top;
                PublishClientArea();
            };
            contentFrame.LayoutChange += onLayoutChange;
            subscription.Frame = contentFrame;
            subscription.Handler = onLayoutChange;
        }

        // —— 安全区：回写客户区尺寸与容器位置，并暴露给用户 ——
        //
        // 客户区报<b>可用区尺寸</b>（见 PublishClientArea），起点由客户区容器的外边距
        // 对齐（见 LayoutClientTitle）。
        // 一边管尺寸、一边管起点，两半合起来才是完整答案。
        subscription.InsetsView = content;
        content.SetOnApplyWindowInsetsListener(new SystemBarInsetListener((left, top, right, bottom, insets) =>
        {
            if (generation != subscription.Version) return;
            insetsObserved = true;
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                inputPaneVisible = insets.IsVisible(WindowInsets.Type.Ime());
                inputPaneBottomPx = insets.GetInsets(WindowInsets.Type.Ime()).Bottom;
            }
            safeAreaLeftPx = left;
            safeAreaTopPx = top;
            safeAreaRightPx = right;
            safeAreaBottomPx = bottom;
            window.UpdateSystemBarInsets(left, top, right, bottom);

            float density = Dpi.Of(content);
            window.UpdateSafeArea(
                Dpi.ToDp(left, density), Dpi.ToDp(top, density),
                Dpi.ToDp(right, density), Dpi.ToDp(bottom, density));

            // 注意：这里<b>不</b>对根视图调 SetPadding。
            //
            // 曾经试过 content.SetPadding(0, 0, 0, bottom)，探针确认值确实写进去了
            // （POST layout: padding=(0,0,0,63) h=1710），但<b>结构上不可能生效</b>：
            // MapSetFrame 给子视图的是 FrameLayout.LayoutParams{LeftMargin,TopMargin}，
            // 即全部左上锚定，而 FrameLayout 摆放左上锚定的子视图只用
            // paddingLeft + leftMargin 与 paddingTop + topMargin ——
            // <b>paddingBottom 根本不参与定位计算</b>；它只影响 MATCH_PARENT 或
            // gravity=bottom 的子视图，而 Mxui 两种都不产生。
            // 实测印证：根视图 0,0-1080,1710（1710−63=1647），末子视图底边却到 1657，越界 10px。
            PublishClientArea();

            // 这里<b>不</b>再触发布局：
            //  - 位置：PublishClientArea 里的 LayoutClientTitle 已把新的安全区边距写到客户区容器上，
            //    内容根跟着容器移动。客户区尺寸不变而两侧边距互换时（横屏翻转 180°）也成立。
            //  - 尺寸：真的变化时由 ClientWidth / ClientHeight 自己触发布局。
            //  - 只有输入法变化时两者都没变，遮挡区由 InvalidateWindowEnvironment 上报。
        }));

        // 主动拉一次当前 insets：监听器只保证"之后变化时通知"，首次值可能永远不触发
        // （视图挂上去时 insets 若已稳定，就不再有变化事件）。
        // 用 DispatchApplyWindowInsets 而不是 OnApplyWindowInsets —— 前者是官方文档指定的
        // "强制让这棵视图子树按 insets 走一遍"的入口（它会先走监听器再往下传），
        // 后者只是"本视图自己的策略"，语义窄一层。
        // 注意：这里经常是 null（视图此刻还没 attach 到窗口上），
        // 那就什么都不做，等系统的第一次 insets 回调送进来 —— 不依赖这次主动拉。
        if (content.RootWindowInsets is { } current)
            content.DispatchApplyWindowInsets(current);
    }

    /// <summary>
    /// 只做一件事：从 <see cref="WindowInsets"/> 里取出系统栏四条边的边距，交给回调，
    /// 然后把 insets 原样传下去。
    ///
    /// <para>
    /// 之所以四条边都给全（而不只给用得到的 top/bottom）：左右两条在<b>横屏 + 手势导航</b>下
    /// 会有值（左右边缘的上滑区），竖屏通常为 0。取全不花额外成本，且省得将来再改签名。
    /// </para>
    ///
    /// <para>
    /// <b>必须原样返回收到的 insets，不能用 <c>insets.Consumed</c></b>：
    /// 我们只是"读"了一份信息，没有吃掉任何一块区域 —— 消费掉会让真正需要 insets 的
    /// 子视图（将来的输入框躲 IME 等）再也拿不到。这与其他平台"不干预就不改动"一致。
    /// </para>
    ///
    /// <para>
    /// <b>版本分支</b>：<c>WindowInsets.Type.SystemBars()</c> + <c>GetInsets(int)</c> 都是
    /// API 30 起；本工程的 <c>SupportedOSPlatformVersion</c> 是 24，所以低版本回退到
    /// 一直存在的 <c>SystemWindowInset{Left,Top,Right,Bottom}</c>。两条路的语义都是"系统栏占掉的边距"。
    /// </para>
    /// </summary>
    sealed class SystemBarInsetListener : Java.Lang.Object, AView.IOnApplyWindowInsetsListener
    {
        readonly Action<int, int, int, int, WindowInsets> _onInsets;

        public SystemBarInsetListener(Action<int, int, int, int, WindowInsets> onInsets) => _onInsets = onInsets;

        // 注意：接口签名里 insets 是<b>非空</b>的（编译期核对过），所以不要写
        // 「if (insets is not null)」—— 那会让返回语句被分析器判成"可能返回 null"（CS8603）。
        public WindowInsets OnApplyWindowInsets(AView v, WindowInsets insets)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var bars = insets.GetInsets(WindowInsets.Type.SystemBars());
                _onInsets(bars.Left, bars.Top, bars.Right, bars.Bottom, insets);
            }
            else
            {
                _onInsets(
                    insets.SystemWindowInsetLeft,
                    insets.SystemWindowInsetTop,
                    insets.SystemWindowInsetRight,
                    insets.SystemWindowInsetBottom, insets);
            }

            return insets;
        }
    }

    private AndroidFoldObservation? _foldObservation;

    static void MapWindowEnvironment(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowEnvironmentRequest request || h.PlatformView?.View is not { } window) return;
        var owner = (WindowHandler)h;
        if (request.Invalidated is { } invalidated && window.Activity is { } activity)
        {
            owner._foldObservation?.Dispose();
            var observation = new AndroidFoldObservation(invalidated);
            owner._foldObservation = observation;
            request.Observation = observation;
            observation.Start(activity);
        }
        var snapshot = window.EnvironmentSnapshot;
        if (owner._foldObservation is { } fold) snapshot = fold.Apply(snapshot, Dpi.Of(window.Window?.DecorView));
        request.SetResult(snapshot);
    }

    static void MapX(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        if (!w.IsDialog) return;
        var (curX, _) = w.GetPosition();
        int x = (int)v.X;
        if (curX != x) w.SetPosition(x, w.GetPosition().Y);
    }

    static void MapY(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        if (!w.IsDialog) return;
        var (_, curY) = w.GetPosition();
        int y = (int)v.Y;
        if (curY != y) w.SetPosition(w.GetPosition().X, y);
    }

    static void MapWidth(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        if (!w.IsDialog) return;
        var (curW, _) = w.GetSize();
        int width = (int)v.Width;
        if (curW != width) w.SetSize(width, w.GetSize().Height);
    }

    static void MapHeight(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        if (!w.IsDialog) return;
        var (_, curH) = w.GetSize();
        int height = (int)v.Height;
        if (curH != height) w.SetSize(w.GetSize().Width, height);
    }

    static void MapGetDisplayDensity(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not DisplayDensityRequest r) return;
        // 换算出口统一在 Dpi；窗口对象可能还没挂上（或已释放），那时 Dpi.Of 返回 1f。
        // 注意这里传的是 AndroidWindow 自己的 Context，不是某个 AView 的 ——
        // 窗口平台上没有"平台视图"这一层（PlatformView<AndroidWindow>）。
        r.TrySetResult(Dpi.Of(h?.PlatformView?.View?.Context));
    }

    /// <summary>
    /// 本窗口所在的那块屏。实现上查的是<b>默认屏</b>而不是窗口 ——
    /// 理由（Android 没有"窗口在哪块屏"的公开查询、<c>WindowManager.DefaultDisplay</c>
    /// 已废弃、应用默认就跑在默认屏上）见 <c>Displays.Current</c> 的注释。
    ///
    /// <para>
    /// <b>允许"没有"</b>（<c>TrySetResult</c>）：拿不到 <c>DisplayManager</c> 时返回
    /// <c>null</c>，那是正常状态不是缺陷。
    /// </para>
    /// </summary>
    static void MapGetCurrentDisplay(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not CurrentDisplayRequest r) return;
        r.TrySetResult(Displays.Current());
    }

    // —— P0 状态属性 ——
    static void MapWindowState(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var win = w.Window;
        if (win is null) return;

        switch (v.WindowState)
        {
            case WindowState.Normal:
                win.ClearFlags(WindowManagerFlags.Fullscreen);
                break;
            case WindowState.Maximized:
                win.AddFlags(WindowManagerFlags.Fullscreen);
                break;
            case WindowState.Minimized:
                if (w.IsActivity && w.Activity is { } activity)
                    activity.MoveTaskToBack(true);
                break;
        }
    }

    static void MapTopMost(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var win = w.Window;
        if (win is null) return;
        if (v.TopMost) win.AddFlags(WindowManagerFlags.NotTouchModal);
        else win.ClearFlags(WindowManagerFlags.NotTouchModal);
    }

    static void MapShowInTaskbar(IWindowHandler h, IWindow v) { }
    // Android 没有"窗口图标"这个语义：应用图标由 AndroidManifest 的 android:icon 决定，
    // 不是窗口级属性。保持空实现 —— 不是漏实现，与 GTK4 的 MapTopMost 同一种记录方式。
    static void MapIcon(IWindowHandler h, IWindow v) { }
    // 窗口的最小 / 最大尺寸在 Android 上**不存在对应语义**：窗口边界由系统（任务栈 /
    // 多窗口模式）决定，应用侧没有"用户拖动窗口边缘"这个交互，也就没有"用户拖不小"。
    // （Window.SetMinimumWidth 是 Dialog 内部布局的宽度提示，不是窗口边界约束。）
    // 所以这四个键是**如实声明的空实现**，不是漏实现 —— 别数 `nameof` 的命中次数判能力。
    // 需要"内容不要被压扁"请用 Core 侧的 IView.MinWidth / MinHeight（纯 Core 布局，八平台一致）。
    static void MapMinSize(IWindowHandler h, IWindow v) { }
    static void MapMaxSize(IWindowHandler h, IWindow v) { }
    static void MapResizeMode(IWindowHandler h, IWindow v) { }

    static void MapWindowStyle(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        if (w.IsDialog && w.Window is { } win)
        {
            if (v.WindowStyle == WindowStyle.None)
                win.RequestFeature(global::Android.Views.WindowFeatures.NoTitle);
        }
    }

    static void MapOpacity(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var op = (float)v.Opacity;
        if (op < 0f) op = 0f;
        if (op > 1f) op = 1f;
        if (Math.Abs(w.Alpha - op) > 1e-6) w.Alpha = op;
    }

    static void MapStartPosition(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        if (!w.IsDialog) return;
        switch (v.StartPosition)
        {
            case StartPosition.CenterScreen:
            case StartPosition.CenterParent:
                w.SetGravity(GravityFlags.Center);
                break;
        }
    }

    static void MapMaximizeBox(IWindowHandler h, IWindow v) { }
    static void MapMinimizeBox(IWindowHandler h, IWindow v) { }

    // —— 命令映射 ——
    static void MapActivate(IWindowHandler h, IWindow v, object? _) => h?.PlatformView?.View?.Activate();
    static void MapClose(IWindowHandler h, IWindow v, object? _) => h?.PlatformView?.View?.Close();
    static void MapShow(IWindowHandler h, IWindow v, object? _)
    {
        var w = h?.PlatformView?.View;
        if (w is null) return;
        w.Show();
        v?.OnShown(EventArgs.Empty);
    }
    static void MapHide(IWindowHandler h, IWindow v, object? _)
    {
        var w = h?.PlatformView?.View;
        if (w is null) return;
        w.Hide();
        v?.OnHidden(EventArgs.Empty);
    }

    // —— 窗口表面：Background（填充语义）与 Backdrop（合成语义）的唯一出口 ——
    //
    // 背景已收敛到 IView.Background，由框架侧 ViewMapper 统一分发，这里实现能力接口即可。
    // Backdrop 仍是窗口专属的"材质"意图，单独保留映射。
    //
    // 本平台支持哪些形态：
    //   SolidColorBrush      → ColorDrawable
    //   LinearGradientBrush  → BrushDrawable（LinearGradient shader），与容器共用同一个类
    //   RadialGradientBrush  → BrushDrawable（RadialGradient shader），同样共用
    //   ImageBrush           → ImageDrawable（自绘 DrawBitmap(src, dst)），四档全支持
    //   其余                 → 降级为不干预
    //
    // 窗口这边与容器唯一的差别是"挂在哪"：容器挂在普通 View 上，窗口挂在 Android Window 上
    // （AndroidWindow.SetBackgroundDrawable 转发到真正的 Window）。
    // 两条路都收 Drawable，所以渐变在窗口上是<b>零新增代码</b> —— 尺寸也由 View/DecorView
    // 自己在尺寸变化时对 background 调 setBounds 送来（见 BrushDrawable.OnBoundsChange）。
    // 贴图同理：窗口这条路的"新增"只有下面那个 case，几何与解码全部与容器共用。
    //
    // ⚠️ 但取密度/资产的入口不同：窗口 handler 的 PlatformView.View 是 AndroidWindow 而<b>不是</b>
    // AView，所以只能传 w.Context —— 传 View 会 CS1503（Dpi.cs 的收口里已经踩过这条）。

    /// <summary>
    /// 框架最近一次下发的填充。<c>null</c> = 不干预。
    /// 缓存它是因为 Backdrop 变更时也要重算窗口表面，需要回读这个值。
    /// </summary>
    Brush? _background;

    /// <summary>
    /// 贴图的解码缓存。理由与容器侧完全相同（见 <see cref="PanelHandler"/> 上的同名字段注释）——
    /// 一句话：缓存放 handler 上、绝不在 <see cref="ImageDrawable"/> 上，也绝不回收 <c>Bitmap</c>。
    /// </summary>
    readonly ImageDecoder _image = new();

    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        _background = brush;
        ApplyWindowFill();
    }

    /// <summary>
    /// 窗口表面的唯一出口 —— 显式填充与窗口材质在这里汇合。
    ///
    /// <para>
    /// <b>为什么合并成一个出口</b>：这两件事最终都只回答同一个问题
    /// 「窗口表面要不要画底色、画什么」。分成两处写会互相覆盖 ——
    /// 典型坏情况是先设了渐变、随后设 <c>Backdrop = Transparent</c> 时把渐变抹掉。
    /// </para>
    ///
    /// <para>
    /// <b>优先级</b>与另外七个平台保持一致：显式 <see cref="IView.Background"/>
    /// 压过 <see cref="IWindow.Backdrop"/> 的透明意图。
    /// 注意 <c>_background is null</c> 这个前置条件：用户显式设过填充时，
    /// 哪怕那份填充本平台画不出来，也不能掉头去执行材质的透明意图。
    /// </para>
    /// </summary>
    void ApplyWindowFill()
    {
        if (PlatformView?.View is not { } w) return;

        switch (_background)
        {
            case LinearGradientBrush gradient:
                w.SetBackgroundDrawable(new BrushDrawable(gradient));
                return;

            case RadialGradientBrush radial:
                // 与容器走同一个 BrushDrawable，窗口这边零新增几何代码。
                w.SetBackgroundDrawable(new BrushDrawable(radial));
                return;

            case SolidColorBrush solid:
                // 注意 Android.Graphics.Color 的构造顺序是 (R, G, B, A)，与我们的 ARGB 不同。
                w.SetBackgroundDrawable(new ColorDrawable(
                    new AColor(solid.Color.R, solid.Color.G, solid.Color.B, solid.Color.A)));
                return;

            case ImageBrush image:
                // 解码失败就落到下面那句"撤下 Drawable"（不干预），与容器侧收敛到同一个动作。
                // 注意这里传的是 AndroidWindow 自己的 Context，不是某个 AView 的 ——
                // 窗口平台上没有"平台视图"这一层（PlatformView<AndroidWindow>）。
                if (!_image.TryGetBitmap(image.Source, w.Context, out var bitmap) || bitmap is null)
                    break;

                w.SetBackgroundDrawable(new ImageDrawable(bitmap, image, Dpi.Of(w.Context)));
                return;
        }

        // Backdrop = Transparent 的透明意图（只在没有显式填充时生效）。
        // Android 里"没有背景"（null Drawable）与"透明背景"是两回事 ——
        // 前者让下层透出来，后者是画一层透明上去（对触摸/命中也有差别）。
        if (_background is null && VirtualView?.Backdrop == WindowBackdropKind.Transparent)
        {
            w.SetBackgroundDrawable(new ColorDrawable(AColor.Transparent));
            return;
        }

        // null / unsupported fill restores AndroidWindow's borrowed original themed drawable.
        // Passing null to the native Window would remove it rather than restore the theme.
        w.SetBackgroundDrawable(null);
    }

    static void MapBackdrop(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyWindowFill();
    }

    static void MapIsBackdropSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not BackdropSupportRequest q) return;
        bool supported = q.Kind switch
        {
            WindowBackdropKind.None => true,
            WindowBackdropKind.Solid => true,
            WindowBackdropKind.Transparent => true,
            _ => false
        };
        q.TrySetResult(supported);
    }

    // —— 窗口形状（异形窗口 ①：圆角）——

    // 移动端没有"窗口异形"语义：Activity 的 Window 永远铺满屏幕，裁掉窗口圆角
    // 露出的不是桌面而是黑屏。圆角属于视图层（IBorder.CornerRadius）或
    // Dialog 的 windowIsFloating 主题（容器形态，不是窗口属性）——
    // 与 IsInputTransparent 不注册本键的决策同一理由，这里显式返回 false，
    // 给能力协商一个明确答案。
    static void MapIsShapeSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not ShapeSupportRequest q) return;
        q.TrySetResult(false);
    }
}
