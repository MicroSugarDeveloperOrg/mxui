using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 「这个坐标落在哪个控件上」—— 沿视觉树做命中测试，返回<b>最顶层</b>的指针目标。
///
/// <para>
/// <b>它回答的是什么、不是什么</b>：这是一次<b>纯几何</b>查询 ——
/// 只用 Core 自己已经算好的布局结果（<see cref="IView.LayoutRect"/>、子视图顺序、
/// <see cref="IScrollViewer"/> 的偏移），不碰任何平台 API、不需要 handler 就绪、
/// 也不要求指针事件真的发生过。所以它既能回答"刚才那一下点在谁身上"，
/// 也能回答"如果点在 (x, y)，会是谁"。
/// </para>
///
/// <para>
/// <b>为什么它必须存在</b>：原生映射的世界里命中测试是<b>平台替框架做的</b> ——
/// 每个控件一个原生句柄，原生控件收到事件后桥直接转发给 <see cref="IPointerTarget"/>。
/// 一旦出现"一个表面承载多个逻辑控件"的形态（自绘画布，或窗口级的统一命中），
/// 平台只能报"指针在<b>这个表面</b>的 (x, y)"，剩下的事 Core 得自己算 ——
/// 那就是本类型。接口侧的契约见 <see cref="IHitTest"/>。
/// </para>
///
/// <para>
/// <b>坐标系（最容易错的一条）</b>：<c>x</c> / <c>y</c> 是
/// <b>surface 自己的本地坐标</b>（逻辑像素 / DIP，左上原点、Y 向下）——
/// 与 <see cref="Input.PointerEventArgs.X"/> 同空间，也与
/// <see cref="PointerPosition.ToLocal"/> 的输出同空间。
/// <b>本方法不检查这个点是否落在 surface 内部</b>：surface 的
/// <see cref="IView.LayoutRect"/> 是相对<b>它父容器</b>的，与它自己的本地坐标差一个原点，
/// 拿它来比是错的。调用方按契约保证点在表面上 —— 平台报来的坐标本来就是表面内的
///（这也是 <see cref="IHitTest.HitTest"/> 的原话）。
/// 想从屏幕坐标进来，用 <see cref="HitTestScreenPoint"/>。
/// </para>
///
/// <para>
/// <b>算法（三步）</b>：子视图<b>倒序</b>扫描 → 点落在某个子的
/// <see cref="IView.LayoutRect"/> 内就下沉一层（减掉该矩形原点、补回滚动偏移）→
/// 递归；全部落空才轮到自己。逐条理由写在 <see cref="HitNode"/> 与
/// <see cref="TryDescend"/> 上。
/// </para>
///
/// <para>
/// <b>刻意不做的四件事</b>（"几何答案 ≠ 平台会路由给谁"，边界写清楚比含糊过去好）：
/// <list type="bullet">
/// <item><b>不看 <see cref="IView.ClipToBounds"/></b>：越界的子视图仍可能被命中。
/// 裁剪与命中在八个平台上本来就不联动（iOS 是"看得见点不到"、WinUI 是"被裁的不可命中"，
/// 见 <see cref="IView.ClipToBounds"/> 的说明），Core 不替它们统一 ——
/// 本方法给的是"按布局算，它在不在这儿"。</item>
/// <item><b>不看可见性</b>：Core 的视图模型里没有 Visibility 概念，
/// 也就没有"隐藏就不命中"这回事。</item>
/// <item><b>不看输入闸门</b>：<see cref="IWindow.IsInputTransparent"/>、
/// <see cref="IWindow.Shape"/>（视觉与输入一起裁）、平台的命中区域（input region）
/// 都是<b>平台侧的路由决定</b>，不影响这里的几何结论。</item>
/// <item><b>不看 <c>IsEnabled</c></b>：禁用只影响"命中之后会不会真的响应"，
/// 不影响"点在不在它身上"。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>最常用的姿势</b>（这正是本类型被需要的那一问 ——「拿到一个任意坐标，
/// 怎么判断是不是点在了某个元素上」）：
/// <code>
/// var hit = window.HitTestScreenPoint(screenX, screenY);
/// bool onMyButton = ReferenceEquals(hit, myButton);
/// </code>
/// <c>null</c> 的含义是"没落在任何指针目标上"（点在客户区外，或整棵树里没有一个
/// <see cref="IPointerTarget"/> 覆盖该点）。注意<b>容器自己就是指针目标</b>
/// （<c>Panel</c> 一族都实现 <see cref="IPointerTarget"/>），所以点在容器的空白处
/// 得到的是容器而不是 <c>null</c> —— 判定要用 <c>ReferenceEquals</c> 比对，
/// 而不是"非 null 即命中"。
/// </para>
///
/// <para>
/// <b>与事件通道的关系</b>：命中测试是<b>路由层</b>的事，不改变
/// <see cref="IPointerTarget"/> / <see cref="PointerEventArgs"/> /
/// <see cref="PointerCaptureService"/> 的契约 —— 两条路径最终都汇聚到
/// <c>IPointerTarget.OnPointerXxx</c>，变的只是"谁做命中测试"。
/// <b>捕获期间是例外</b>：指针被捕获时（<see cref="PointerCaptureService.Captured"/> 非 null）
/// 事件会被路由给捕获目标，与几何无关。本方法<b>不建模捕获</b> ——
/// 要复现"事件实际会去哪"，得先问捕获。
/// </para>
///
/// <para>
/// <b>浮层不在树里</b>：<see cref="IPopup"/> 刻意不进视觉树（见该接口的说明），
/// 映射到各平台的原生浮层原语上，所以本方法<b>永远遍历不到它</b>。
/// 要测浮层，对浮层自己的内容调 <see cref="HitTest"/>（它是另一块平台表面）。
/// </para>
/// </summary>
public static class PointerHitTest
{
    /// <summary>
    /// 在 <paramref name="surface"/> 的子树里找坐标 (x, y) 下最顶层的指针目标。
    ///
    /// <para>
    /// <paramref name="x"/> / <paramref name="y"/> 是 <paramref name="surface"/> 的
    /// <b>本地坐标</b>（DIP，左上原点、Y 向下），见类型注释的"坐标系"那一段。
    /// </para>
    ///
    /// <para>
    /// <b>只查子树，不查祖先</b>：结果要么是 <paramref name="surface"/> 自己，
    /// 要么是它的某个后代。点在 surface 之外时不会返回它的兄弟或父容器 ——
    /// 那是调用方该换一个 surface 去问的事。
    /// </para>
    /// </summary>
    /// <param name="surface">从哪个视图开始查（通常是承载指针事件的宿主表面）。</param>
    /// <param name="x">surface 本地坐标 X（DIP）。</param>
    /// <param name="y">surface 本地坐标 Y（DIP）。</param>
    /// <returns>最顶层命中的指针目标；没命中为 <c>null</c>。</returns>
    public static IPointerTarget? HitTest(this IVirtualView? surface, double x, double y)
    {
        if (surface is null) return null;

        // 与 PointerPosition.ToLocal 同一道守卫，理由也一样：布局语义（LayoutRect）
        // 与容器出口（Children / Content）都长在 IView 那一半上，IVirtualView 单独一个
        // 答不了这个问题 —— 它的两个成员（Handler / Parent）里没有任何几何。
        // 真实视图都兼具两者（View : MxObject, IView）。
        if (surface is not IView) return null;

        return HitNode(surface, x, y);
    }

