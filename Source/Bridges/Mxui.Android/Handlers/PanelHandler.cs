using System;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using IPanelHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPanel, MicroSugar.Mxui.PlatformView<Android.Widget.FrameLayout>>;
using AView = Android.Views.View;
using AViewGroup = Android.Views.ViewGroup;
using Android.Views;
using Android.Widget;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// 容器的 Android 实现。
///
/// 用 FrameLayout 而不是自定义 ViewGroup：它天然支持"按 margin 自由摆放子视图"，
/// 正好对应 Core 布局算出的绝对位置，省掉自己写 onMeasure / onLayout 的一整套。
///
/// 这里同样<b>不实现任何布局规则</b> —— StackPanel / Panel 共用它，位置由
/// <see cref="MxuiPlatformCommands"/> 的 SetFrame 落地。
/// </summary>
public class PanelHandler : ViewHandler<IPanel, PlatformView<FrameLayout>>, IPanelHandler, IBackgroundSetter, IBorderSetter, IClipBoundsSetter, ICursorSetter, IPointerLocker
{
    public PanelHandler() : base(PanelMapper, PanelCommandMapper) { }

    /// <summary>
    /// 最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。
    ///
    /// <para>
    /// <b>为什么是可空而不是直接 <c>true</c></b>：本属性的<b>默认值就是 <c>true</c></b>，
    /// 若字段初值也是 <c>true</c>，装配时送来的那次 <c>SetClipToBounds(true)</c> 会被
    /// "值没变、不必写原生属性"这条优化整个吃掉。
    /// Android 这边恰好不影响行为（<c>FrameLayout</c> 默认 <c>clipChildren = true</c>），
    /// 但这个坑在别的桥是真的会出事 —— iOS / macOS / WinUI / GTK4 的原生默认值在<b>相反</b>
    /// 一侧，被吃掉就等于裁剪永远打不开。八桥统一用同一种写法，免得下次照抄到错的那一侧。
    /// </para>
    /// </summary>
    bool? _clipToBounds;

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 Android 落地：<c>ViewGroup.ClipChildren</c>。
    ///
    /// <para>
    /// <b>本平台双向都支持</b>：<c>true</c> → <c>ClipChildren = true</c>、
    /// <c>false</c> → <c>ClipChildren = false</c>。
    /// 这个原生开关的语义与 <see cref="IView.ClipToBounds"/> 逐字对应 ——
    /// 「子视图是否被裁到本容器的边界内」，不需要做任何语义转换。
    /// </para>
    ///
    /// <para>
    /// <b>它只作用于容器</b>：<c>ClipChildren</c> 是 <c>ViewGroup</c> 的成员，
    /// 叶子控件（按钮、图片）没有这个概念。框架里 <see cref="IClipBoundsSetter"/>
    /// 只由容器 handler 声明，所以"叶子收不到"是天然的，不需要额外判断。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>真机未验证</b>：本机没有 Android SDK，这里只有绑定层面的依据
    /// （<c>Mono.Android</c> 的 <c>ViewGroup.ClipChildren</c> 存在且可写）。
    /// 代码路径本身是"一个布尔属性赋值"，风险低，但行为请真机复跑确认。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 值没变就不写原生属性 —— 那会平白触发一趟重绘（本接口的契约之一）。
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;

