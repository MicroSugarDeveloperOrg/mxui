namespace MicroSugar.Mxui;

/// <summary>
/// 「能把本视图的内容裁剪到自己边界内 / 不裁剪」的能力声明。
///
/// <para>
/// <b>为什么需要它</b>：与 <see cref="IBackgroundSetter"/> 同源 ——
/// <see cref="IView.ClipToBounds"/> 定义在 <see cref="IView"/> 上、映射注册在全局共享的
/// <see cref="ViewHandler.ViewMapper"/> 上游，所以八个平台的<b>每一个</b> handler 装配时
/// 都会执行到这条映射。而框架侧拿到的平台视图是无类型的
/// （<see cref="IPlatformView.View"/> 是 <c>object?</c>），
/// <see cref="IViewHandler"/> 这一层根本不知道平台视图是 <c>Panel</c>、<c>Canvas</c>
/// 还是 <c>FrameLayout</c>。于是用<b>能力查询</b>代替类型列举：
/// handler 想支持就实现本接口，框架侧 <c>if (handler is IClipBoundsSetter setter)</c> 一判。
/// </para>
///
/// <para>
/// <b>参数为什么是一个 <c>bool</c> 而不是"裁剪矩形"</b>：
/// 裁剪的区域永远就是本视图自己的边界，没有第二种可能 ——
/// 把 <see cref="Rect"/> 也传进来会凭空造出一个"平台可以自己改裁剪范围"的自由度，
/// 而那个自由度正是八个平台再次分裂的入口。真正的矩形由平台自己从既有的
/// <c>SetFrame</c> 结果里拿（只有 WinUI 的 <c>UIElement.Clip</c> 需要显式矩形，
/// 它自己缓存本值、在尺寸变化时重设即可）。
/// </para>
///
/// <para>
/// <b>实现要求</b>：
/// <list type="number">
/// <item>平台视图类型不符时静默返回（本方法可能被非目标类型的 handler 调到）。</item>
/// <item>值未变化时不要写原生属性 —— 那会触发无谓的重绘。允许被重复调用。</item>
/// <item><b>平台表达不了的值降级为"无操作"，绝不抛异常</b> ——
/// 与背景一样，这是个纯外观属性，让它把一次属性赋值变成整个应用崩溃是不可接受的。
/// 但降级<b>必须写进本方法的 XML 注释</b>，让"这里关不掉"是一句有据可查的结论。</item>
/// <item><b><c>DisconnectHandler</c> 里要清干净</b>：缓存字段归零 + 撤下平台侧状态。
/// handler 会被复用，留着上一轮的值会让下一个视图带着上一轮的裁剪设置。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>八平台支持矩阵（2026-09-17 实测 + 官方文档核对，证据分三级）</b>
/// —— <c>[实测]</c> 本机跑出来的数字 · <c>[文档]</c> 官方文档原文 + 绑定 API 存在 ·
/// <c>[待验]</c> 尚未在真机/真窗口上跑：
/// <list type="bullet">
/// <item><b>WinForms</b>：默认<b>裁</b>。<c>true</c> = 无操作；<c>false</c> = <b>无操作</b>
/// —— <b>物理上关不掉</b>（子控件是真 HWND，Win32 把它裁到父客户区）。
/// <c>[实测]</c> 用 <c>GetClipBox(GetDC(child.Handle))</c> 量：普通 <c>Panel</c> 得到 60x40、
/// 父设 <c>Region</c> 时子控件 0x0、直接挂 <c>Form</c> 120x100、<c>Panel</c> 套 <c>Panel</c> 逐层各裁。
/// ⚠️ <c>Graphics.VisibleClipBounds</c> 在这里<b>骗人</b>（四种情形全报 120x100），判 WinForms 裁剪只能用 <c>GetClipBox</c>。</item>
/// <item><b>Wasm</b>：默认<b>裁</b>。走 CSS <c>overflow</c> —— <c>true</c> = <c>overflow:hidden</c>、
/// <c>false</c> = <c>visible</c>。<b>本能力落地前桥里已写死 <c>hidden</c></b>，
/// 所以落地时要把那处写死的写法改成受控的。<c>[文档]</c> 桥源码 + CSS 规范。</item>
/// <item><b>Android</b>：默认<b>裁</b>。<c>true</c> = 无操作；<c>false</c> = <c>SetClipChildren(false)</c>
/// （<c>ViewGroup</c> 的方法，只能作用于容器）。<c>[文档]</c> 绑定确认，<b>真机待验</b>。</item>
/// <item><b>GTK3</b>：默认<b>裁</b>（未声明 clip 时 GTK 把 clip 设成 widget 的 allocation）。
/// <c>true</c> = 无操作；<c>false</c> = <b>无操作</b> —— <b>未找到已验证路径</b>。
/// <c>[实测]</c> 子控件 <c>cr.ClipExtents()</c> = 60x40，两条重绘路径读数完全一致。
/// 两条死路都实测过，别再照文档字面照抄：
/// ① <c>SetClip(自己∪子元素)</c> 声明并集 ⇒ 宿主 clip 确实变大（240x200），
/// 但子控件<b>零次 draw</b>（变成"空白"那一态）；
/// ② 自研 <c>Container</c> 想自带 <c>GdkWindow</c> <b>必须重写 <c>OnRealize</c> 自己建窗口</b>，
/// 只设 <c>HasWindow = true</c> 会在 <c>gtk_widget_real_realize</c> 断言失败并 <b>abort 整个进程</b>。</item>
/// <item><b>GTK4</b>：默认<b>不裁</b>。<c>SetOverflow(Overflow.Hidden / Visible)</c> 双向都行。
/// <c>[文档]</c> 官方 enum 原文：<i>"Content is clipped to the bounds of the area.
/// Content outside the area is not drawn and cannot be interacted with."</i>（since 4.0）。<b>未跑窗口</b>。</item>
/// <item><b>WinUI</b>：默认<b>不裁</b>。<c>UIElement.Clip = new RectangleGeometry(...)</c> / <c>null</c>，
/// 裁的是<b>整棵子树</b>。<c>[文档]</c> MS Learn 原文：<i>"The clipped area isn't hit-testable."</i>
/// ⚠️ <b>尺寸变化时必须重设</b>（矩形是显式的，不会跟着 <c>Width</c>/<c>Height</c> 走）。<b>未跑窗口</b>。</item>
/// <item><b>iOS</b>：默认<b>不裁</b>（<c>UIView.ClipsToBounds</c> 默认 <c>false</c>），一行即可双向。<c>[文档]</c> 绑定确认，<b>无设备</b>。</item>
/// <item><b>macOS</b>：默认<b>不裁</b>（<c>NSView.ClipsToBounds</c>）。⚠️ 官方发布说明：<b>默认值按"链接的 SDK"分</b>
/// —— 链 macOS 14 SDK 的默认 <c>false</c>、链旧 SDK 的默认 <c>true</c>；
/// 但该属性<b>可用回 10.9</b>，所以设 <c>true</c> / <c>false</c> 都<b>不需要版本守卫</b>。<b>未真机</b>。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>两个平台"关不掉"要如实告知，不要试图绕</b>：WinForms 是操作系统的机制（HWND 裁剪），
/// GTK3 是它自己的 clip 契约 —— 想关掉等于放弃原生子控件改全自绘，
/// 那是另一个量级的取舍（会丢掉原生观感，与本框架"原生映射保留原生观感"的立场冲突）。
/// 所以本框架的立场是：<b>默认 <c>true</c> 让八平台语义一致，
/// 而 <c>false</c> 在能力矩阵里如实标注"做不到"</b>。
/// </para>
///
/// <para>
/// 上面这段是"Panel 类容器"的矩阵，<c>Canvas</c> / <c>ScrollViewer</c> /
/// <c>Window</c> 三类容器的落地情况不在其中。
/// </para>
///
/// <para>
/// <b>ScrollViewer / Window 也声明本接口</b>（2026-09-18 补，此前是遗漏）：
/// <c>IScrollViewer : IPanel</c>、<c>IWindow : IView</c>，两者都会走到这条映射。
/// 落地分两档 —— <c>ScrollViewer</c> 在 GTK4 / iOS / macOS / Android 上**真落地**
/// （那里的"裁剪"与"滚动"是两个独立旋钮），在 WinForms / GTK3 / WinUI / Wasm 上**如实无操作**
/// （那里的裁剪就是滚动本身，关掉它等于不再滚动）；<c>Window</c> 则八平台一致无操作
/// （窗口内容被窗口系统裁在窗口内，是"窗口"这个概念本身的约束）。理由逐条写在各自 handler 里。
/// </para>
///
/// <para>
/// <b>与自绘层的分工</b>：本接口补的是"<b>原生控件</b>那半边"。自绘那半边已有自己的裁剪原语
/// （<c>Core/Render</c> 里 <c>IDrawingContext.ClipRectangle</c>），两者必须<b>共用同一个几何来源</b>
/// —— 也就是 Core 算出来的 <see cref="IView.LayoutRect"/> —— 否则会出现
/// "自绘层裁了、原生层没裁"这种最难查的错位。
/// </para>
/// </summary>
public interface IClipBoundsSetter
{
    /// <summary>
    /// 设置是否把内容裁剪到本视图的边界内。
    /// <c>true</c> = 越界部分不显示；<c>false</c> = 让越界部分显示出来。
    ///
    /// <para>
    /// <b>默认值是 <c>true</c>，所以每个声明了本能力的 handler 在装配时都会先收到一次
    /// <c>true</c></b>（见 <see cref="IView.ClipToBounds"/> 的说明）——
    /// 这不是多余的一次调用，对 GTK4 / WinUI / iOS / macOS 这四桥来说它<b>就是"打开裁剪"本身</b>，
    /// 因为它们的原生默认值在相反的一侧。
    /// </para>
    ///
    /// <para>
    /// <b>本平台能双向支持吗</b>：不能就<b>如实降级为无操作</b>，并在实现处写明原因
    /// （WinForms、GTK3 就是这么处理的）。把"做不到"实现成"抛异常"或"假装做了"都不接受。
    /// </para>
    /// </summary>
    void SetClipToBounds(bool clipToBounds);
}
