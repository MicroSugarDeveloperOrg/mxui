namespace MicroSugar.Mxui;

/// <summary>
/// 「指针此刻在<b>这个视图</b>的哪儿」——把 <see cref="IMxuiApplication.PointerMonitor"/>
/// 报出的屏幕坐标，换算成某个视图的本地坐标。
///
/// <para>
/// <b>为什么是扩展方法而不是 <see cref="IMxuiApplication.PointerMonitor"/> 上的成员</b>
/// （这里记下理由免得被"顺手搬过去"）：
/// <list type="bullet">
/// <item><b>概念归属</b>：「在<b>这个控件</b>里的哪儿」是个<b>视图作用域</b>的问题 ——
/// 离开"哪个控件"这句话就没有意义。它不是一个全局事实，而是"全局事实 + 这个视图"的<b>派生值</b>。</item>
/// <item><b>反向耦合</b>：<see cref="IPointerMonitorProvider"/> 的注释里写明，
/// 它取代的旧 <c>IPointerPoller</c> 的病根是「能力挂在 <c>PanelHandler</c> 上，
/// 于是'读全局事实'要先找一个视图借道」。让全局服务反过来持有视觉树知识，
/// 是<b>同一个错误的镜像</b> —— 换了个方向，耦合一点没少。</item>
/// <item><b>可测</b>：纯函数式的静态方法不依赖 <c>SharedApplication</c> 是否就绪，
/// 契约测试可以直接喂坐标进来。</item>
/// </list>
/// 调用点因此写成 <c>myCanvas.GetCurrentPosition()</c> —— 与
/// <see cref="IView"/> 上的其它"问自己"的查询同形。
/// </para>
///
/// <para>
/// <b>屏幕坐标从哪来</b>：<see cref="GetCurrentPosition"/> 内部调
/// <see cref="IPointerMonitorProvider.Poll"/>（<b>不订阅</b> <c>Changed</c>，
/// 也不会因此启动平台监控 —— 与"只想按需读一次"那条路径一致）。
/// 想自己控制读的时机就用 <see cref="ToLocal"/> 重载，把坐标喂进来。
/// </para>
///
/// <para>
/// <b>解析规则</b>（<see cref="ToLocal"/> 的全部内容，也是自绘兼容性的落点）：
/// 沿 <see cref="IVirtualView.Parent"/> 链<b>上溯</b>，找到<b>第一个</b> handler 实现了
/// <see cref="IScreenCoordinateMapper"/> 的祖先，让它把屏幕坐标换算成它自己的本地坐标，
/// 再把<b>中间各层</b>的 <see cref="IView.LayoutRect"/> 累加减掉。两种世界因此共用一条代码路径 ——
/// <list type="bullet">
/// <item><b>原生映射</b>（每控件一个原生句柄）：最近的实现者往往就是视图自己（或它的直接容器），
/// 中间零层，累加为零 —— 结果由平台的原生 <c>PointToClient</c> 直接给出，精确处理
/// DPI / 边框 / 翻转。</item>
/// <item><b>自绘</b>（一个画布宿主承载多个逻辑控件）：最近的实现者是<b>画布宿主</b>，
/// 它给出画布本地坐标，再减去画布内各层逻辑控件的 <see cref="IView.LayoutRect"/> ——
/// 全是 Core 自己的逻辑布局，无平台参与。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>拿不到就返回 <c>null</c></b>，绝不用 (0,0) 或"减去外框原点"的近似值冒充：
/// 后者会稳定地偏掉一条标题栏的高度（理由见 <see cref="IScreenCoordinateMapper"/>），
/// 那比明确的"读不到"难查得多。返回 <c>null</c> 的三种情形 ——
/// ①上溯到根都没有 handler 实现 <see cref="IScreenCoordinateMapper"/>；
/// ②最近的实现者<b>拒绝回答</b>（原生视图还没创建等）；
/// ③<see cref="GetCurrentPosition"/> 那一路读不到全局指针位置。
/// </para>
///
/// <para>
/// <b>与事件通道的区别</b>：<see cref="Input.PointerEventArgs.X"/> 本来就是视图本地坐标，
/// 且只在指针<b>动</b>的时候来。本类型回答的是"<b>此刻</b>在哪儿"，
/// 指针静止时也问得出来 —— 与 <see cref="IPointerMonitorProvider.Poll"/>
/// 「可随时问的当前值」同一条定位。两者互不替代。
/// </para>
/// </summary>
public static class PointerPosition
{
    /// <summary>
    /// 读<b>此刻</b>的全局指针位置，并换算成 <paramref name="view"/> 的本地坐标。
    ///
    /// <para>
    /// 内部走 <see cref="IPointerMonitorProvider.Poll"/> ——
    /// 平台读不出全局位置（<see cref="PointerMonitorMode.None"/>，或宿主没调
    /// <c>UsePointerMonitor&lt;T&gt;()</c>）、或换算不出来时返回 <c>null</c>。
    /// </para>
    ///
    /// <para>
    /// <b>不启动监控</b>：只是读一次，不订阅 <c>Changed</c>。
    /// 但注意 <see cref="PointerMonitorMode.GlobalEvent"/> 模式的平台（Wasm）
    /// 只能读"监听器缓存的最近一份" —— 那里没 <c>StartWatching</c> 过就恒返回 <c>null</c>，
    /// 这是该模式的结构性事实（浏览器没有同步读鼠标的 API），不是缺陷。
    /// </para>
    /// </summary>
    /// <param name="view">要换算到哪个视图的本地坐标。为 <c>null</c> 时返回 <c>null</c>。</param>
    /// <returns>指针在 <paramref name="view"/> 中的本地坐标；读不到为 <c>null</c>。</returns>
    public static Point? GetCurrentPosition(this IVirtualView? view)
    {
        if (view is null) return null;

        var app = MxuiApplication.SharedApplication;
        if (app is null) return null;

        var state = app.PointerMonitor.Poll();
        if (state is null) return null;
        if (state.X is not double screenX || state.Y is not double screenY) return null;

        return view.ToLocal(screenX, screenY);
    }