        // 绑定里 ClipChildren 是**只读属性**（getter 有、setter 没暴露），
        // 所以必须走 setter 方法 SetClipChildren —— 编译期就挡住了，不会静默失败。
        if (PlatformView?.View is { } container) container.SetClipChildren(clipToBounds);
    }

    // 最近一次下发的光标形状。
    CursorShape? _cursor;

    /// <summary>
    /// <see cref="IView.Cursor"/> 的 Android 落地：<see cref="PointerIcon"/>（API 24+）。
    /// </summary>
    void ICursorSetter.SetCursor(CursorShape shape)
    {
        if (_cursor == shape) return;
        _cursor = shape;

        if (PlatformView?.View is { } view && global::Android.OS.Build.VERSION.SdkInt >= global::Android.OS.BuildVersionCodes.N)
        {
            var iconType = MapCursor(shape);
            view.PointerIcon = PointerIcon.GetSystemIcon(view.Context!, iconType);
        }
    }

    internal static PointerIconType MapCursor(CursorShape shape) => shape switch
    {
        CursorShape.Default => PointerIconType.Default,
        CursorShape.Arrow => PointerIconType.Arrow,
        CursorShape.IBeam => PointerIconType.Text,
        CursorShape.Wait => PointerIconType.Wait,
        CursorShape.Cross => PointerIconType.Crosshair,
        CursorShape.SizeUpDown => PointerIconType.VerticalDoubleArrow,
        CursorShape.SizeLeftRight => PointerIconType.HorizontalDoubleArrow,
        CursorShape.SizeNorthWestSouthEast => PointerIconType.TopLeftDiagonalDoubleArrow,
        CursorShape.SizeNorthEastSouthWest => PointerIconType.TopRightDiagonalDoubleArrow,
        CursorShape.SizeAll => PointerIconType.AllScroll,
        CursorShape.No => PointerIconType.NoDrop,
        CursorShape.Hand => PointerIconType.Hand,
        CursorShape.Help => PointerIconType.Help,
        CursorShape.UpArrow => PointerIconType.Arrow,
        CursorShape.None => PointerIconType.Null,
        _ => PointerIconType.Default,
    };

    // 指针锁定状态（IPointerLocker）。Android 用 View.requestPointerCapture()（API 26+）实现。
    bool _isPointerLocked;

    /// <summary>
    /// <see cref="IPointerLocker"/> 的 Android 落地：<c>View.RequestPointerCapture()</c>（API 26+）。
    ///
    /// <para>
    /// 指针捕获后，后续 MotionEvent 直接派发给该 View，不再做命中测试 ——
    /// 与"光标不能离开 + 纯增量"的语义对应。低于 API 26 静默跳过
    /// （能力接口契约：不支持就降级）。
    /// </para>
    /// </summary>
    void IPointerLocker.LockPointer()
    {
        if (PlatformView?.View is { } view && OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            view.RequestPointerCapture();
        }
        _isPointerLocked = true;
        _pointerLockChanged?.Invoke(this, EventArgs.Empty);
    }

    void IPointerLocker.UnlockPointer()
    {
        if (PlatformView?.View is { } view && OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            view.ReleasePointerCapture();
        }
        _isPointerLocked = false;
        _pointerLockChanged?.Invoke(this, EventArgs.Empty);
    }

    bool IPointerLocker.IsPointerLocked => _isPointerLocked;

    event EventHandler? IPointerLocker.PointerLockChanged
    {
        add => _pointerLockChanged += value;
        remove => _pointerLockChanged -= value;
    }

    event EventHandler? _pointerLockChanged;

    /// <summary>
    /// 填充与描边的落地交给 <see cref="BackgroundPainter"/> —— 与
    /// <see cref="ScrollViewerHandler"/> 共用同一份实现（"抽"而不是"复制"，理由见该类的注释）。
    /// </summary>
    readonly BackgroundPainter _painter = new();

    /// <summary>
    /// <see cref="IView.Background"/> 的 Android 落地：挂一个 Drawable。
    ///
    /// Android 用 Drawable 抽象背景，纯色只是其中最简的一种 —— 这与"Brush 只描述填充什么"
    /// 天然吻合，渐变也只是换一个 Drawable 实现（<see cref="BrushDrawable"/>），映射入口不动。
    ///
    /// <para>
    /// "本平台支持哪些形态"那张表、以及填充与描边如何合成进同一个 Drawable，
    /// 全部收在 <see cref="BackgroundPainter"/>（本平台只有一个 <c>Background</c> 槽位，
    /// 两个能力共用它）—— 本方法只负责记值并触发一次重建。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        _painter.SetBackground(brush);
        _painter.ApplyTo(PlatformView?.View);
    }

    /// <summary>
    /// <see cref="IBorder.BorderBrush"/> 的 Android 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <see cref="BorderDrawable"/> 里的 <c>Paint</c>
    /// 描边。四边等宽 + 无圆角走 <c>DrawRect</c> 快路径；有圆角走 <c>Path</c> 圆弧拼接；
    /// 四边不等宽走四条独立线段（各自带自己的线宽）。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <b>降级为不画边框</b>。
    /// Android 可以用 <c>Paint</c> 的 shader 做出渐变描边，但"渐变描边"在本框架里尚无
    /// 其他平台可以对照（CSS 系要写 <c>border-image</c>，语义与 <c>border</c> 不同），
    /// 先不单方面扩展语义 —— 与各平台"认不出的形态一律降级"的既有做法一致。</item>
    /// <item><c>null</c>（不画）—— 撤下自绘的描边。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么不用 <c>GradientDrawable.SetStroke</c></b>：它只支持<b>一根统一线宽</b>，
    /// 表达不了 Mxui <see cref="Thickness"/> 允许的"只有某一边有边框"，
    /// 也画不出圆角与不同线宽并存的组合（它内部只有一套 <c>CornerRadii</c>）。
    /// 用 <c>Paint</c> 手画是能如实表达四边的唯一路径，代价只是几行几何。
    /// </para>
    /// </summary>
    void IBorderSetter.SetBorder(Thickness thickness, Brush? brush, CornerRadius cornerRadius)
    {
        _painter.SetBorder(thickness, brush, cornerRadius);
        _painter.ApplyTo(PlatformView?.View);
    }



    /// <summary>
    /// 容器的属性映射。
    ///
    /// <para>
    /// <b><see cref="IView.Width"/> / <see cref="IView.Height"/> 必须在这里注册</b>
    /// （2026-09 补，原先本平台漏了这两个键）：其它八个平台的 PanelMapper 都注册了，
    /// Android 漏掉不是"不需要"，而是<b>静默降级</b> —— 缺键时
    /// <c>UpdateValue</c> 只是返回 false，没有异常，于是显式设了尺寸的容器
    /// 在 Android 上完全不生效，表现成"设了 Width 却没变宽"。
    /// 详见 <see cref="LayoutCommands"/> 的注释：可降级是设计，但"该注册而漏了"
    /// 与"平台确实不支持"是两件事，前者要补。
    /// </para>
    ///
    /// <para>
    /// <see cref="IBorder"/> 的三个键同样注册在这里（而不是全局 <c>ViewMapper</c>）：
    /// 边框只对"容器"这一类视图有意义，而 <c>ViewMapper</c> 是八个平台所有 handler
    /// 共享的上游 —— 往那里加键会让窗口、按钮等全部无条件生效。
    /// 契约测试把 <c>ViewMapper</c> 的键空间锁成恰好 <c>{ Background }</c> 就是为了拦这个。
    /// 三个键都指向 <see cref="MapBorder"/>，理由见 <see cref="IBorderSetter.SetBorder"/>。
    /// </para>
    /// </summary>
    public static IPropertyMapper<IPanel, IPanelHandler> PanelMapper = new PropertyMapper<IPanel, IPanelHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IView.Width)] = MapSize,
        [nameof(IView.Height)] = MapSize,
        [nameof(IBorder.BorderThickness)] = MapBorder,
        [nameof(IBorder.BorderBrush)] = MapBorder,
        [nameof(IBorder.CornerRadius)] = MapBorder,
    };

    /// <summary>
    /// 把当前三个边框值一次性转交给平台侧。
    ///
    /// <para>
    /// <b>为什么从 <c>virtualView</c> 重新取值</b>：本函数被三个键各自触发，
    /// 任意一个变化时都要拿到"这一刻"的三个值，从视图上读是唯一能保证三者同源的来源。
    /// </para>
    ///
    /// <para>
    /// <b>非 <see cref="IBorder"/> 的容器直接跳过</b>：<c>Panel</c> / <c>StackPanel</c> /
    /// <c>Grid</c> / <c>Canvas</c> 都用本类型的 mapper，它们没有边框属性 ——
    /// 这不是错误，是可降级能力的正常路径。
    /// </para>
    /// </summary>
    static void MapBorder(IPanelHandler viewHandler, IPanel virtualView)
    {
        if (viewHandler is not IBorderSetter setter) return;
        if (virtualView is not IBorder border) return;

        // 负值按 0 处理 —— "画一根负宽的线"在 Android 是未定义行为（见 IBorderSetter 的契约）。
        setter.SetBorder(Clamp(border.BorderThickness), border.BorderBrush, Clamp(border.CornerRadius));
    }

    static Thickness Clamp(Thickness t) => new(
        Math.Max(0d, t.Left), Math.Max(0d, t.Top),
        Math.Max(0d, t.Right), Math.Max(0d, t.Bottom));

    static CornerRadius Clamp(CornerRadius c) => new(
        Math.Max(0d, c.TopLeft), Math.Max(0d, c.TopRight),
        Math.Max(0d, c.BottomRight), Math.Max(0d, c.BottomLeft));

    /// <summary>
    /// 容器自身尺寸的落地。
    ///
    /// <para>
    /// 与 <c>MxuiPlatformCommands.MapSetFrame</c> 的单位保持一致：Core 是逻辑像素，
    /// LayoutParameters 是物理像素，所以这里也要乘 density。
    /// </para>
    ///
    /// <para>
    /// <b>只在用户显式设了尺寸时才动手</b>：未设定（0）表示"交给我父容器决定"，
    /// 这时必须<b>原样返回、不碰 LayoutParameters</b> —— 否则会把 SetFrame 刚写好的
    /// 布局结果覆盖成 WrapContent，容器在 Android 上又缩回内容大小。
    /// 两个来源的分工是：本方法回答"用户期望多大"，SetFrame 回答"布局算出来多大"，
    /// 前者只在有明确意图时才有发言权。这与 <c>View.MeasureOverride</c> 里
    /// "Width &gt; 0 才用设定值"是同一条判断。
    /// </para>
    /// </summary>
    static void MapSize(IPanelHandler viewHandler, IPanel virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var container = viewHandler.PlatformView?.View;
        if (container is null) return;

        // 两个方向都没设 → 本方法没有意见，保持 SetFrame 写下的结果。
        if (virtualView.Width <= 0d && virtualView.Height <= 0d) return;

        // 只覆盖"用户确实设了"的那一维，另一维沿用当前值，避免把 SetFrame 的结果抹掉。
        // 换算统一走 Dpi（桥内唯一的密度出口），与 SetFrame 同一套规则。
        var current = container.LayoutParameters as FrameLayout.LayoutParams;
        int w = virtualView.Width > 0d
            ? Dpi.ToPx(virtualView.Width, container)
            : current?.Width ?? AViewGroup.LayoutParams.WrapContent;
        int h = virtualView.Height > 0d
            ? Dpi.ToPx(virtualView.Height, container)
            : current?.Height ?? AViewGroup.LayoutParams.WrapContent;

        // 值没变就不重新赋值 —— 避免无谓的 requestLayout（本方法会在 UpdateProperties
        // 里对所有属性变更后被调用，包括与尺寸无关的那些）。
        if (current is not null
            && current.Width == w
            && current.Height == h
            && current.LeftMargin == 0
            && current.TopMargin == 0)
        {
            return;
        }

        container.LayoutParameters = new FrameLayout.LayoutParams(w, h)
        {
            LeftMargin = current?.LeftMargin ?? 0,
            TopMargin = current?.TopMargin ?? 0,
        };
    }

    public static ICommandMapper<IPanel, IPanelHandler> PanelCommandMapper = new CommandMapper<IPanel, IPanelHandler>(MxuiPlatformCommands.Default)
    {
        [LayoutCommands.Add] = MapAdd,
        [LayoutCommands.Insert] = MapAdd,
        [LayoutCommands.Remove] = MapRemove,
        [LayoutCommands.Clear] = MapClear,
    };

    protected override PlatformView<FrameLayout> CreatePlatformElement()
    {
        var context = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Ensure MainActivity.OnCreate sets it before constructing views.");

        var view = new MxuiFrameLayout(context);
        return new PlatformView<FrameLayout>(view, nint.Zero, view.Dispose);
    }

    protected override void ConnectHandler(IPanel virtualView, PlatformView<FrameLayout> platformView)
    {
        if (platformView.View is MxuiFrameLayout fl)
        {
            fl.Owner = virtualView as IPointerTarget;
            fl.GestureOwner = virtualView as IGestureTarget;
        }
    }

    protected override void DisconnectHandler(IPanel virtualView, PlatformView<FrameLayout> platformView)
    {
        if (platformView.View is MxuiFrameLayout fl)
        {
            fl.Owner = null;
            fl.GestureOwner = null;
        }
        _cursor = null;

        // 先清缓存再撤背景：视图可能被复用，留着上一轮的 Drawable 会让它继续按旧画笔绘制。
        // 注意 Android 的 Background Drawable 由 View 持有，换掉/置 null 时旧的那个
        // 由 View 自己负责释放（setBackground 会调用旧 drawable 的 setVisible(false)），
        // 所以这里不需要手动 Dispose —— 手动释放反而可能造成 View 引用到已释放对象。
        // 填充 / 描边 / 贴图缓存都住在 painter 里（见 BackgroundPainter.Reset）。
        _painter.Reset();

        // 裁剪开关一并归零：下一次连接会新建一个 FrameLayout（默认 clipChildren = true），
        // 若还留着上一轮的 false，"值没变"的判断会在新容器上错误地早退、不写原生开关。
        _clipToBounds = null;

        if (platformView.View is { } view)
        {
            view.Background = null;
            view.RemoveAllViews();
        }
    }

    /// <summary>
    /// 挂载子视图，并落到 Core 指定的位置。
    ///
    /// <para>
    /// <c>FrameLayout</c> 的子视图<b>后加的画在上面</b>，且 <c>AddView(child, index, lp)</c>
    /// 支持按索引插入 —— 与 Core 的 <c>Children</c> 顺序语义一致，直接用带索引的重载即可。
    /// Android 另有 <c>View.Elevation</c>，但它是<b>投影高度</b>而非绘制层次
    /// （影响阴影而非 z 序），不能用来表达顺序，所以这里不用它。
    /// </para>
    ///
    /// <para>
    /// 尺寸用 <c>WrapContent</c> 而不是 <c>(0, 0)</c>：0 是"精确 0 像素"，
    /// 在 SetFrame 还没跑到的那个窗口里 FrameLayout 会把子视图测成 0×0；
    /// 若这期间恰好有一趟 layout，子视图就带 0×0 上屏（整块不显示）。
    /// WrapContent 让它在拿到真实帧前先按内容撑开，SetFrame 写入精确值后会被覆盖。
    /// </para>
    /// </summary>
    static void MapAdd(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var container = viewHandler.PlatformView?.View;
        if (container is null) return;
        if (change.Child.Handler?.PlatformView?.View is not AView childView) return;

        var lp = new FrameLayout.LayoutParams(
            AViewGroup.LayoutParams.WrapContent,
            AViewGroup.LayoutParams.WrapContent);

        // index < 0 表示"追加到末尾"。越界退回 AddView(child, lp) ——
        // 宁可视觉上错一层，也不要因为索引暂时不一致而抛异常打断整趟布局。
        if (change.Index >= 0 && change.Index <= container.ChildCount)
            container.AddView(childView, change.Index, lp);
        else
            container.AddView(childView, lp);

        // 补一次 frame：子视图是 WrapContent 挂上来的，真正的尺寸靠 Core 的 SetFrame 下发；
        // 而那一趟 Arrange 可能跑在它 handler 连接之前（SetFrame 打空），此后槽位不变就再也不重发
        // —— 表现成"某一个子视图永远停在 WrapContent"。详见方法的注释。
        MxuiPlatformCommands.RefreshChildFrame(change);
    }

    static void MapRemove(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var container = viewHandler.PlatformView?.View;
        if (container is null) return;
        if (change.Child.Handler?.PlatformView?.View is not AView childView) return;

        container.RemoveView(childView);
    }

    static void MapClear(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        viewHandler.PlatformView?.View?.RemoveAllViews();
    }


