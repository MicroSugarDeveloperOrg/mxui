namespace MicroSugar.Mxui;

/// <summary>
/// 「把<b>屏幕坐标</b>换算成<b>本原生视图的本地坐标</b>」的能力（可选，桥的 handler 实现）。
///
/// <para>
/// <b>为什么需要这个接口</b>：<see cref="IMxuiApplication.PointerMonitor"/> 报出的位置是
/// <b>屏幕坐标</b>（跨应用、与任何视图无关），而应用真正要用的往往是
/// 「鼠标在我这个控件里的哪儿」。这两者之间的换算，Core <b>算不出来</b> ——
/// 见下面「为什么不在 Core 里算」。
/// </para>
///
/// <para>
/// <b>入参坐标系 = <see cref="IPointerMonitorProvider.Poll"/> 报出的那个坐标系</b>
/// （也就是各桥自己那份"屏幕坐标"）。这是本接口最要紧的一条约定：
/// 桥同时是这两个 API 的实现方，所以它<b>天然知道两边是同一个空间</b>，
/// 于是这个换算在桥内是恒等的（WinForms 的 <c>Cursor.Position</c> 与
/// <c>Control.PointToClient</c> 都吃物理像素；AppKit 的 <c>CurrentMouseLocation</c> 与
/// <c>NSWindow.ConvertPointFromScreen</c> 都吃左下原点的点；GTK 的 root 坐标与
/// <c>Gdk.Window.GetOrigin</c> 同源）。<b>换一个入参坐标系，这个接口就无法实现</b> ——
/// 因为 Core 无从知道哪个桥的读数是什么单位。
/// </para>
///
/// <para>
/// <b>为什么不在 Core 里算</b>（这是本接口存在的全部理由，实测过不是理论风险）：
/// 唯一看似可行的纯 Core 路径是「<see cref="IWindow.X"/> / <see cref="IWindow.Y"/>
/// 减去沿 <c>Parent</c> 链累加的 <see cref="IView.LayoutRect"/>」，但它有两处硬伤 ——
/// <list type="number">
/// <item><b>原点不对</b>：四个桌面桥写进 <see cref="IWindow.X"/> / <see cref="IWindow.Y"/> 的都是
/// <b>窗口外框</b>原点而非客户区原点（WinForms <c>f.Left</c>、macOS <c>w.Frame.X</c>、
/// WinUI <c>pos.X / scale</c>、GTK <c>ev.X</c>）。差值是标题栏 + 边框的高度，
/// 随平台与主题而变 —— 结果会稳定地偏掉一条标题栏，比随机错误更难发现。</item>
/// <item><b>Y 轴方向可能相反</b>：macOS 的 <c>NSWindow.Frame</c> 是<b>左下原点</b>，
/// 而该桥的 <see cref="IPointerMonitorProvider.Poll"/> 读数（<c>CurrentMouseLocation</c>）
/// 也是左下原点、桥内明确声明<b>不做翻转</b>。两者对不上，符号会反。</item>
/// <item><b>单位不一定同系</b>：<see cref="IPointerMonitorProvider.Poll"/> 报的是
/// <b>平台原生像素</b>（WinForms 的 <c>Cursor.Position</c> 是物理像素），
/// 而 Core 的 <see cref="IView.LayoutRect"/> 是<b>逻辑像素</b>。
/// Core 无从判断哪个桥是哪种 —— 只有平台知道自己的 DPI 换算该不该做。</item>
/// </list>
/// 这三条都不是"再加一点小心就能修好"的偏差，而是<b>只有平台自己知道答案</b>的信息。
/// 所以按本仓库处理这类问题的既有姿态（<see cref="ICursorSetter"/> /
/// <see cref="IClipBoundsSetter"/> / <see cref="IPointerLocker"/> 同一族），
/// 把它做成一个<b>能力接口</b>：桥实现得了就实现，实现不了就不实现，
/// 应用侧 <c>if (handler is IScreenCoordinateMapper m)</c> 一判即可。
/// </para>
///
/// <para>
/// <b>与 <see cref="IHitTest"/> 的分工</b>：两者都跟"指针在哪"有关，但答的是不同的问题 ——
/// <list type="bullet">
/// <item><see cref="IHitTest"/> 是<b>路由层</b>的问题：「这个坐标落在哪个控件上」，
/// 输入已经是宿主表面坐标，不需要屏幕信息。</item>
/// <item>本接口是<b>坐标空间</b>的问题：「屏幕坐标换算成本视图本地坐标是多少」，
/// 输出给应用用来画十字线、做局部命中判定、显示读数。</item>
/// </list>
/// 自绘模式下两者配合：先 <see cref="IHitTest"/> 找到目标控件，再对本接口的返回值
/// 减去该控件的 <see cref="IView.LayoutRect"/> 得到它的本地坐标
///（这段累加由 <c>PointerPosition</c> 统一做，见该类型的注释）。
/// </para>
///
/// <para>
/// <b>谁来实现</b>：桥接层里<b>承载其他视图的容器</b> handler —— 原生映射世界里的
/// <c>PanelHandler</c> / <c>WindowHandler</c>；自绘世界里的<b>画布宿主</b> handler。
/// 不需要每个 handler 都实现：查询会沿 <c>Parent</c> 链<b>上溯到最近的实现者</b>，
/// 再把中间各层的 <see cref="IView.LayoutRect"/> 减掉（见 <c>PointerPosition.ToLocal</c>）。
/// 于是「原生映射下就地命中、自绘下命中画布」是<b>同一段代码</b>，
/// 不需要为自绘另开一条路 —— 这正是本设计要保证的兼容性。
/// </para>
///
/// <para>
/// <b>不许抛</b>：换算不出来（原生视图还没创建、窗口还没显示、平台给不出）时返回 <c>null</c> ——
/// 那是正常的能力分支，不是故障。与 <see cref="IPointerMonitorProvider.Poll"/> 的
/// 「拿不到就说拿不到，不用 (0,0) 冒充」是同一条立场。
/// </para>
/// </summary>
public interface IScreenCoordinateMapper
{
    /// <summary>
    /// 把屏幕坐标换算成本原生视图的本地坐标。
    ///
    /// <para>
    /// <paramref name="screenX"/> / <paramref name="screenY"/> 的坐标系见接口注释
    /// （=<see cref="IPointerMonitorProvider.Poll"/> 报出的那个坐标系）。
    /// </para>
    ///
    /// <para>
    /// <b>返回值必须是"逻辑像素（DIP）"</b>，不是平台原生像素 —— 这一点不能省：
    /// <c>PointerPosition.ToLocal</c> 拿到本方法的返回值后，还要<b>减去</b>各层
    /// <see cref="IView.LayoutRect"/>，而那是逻辑像素。若这里交回物理像素，
    /// 150% 缩放下结果会整体偏大 1.5 倍。各桥自己的 DPI 换算工具该在这一步用上
    ///（WinForms 的 <c>Dpi.ToLogical</c>、GTK 的 <c>Dpi.ToDip</c>；
    /// AppKit 的 point 与 Core 的 DIP 同系，不需要换算）。
    /// </para>
    ///
    /// <para>
    /// <b>返回值的原点与轴向 = 本视图的客户区左上角、Y 向下</b>，
    /// 与 <see cref="Input.PointerEventArgs.X"/> / <see cref="IView.LayoutRect"/> 同系。
    /// 平台若用的是左下原点（AppKit）或客户区之外的原点（窗口外框），
    /// <b>换算要在本方法内做完</b> —— Core 无从知道这些差异（理由见接口注释）。
    /// </para>
    ///
    /// <para>
    /// 换算不出来返回 <c>null</c>（不抛、不用 (0,0) 冒充）。
    /// </para>
    /// </summary>
    /// <param name="screenX">屏幕坐标 X（坐标系见接口注释）。</param>
    /// <param name="screenY">屏幕坐标 Y（坐标系见接口注释）。</param>
    /// <returns>本视图本地坐标（逻辑像素，左上原点）；换算不出来为 <c>null</c>。</returns>
    Point? ScreenToLocal(double screenX, double screenY);
}
