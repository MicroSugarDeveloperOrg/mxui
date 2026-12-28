using AView = Android.Views.View;
using Android.Widget;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// 平台级命令映射：所有 Handler 的 CommandMapper 都以此为 chained 上游，
/// 这样"把布局结果落到原生视图"这件事全平台只写一份，不用每个控件类型重复实现。
/// </summary>
public static class MxuiPlatformCommands
{
    public static readonly ICommandMapper Default = new CommandMapper<IVirtualView, IViewHandler>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    static void MapSetFrame(IViewHandler handler, IVirtualView virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (handler.PlatformView?.View is not AView view) return;
        ApplyFrame(view, rect);
    }

    /// <summary>
    /// Apply a logical frame to an Android view, including the owning main window's root-only
    /// safe-area translation. Shared by native handlers and optional rendering hosts.
    /// Call on the Android UI thread. The supplied size already excludes window insets.
    /// </summary>
    public static void ApplyFrame(AView view, Rect rect)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));

        // Core 用逻辑像素（dp），Android 的 LayoutParameters 用物理像素。
        // 换算走 Dpi（桥内唯一的密度出口），别在这里手写乘 density。
        float density = Dpi.Of(view);
        var (left, top, width, height) = Dpi.ToPx(rect, density);

        // —— 内容根视图：整体外移进"可用矩形" ——
        //
        // Core 拿到的客户区<b>已经是可用高度</b>（见 WindowHandler.PublishClientArea：
        // 客户区 = 屏幕 − 系统栏四边），所以这里<b>只平移、不收缩</b>：
        // 平移量是屏幕的 insetTop，把内容根从 y=0 推到 y=210，让它落在可用矩形的起点上。
        //
        // ⚠️ 千万别在这里再减一次高度 —— 高度已经由 ClientHeight 表达过了
        // （Core 会把 Content 排进那个尺寸，Grid/Canvas 的蜂窝布局全按它算）。
        // 这里再减 = 双重扣减，子视图会被排到容器外面去
        // （实测过一次：容器 1647px、子视图按 1920px 排，最后一个元素底边溢出到 1867）。
        //
        // 判定"是不是内容根"：父容器是 android.R.id.content。
        // 不能用 View.Parent == null —— SetFrame 可能跑在 attach 之前，那时还没有父。
        if (view.Parent is AView parent && parent.Id == NAndroid.Resource.Id.Content)
        {
            ApplySafeAreaOffset(view, ref left, ref top);
        }

        // FrameLayout 下的定位方式是 margin，不是 x/y —— 这是 Android 没有
        // "绝对坐标"概念又要支持自由摆放的标准做法。
        //
        // ⚠ 这里必须<b>每次新建</b> LayoutParameters 实例，不能"就地改字段 + RequestLayout"。
        // 原因（Canvas 叠加时子视图丢失的根因，2026-09 修）：
        //   View.requestLayout() 会把"需要重新布局"的标志往上传，但<b>父容器已经处于
        //   layout-requested 状态时会短路</b>（AOSP 里是 if (mParent != null &&
        //   !mParent.isLayoutRequested()) mParent.requestLayout()）。
        //   而 Core 的 Arrange 是<b>同步</b>跑完一整棵树的：Canvas.ArrangeOverride 在一次
        //   调用里把 c1/c2/c3/c4 的 SetFrame 连着发出去。第一个子视图的 RequestLayout 能
        //   上达 FrameLayout，后面几个全被短路 —— 于是"这一趟到底有没有真的重新测量"
        //   取决于 FrameLayout 进来之前是否已被标脏，变成不确定行为，表现为
        //   <b>叠加时某个子视图整块不显示</b>（谁中招取决于时序）。
        //   重新赋值 LayoutParameters 会走 View.setLayoutParams()，那条路径无条件
        //   调 requestLayout()，不依赖父容器的当前状态，结果就确定了。
        //
        // 代价是每帧多分配一个小对象 —— 布局趟本就以"整棵树重算"为代价，这点分配可以忽略；
        // 换来的是行为可预测，值得。
        var lp = new FrameLayout.LayoutParams(Math.Max(0, width), Math.Max(0, height))
        {
            LeftMargin = left,
            TopMargin = top,
        };
        view.LayoutParameters = lp;
    }

    /// <summary>
    /// 补发子视图的 frame —— 堵"某个子视图永远停在 <c>WrapContent</c>"那个洞。
    ///
    /// <para>
    /// <b>洞在哪</b>：子视图的平台视图是各 handler 的 <c>MapAdd</c> 用 <c>WrapContent</c>
    /// 挂上去的，真正的尺寸要等 Core 的 <c>Arrange</c> 通过 <c>SetFrame</c>（落到
    /// <see cref="ApplyFrame"/>）下发。而 <c>View.Arrange</c> 有三道早退闸门
    /// —— 排列仍有效、槽位没变、纪元没变。<b>只要那一趟 Arrange 跑在子视图 handler
    /// 连接之前，<c>SetFrame</c> 就打空</b>；此后槽位不再变化，就再也不会重发 ——
    /// 子视图于是永远停在 <c>WrapContent</c>。
    /// 实测症状：横向条的首张卡是 88×48dp（WrapContent 的最小值），其余七张是 120×120dp。
    /// </para>
    ///
    /// <para>
    /// <b>为什么失效要打在子视图身上，而不是容器上</b>：<c>InvalidateArrange</c>
    /// 只沿 <c>Parent</c> 链<b>向上</b>冒泡，不会下探到子视图。对容器调它只会让容器自己重排，
    /// 子视图那三道闸门仍然全部成立（它仍"有效"且槽位未变）→ 照样早退、<c>SetFrame</c> 依旧不发。
    /// 只有把子视图自己的排列有效性清掉，它才会重跑 <c>Arrange</c> 并重发 frame。
    /// </para>
    ///
    /// <para>
    /// <b>此刻调用是安全的</b>：调用方刚用过 <c>change.Child.Handler.PlatformView</c>，
    /// 说明子视图 handler 已连接、<c>SetFrame</c> 不会再打空。失效冒泡到布局根会同步跑一整趟
    /// <c>Measure</c> + <c>Arrange</c>，与 <c>ViewChildrenCollection</c> 里"加一个子就整树重排"
    /// 的既有行为同量级，没有额外数量级的代价；也不会递归（本方法不触发二次 <c>Add</c>）。
    /// </para>
    ///
    /// <para>
    /// 只在拿不到子视图时静默返回 —— 与 <see cref="LayoutCommands"/> 一贯的"可降级"态度一致，绝不抛。
    /// </para>
    /// </summary>
    public static void RefreshChildFrame(LayoutChildChange change)
    {
        if (change.Child is IView child) child.InvalidateArrange();
    }

    /// <summary>
    /// 把内容根视图平移到"可用矩形"的起点。
    ///
    /// <para>
    /// <b>只做平移，不做收缩</b> —— 尺寸已由 <c>ClientWidth/ClientHeight</c> 表达
    /// （它们报的就是可用区大小），这里再减一次就是双重扣减。
    /// 实机踩过一次：容器被收缩到 1647px、而内部子视图仍按 1920px 排布，
    /// 最后一个元素底边溢出容器 10px（`0,1605-314,1867` vs 容器 `210..1857`）。
    /// </para>
    ///
    /// <para>
    /// 平移量从哪里取：<see cref="AndroidWindow.SafeAreaTop"/>（dp，由 <c>WindowHandler</c>
    /// 的 insets 监听器回写）。<b>这里读的是窗口对象的属性，不是自己去问 insets</b>
    /// —— 单一真相源，免得两处各算一遍算出不同结果。
    /// </para>
    ///
    /// <para>
    /// 拿不到窗口对象（对话框、或尚未挂上的情形）时<b>什么都不做</b>，
    /// 按 Core 原坐标落地 —— 与其它平台"不认识就不干预"一致，绝不抛。
    /// </para>
    ///
    /// <para>
    /// <b>只认 Activity 主窗口</b>：<see cref="AndroidContext.MainWindow"/> 只登记了主窗口，
    /// 对话框走 <c>Dialog</c> 那条路，其内容根不该套用主窗口的 insets。
    /// 未来若对话框也要避让系统栏，应把窗口对象挂到内容视图上而不是扩大这里的猜测 ——
    /// 宁可暂时不生效，也不要张冠李戴。
    /// </para>
    ///
    /// <para>
    /// 左右两条（横屏手势区）一并平移：竖屏通常为 0，横屏时内容确实要往内缩。
    /// 宽度由 <c>ClientWidth</c> 负责，这里同样不做减法。
    /// </para>
    ///
    /// <para>
    /// 密度换算走 <see cref="Dpi"/>（这里需要 dp→px，与调用方同一套规则）。
    /// </para>
    /// </summary>
    static void ApplySafeAreaOffset(AView view, ref int left, ref int top)
    {
        var window = AndroidContext.MainWindow;
        if (window is null || !window.IsActivity) return;

        // 双保险：确认这个内容根真的属于那个主窗口的 Activity。
        // 用 Activity 与视图的 Context 比对（视图的 Context 就是它所属的 Activity）。
        if (window.Activity is not { } activity) return;
        if (!ReferenceEquals(view.Context, activity)) return;

        float density = Dpi.Of(view);
        left += Dpi.ToPx(window.ContentInsetLeft, density);
        top += Dpi.ToPx(window.ContentInsetTop, density);
    }
}