/// <summary>
/// FrameLayout 子类：承载触摸/悬停事件上报到 Core。
/// </summary>
internal sealed class MxuiFrameLayout : FrameLayout
{
    private readonly AndroidPointerButtonState _buttons = new();
    private IPointerTarget? _owner;
    public IPointerTarget? Owner
    {
        get => _owner;
        set { if (ReferenceEquals(_owner, value)) return; _buttons.Reset(); _owner = value; }
    }

    /// <summary>
    /// 手势事件目标（IGestureTarget）。由 PanelHandler.ConnectHandler 从 virtualView 转型而来。
    /// 平台原生手势识别器（ScaleGestureDetector / GestureDetector）合成后转发到此。
    /// </summary>
    public IGestureTarget? GestureOwner { get; set; }

    private ScaleGestureDetector? _scaleDetector;
    private GestureDetector? _gestureDetector;

    public MxuiFrameLayout(global::Android.Content.Context context) : base(context)
    {
        SetupGestureDetectors(context);
    }

    protected override void OnDetachedFromWindow()
    { _buttons.Reset(); base.OnDetachedFromWindow(); }

    void SetupGestureDetectors(global::Android.Content.Context context)
    {
        _scaleDetector = new ScaleGestureDetector(context, new ScaleListener(this));
        _gestureDetector = new GestureDetector(context, new GestureListener(this));
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is not null)
        {
            _scaleDetector?.OnTouchEvent(e);
            _gestureDetector?.OnTouchEvent(e);
        }