    /// <summary>
    /// 把给定的屏幕坐标换算成 <paramref name="view"/> 的本地坐标（解析规则见类型注释）。
    ///
    /// <para>
    /// <paramref name="screenX"/> / <paramref name="screenY"/> 的坐标系 =
    /// <see cref="IPointerMonitorProvider.Poll"/> 报出的那个坐标系
    /// （见 <see cref="IScreenCoordinateMapper"/> 的接口注释）——
    /// 直接喂别的来源的坐标（例如 AppKit 的原生读数）不保证对得上。
    /// </para>
    /// </summary>
    /// <param name="view">要换算到哪个视图的本地坐标。为 <c>null</c> 时返回 <c>null</c>。</param>
    /// <param name="screenX">屏幕坐标 X。</param>
    /// <param name="screenY">屏幕坐标 Y。</param>
    /// <returns>本地坐标；换算不出来为 <c>null</c>。</returns>
    public static Point? ToLocal(this IVirtualView? view, double screenX, double screenY)
    {
        if (view is null) return null;

        // 布局语义（LayoutRect）在 IView 上，Handler / Parent 在 IVirtualView 上 ——
        // 两个接口互不继承，而本方法两样都要用，所以从入口就要求两者兼具。
        // 真实视图都满足（View : MxObject, IView，由 MxObject 提供 IVirtualView 那一半）。
        if (view is not IView) return null;

        for (var cursor = view; cursor is not null; cursor = cursor.Parent)
        {
            if (cursor.Handler is not IScreenCoordinateMapper mapper) continue;

            // 最近的实现者是权威：它说读不出来就是读不出来，**不再往上找** ——
            // 再上一层给的是另一个原点的答案，减掉本层的 LayoutRect 只会得到
            // 一个"看起来像数字"的错值。诚实返回 null。
            if (mapper.ScreenToLocal(screenX, screenY) is not Point anchor) return null;

            // anchor 是 cursor 的本地坐标；把 view 相对 cursor 的偏移减掉。
            // 累加的是 view、view.Parent、… 直到（不含）cursor 的 LayoutRect ——
            // LayoutRect 是"相对父容器的位置"（见 Rect 的注释），所以逐层相加即为总偏移。
            double offsetX = 0d, offsetY = 0d;
            for (var step = view; step is not null && !ReferenceEquals(step, cursor); step = step.Parent)
            {
                // 链上有一环没有布局语义（不是 IView）⇒ 它的位置无从得知，
                // 累加必然算错。宁可说"读不到"，不交一个少减了一层的数字。
                if (step is not IView laid) return null;

                offsetX += laid.LayoutRect.X;
                offsetY += laid.LayoutRect.Y;
            }

            return new Point(anchor.X - offsetX, anchor.Y - offsetY);
        }

        // 上溯到根都没有实现者 —— 本平台（或本视图的容器）没接这个能力。
        return null;
    }
}