    /// <summary>
    /// 把<b>屏幕坐标</b>换算成 surface 本地坐标，再做命中测试 ——
    /// 「刚才那一鼠标点在谁身上」的一步到位写法。
    ///
    /// <para>
    /// <paramref name="screenX"/> / <paramref name="screenY"/> 的坐标系 =
    /// <see cref="IPointerMonitorProvider.Poll"/> 报出的那个坐标系
    ///（见 <see cref="IScreenCoordinateMapper"/> 的接口注释）——
    /// 直接喂别的来源的坐标（例如 AppKit 的原生读数）不保证对得上。
    /// </para>
    ///
    /// <para>
    /// 两步都复用既有实现，不另开一条路：
    /// ① 屏幕坐标 → surface 本地坐标（DPI / 左下原点翻转 / 窗口边框的换算全部由桥负责）；
    /// ② 本地坐标 → 命中目标。
    /// 所以本方法的能力边界与那两条完全一致 ——
    /// 例如 <see cref="PointerMonitorMode.GlobalEvent"/> 模式的平台（Wasm）
    /// 只能读"监听器缓存的最近一份"，没 <c>StartWatching</c> 过就恒返回 <c>null</c>。
    /// </para>
    /// </summary>
    /// <param name="surface">从哪个视图开始查。</param>
    /// <param name="screenX">屏幕坐标 X（坐标系见上）。</param>
    /// <param name="screenY">屏幕坐标 Y（坐标系见上）。</param>
    /// <returns>最顶层命中的指针目标；换算不出来或没命中为 <c>null</c>。</returns>
    public static IPointerTarget? HitTestScreenPoint(this IVirtualView? surface, double screenX, double screenY)
    {
        if (surface is null) return null;

        if (surface.ToLocal(screenX, screenY) is not Point local) return null;

        return HitTest(surface, local.X, local.Y);
    }