        if (e is null || Owner is null) return base.OnTouchEvent(e);

        var action = e.ActionMasked;
        switch (action)
        {
            case MotionEventActions.Down:
            {
                var args = MakeArgs(e, PointerPhase.Pressed);
                MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
                Owner.OnPointerPressed(args);
                break;
            }
            case MotionEventActions.Move:
            {
                var args = MakeArgs(e, PointerPhase.Moved);
                MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
                Owner.OnPointerMoved(args);
                break;
            }
            case MotionEventActions.Up:
            {
                var args = MakeArgs(e, PointerPhase.Released);
                MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
                Owner.OnPointerReleased(args);
                break;
            }
            case MotionEventActions.Cancel:
            {
                var args = MakeArgs(e, PointerPhase.Cancelled);
                MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
                Owner.OnPointerCancelled(args);
                break;
            }
        }
        return true;
    }

    public override bool OnGenericMotionEvent(MotionEvent? e)
    {
        if (e?.ActionMasked == MotionEventActions.Scroll && Owner is { } target)
        {
            var args = MakeArgs(e, PointerPhase.WheelChanged, isHover: true);
            MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
            target.OnPointerWheelChanged(args);
            if (args.Handled) return true;
        }
        return base.OnGenericMotionEvent(e);
    }

    public override bool OnHoverEvent(MotionEvent? e)
    {
        if (e is null || Owner is null) return base.OnHoverEvent(e);

        var action = e.ActionMasked;
        switch (action)
        {
            case MotionEventActions.HoverEnter:
            {
                var args = MakeArgs(e, PointerPhase.Entered, isHover: true);
                MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
                Owner.OnPointerEntered(args);
                break;
            }
            case MotionEventActions.HoverMove:
            {
                var args = MakeArgs(e, PointerPhase.Moved, isHover: true);
                MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
                Owner.OnPointerMoved(args);
                break;
            }
            case MotionEventActions.HoverExit:
            {
                var args = MakeArgs(e, PointerPhase.Exited, isHover: true);
                MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
                Owner.OnPointerExited(args);
                break;
            }
        }
        return true;
    }

    PointerEventArgs MakeArgs(MotionEvent e, PointerPhase phase, bool isHover = false)
    {
        var density = Dpi.Of(this);
        var isPressedReleased = phase is PointerPhase.Pressed or PointerPhase.Released;

        var device = AndroidPointerDevice.Resolve(e, 0, isHover);

        // Physical fields are init-only on PointerEventArgs, so they must be computed
        // before the object initializer. Defaults are null = "platform can't tell"
        // (see field doc on PointerEventArgs).
        double? pressure = null, contactWidth = null, contactHeight = null;
        double? tiltX = null, tiltY = null, twist = null;
        switch (device)
        {
            case PointerDeviceType.Touch:
                pressure = e.GetPressure(0);
                // Android GetSize returns a 0~1 normalized value (contact diameter / screen
                // physical size); to DIP: size * Xdpi -> px, / 160 -> dp, * 2 (radius -> diameter).
                // Xdpi/160 is just the device density.
                var contact = e.GetSize(0) * (Resources?.DisplayMetrics?.Xdpi ?? 160.0) / 160.0 * 2;
                contactWidth = contact;
                contactHeight = contact;
                break;
            case PointerDeviceType.Pen:
                pressure = e.GetPressure(0);
                // Android has no XTilt/YTilt axis -- only a scalar AXIS_TILT (radians, total
                // tilt from vertical) + AXIS_ORIENTATION (azimuth of the tilt, radians). We
                // decompose into per-axis degrees (PointerEventArgs contract):
                //   TiltX = tiltDeg * sin(orientation)
                //   TiltY = tiltDeg * cos(orientation)
                // Orientation also doubles as the stylus twist (rotation around its own axis);
                // convert radians -> degrees.
                var tilt = e.GetAxisValue(Axis.Tilt, 0);
                var orientation = e.GetAxisValue(Axis.Orientation, 0);
                var tiltDeg = tilt * 180.0 / Math.PI;
                tiltX = tiltDeg * Math.Sin(orientation);
                tiltY = tiltDeg * Math.Cos(orientation);
                twist = orientation * 180.0 / Math.PI;
                break;
        }

        return new PointerEventArgs(phase, device)
        {
            X = e.GetX() / density,
            Y = e.GetY() / density,
            DeltaX = phase == PointerPhase.WheelChanged ? -120d * e.GetAxisValue(Axis.Hscroll) : null,
            DeltaY = phase == PointerPhase.WheelChanged ? 120d * e.GetAxisValue(Axis.Vscroll) : null,
            Button = _buttons.Observe(phase, e.GetPointerId(0), isPressedReleased ? MapButton(e.ButtonState) : MouseButton.None),
            Modifiers = AndroidKeyMap.ToModifiers(e.MetaState),
            PointerId = e.GetPointerId(0),
            Timestamp = e.EventTime,
            Pressure = pressure,
            ContactWidth = contactWidth,
            ContactHeight = contactHeight,
            TiltX = tiltX,
            TiltY = tiltY,
            Twist = twist,
        };
    }

    static MouseButton MapButton(MotionEventButtonState buttons)
    {
        if ((buttons & MotionEventButtonState.Primary) != 0) return MouseButton.Left;
        if ((buttons & MotionEventButtonState.Secondary) != 0) return MouseButton.Right;
        if ((buttons & MotionEventButtonState.Tertiary) != 0) return MouseButton.Middle;
        if ((buttons & MotionEventButtonState.Back) != 0) return MouseButton.X1;
        if ((buttons & MotionEventButtonState.Forward) != 0) return MouseButton.X2;
        return MouseButton.None;
    }

    /// <summary>
    /// 缩放手势监听器：转发 OnScale → IGestureTarget.OnPinch。
    /// </summary>
    class ScaleListener : ScaleGestureDetector.SimpleOnScaleGestureListener
    {
        private readonly MxuiFrameLayout _owner;
        public ScaleListener(MxuiFrameLayout owner) => _owner = owner;
        public override bool OnScale(ScaleGestureDetector detector)
        {
            // 同步缓存到全局 PointerStateService —— Pinch 手势的 scale 因子。
            MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
                GestureType.Pinch, GesturePhase.Changed, scale: (double)detector.ScaleFactor);
            _owner.GestureOwner?.OnPinch(new GestureEventArgs
            {
                Scale = (double)detector.ScaleFactor,
                X = (double)detector.FocusX,
                Y = (double)detector.FocusY,
                NativeEvent = detector,
            });
            return true;
        }
    }

    /// <summary>
    /// 平移 / 长按手势监听器：转发 OnScroll → OnPan、OnLongPress → IGestureTarget.OnLongPress。
    /// </summary>
    class GestureListener : GestureDetector.SimpleOnGestureListener
    {
        private readonly MxuiFrameLayout _owner;
        public GestureListener(MxuiFrameLayout owner) => _owner = owner;
        public override bool OnScroll(MotionEvent? e1, MotionEvent e2, float distanceX, float distanceY)
        {
            MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
                GestureType.Pan, GesturePhase.Changed, deltaX: (double)distanceX, deltaY: (double)distanceY);
            _owner.GestureOwner?.OnPan(new GestureEventArgs
            {
                DeltaX = (double)(-distanceX),
                DeltaY = (double)(-distanceY),
                X = (double)e2.GetX(),
                Y = (double)e2.GetY(),
                NativeEvent = e2,
            });
            return true;
        }
        public override void OnLongPress(MotionEvent e)
        {
            MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
                GestureType.LongPress, GesturePhase.Began);
            _owner.GestureOwner?.OnLongPress(new GestureEventArgs
            {
                X = (double)e.GetX(),
                Y = (double)e.GetY(),
                NativeEvent = e,
            });
        }
    }
}
}