    /// <summary>
    /// 递归主体：先问子视图（倒序），全落空才返回自己。
    ///
    /// <para>
    /// <b>为什么"自己"也要算</b>：容器（<c>Panel</c> 一族经 <c>PointerView</c>）本身就是
    /// <see cref="IPointerTarget"/>，所以"点在容器的 Padding / 空白处"应当如实返回容器 ——
    /// 它确实收到了这次指针事件。而 <c>Window</c> / <c>Popup</c> 不是指针目标，
    /// 于是返回 <c>null</c>，这正是"点在客户区空白处"的正确答案。
    /// </para>
    /// </summary>
    static IPointerTarget? HitNode(IVirtualView node, double x, double y)
    {
        // 两类容器各有出口，且只有这两类（两者不会同时成立：
        // Window 不实现 IPanel，Panel 一族不实现 IWindow）。
        if (node is IPanel panel)
        {
            var children = panel.Children;

            // 倒序 = 从最上层往下找。Core 的顺序语义是"后加的画在上面"
            //（ViewChildrenCollection 追加即置顶），八个桥都按同一份索引落地 ——
            // WinForms 的 Controls 恰好相反，由该桥在 MapAdd 里翻转索引抵消，
            // 所以"Core 索引倒序"与"平台看到的层次"是一致的。
            for (int i = children.Count - 1; i >= 0; i--)
            {
                var hit = TryDescend(node, children[i], x, y);
                if (hit is not null) return hit;
            }
        }
        else if (node is IWindow window)
        {
            // 窗口是唯一一个"不是 IPanel 的容器"，出口是单数的 Content。
            //
            // ⚠️ **TitleBarContent 刻意不参与遍历**。它的 Arrange 矩形是
            // "相对标题栏宿主"的坐标（见 IWindow.TitleBarContent 的说明：标题带在
            // 客户区之外，各平台客户区口径都已把它排除），与传进本方法的
            // **客户区坐标不是同一个坐标系**。混进来会得到一个稳定错误：
            // 标题带与内容都以 (0, 0) 附近起算，于是客户区顶部的点会命中标题带里的控件。
            // 要测标题带，对 TitleBarContent 自己调 HitTest —— 那是另一块宿主表面，
            // 坐标由该宿主的桥给出，与本窗口的客户区无关。
            var hit = TryDescend(node, window.Content, x, y);
            if (hit is not null) return hit;
        }

        return node as IPointerTarget;
    }

    /// <summary>
    /// 试着从 <paramref name="parent"/> 下沉到 <paramref name="child"/>：
    /// 点不在子的占位里就返回 <c>null</c>（= 这个子没被命中，让调用方继续扫下一个），
    /// 在的话把坐标换算成子的本地坐标再递归。
    /// </summary>
    static IPointerTarget? TryDescend(IVirtualView parent, IVirtualView? child, double x, double y)
    {
        if (child is not IView childView) return null;

        // ① 占位判定。<see cref="IView.LayoutRect"/> 是 Arrange 的最终结果 ——
        //    已扣 Margin、已施加对齐（见 View.Arrange → ApplyAlignment），
        //    所以"Margin 让出来的那一圈"和"对齐之后空出来的那一块"天然不算命中，
        //    这里不需要为它们写任何额外逻辑。
        //    边界是**半开**的（Rect.Contains：x ∈ [X, X+W)），相邻子视图在共用边上
        //    不会同时命中 —— 与"最顶层优先"配合，答案唯一。
        if (!childView.LayoutRect.Contains(x, y)) return null;

        // ② 坐标下沉一层：减掉子视图相对父容器的原点。
        double childX = x - childView.LayoutRect.X;
        double childY = y - childView.LayoutRect.Y;

        // ③ 滚动偏移要补回来（只有滚动容器需要，见 IScrollViewer）：
        //    滚动容器的子视图 LayoutRect 是**内容坐标** —— 它不随偏移变化
        //    （见 ScrollViewer 的类型注释："平移由平台负责"），而传进来的 x / y 是
        //    **视口坐标**，两者恰好差一个 offset。不补的话，滚过之后命中会整体
        //    偏掉"滚了多远"，而且偏的方向还是反的。
        //
        //    这一步不需要额外判断"点是否还在视口内"：偏移一旦补回，
        //    "已被滚出视口的子视图"自然算不中（它的内容坐标区间与换算后的点对不上）。
        if (parent is IScrollViewer scroll)
        {
            childX += scroll.HorizontalOffset;
            childY += scroll.VerticalOffset;
        }

        return HitNode(child, childX, childY);
    }
}
