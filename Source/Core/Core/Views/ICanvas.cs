namespace MicroSugar.Mxui;

/// <summary>
/// 画布容器：子视图按<b>绝对坐标</b>摆放，互不影响、互相不推挤。
///
/// <para>
/// 与 <see cref="IStackPanel"/> / <see cref="IGrid"/> 是同一层级的三种布局意图：
/// <list type="bullet">
/// <item><see cref="IStackPanel"/> —— 线性排列，一个接一个。</item>
/// <item><see cref="IGrid"/> —— 按行列网格分格。</item>
/// <item><see cref="ICanvas"/> —— 谁都不管谁，各占各的坐标。</item>
/// </list>
/// 三者都继承 <see cref="IPanel"/>（都能装子视图），差别只在「装进去怎么摆」。
/// </para>
///
/// <para>
/// 子视图坐标通过附加属性挂载（与 <see cref="IGrid"/> 的 Row / Column 同一个套路，
/// 所以这个接口里也不出现 Left / Top —— 它们是<b>子视图身上</b>的附加属性，
/// 不是画布自己的属性。写法见 <c>Canvas.SetLeft</c> / <c>Canvas.SetTop</c>）：
/// <code>
/// var btn = new Button { Width = 120, Height = 40 };
/// Canvas.SetLeft(btn, 40);
/// Canvas.SetTop(btn, 80);
/// canvas.Children.Add(btn);
/// </code>
/// 未设置时默认 Left=0、Top=0（与 WPF / WinUI 的 Canvas 一致，即叠在左上角）。
/// </para>
///
/// <para>
/// <b>测量语义</b>：与 WPF 同源 —— 画布自身的 <c>DesiredSize</c> <b>不由子视图决定</b>。
/// 没显式设 <c>Width</c> / <c>Height</c> 时上报 0。原因是坐标是绝对的，
/// "把子视图的坐标算进包围盒"会让「子视图挪一下 → 父容器尺寸变 → 子视图被重新测量」
/// 成环，而且与 WPF 行为不一致。
/// 想让画布有尺寸，显式设 <c>Width</c> / <c>Height</c>，或把它放进会拉伸它的
/// 容器（Grid 的 Star 格、或默认 Stretch 的父容器 —— 注意后者的前提是画布是 Stretch 的，
/// 而 <c>Size.Zero</c> 的 DesiredSize 在 Stretch 下会被拉满槽位）。
/// </para>
///
/// <para>
/// <b>平台宿主</b>：坐标计算全在 Core，平台侧只需把算好的绝对坐标落到原生容器上。
/// 多数平台的容器宿主本来就绝对定位，可以直接与 <see cref="IStackPanel"/> / <see cref="IGrid"/> /
/// <see cref="IPanel"/> 共用 <c>PanelHandler</c>（WinUI Canvas、WinForms Panel、
/// Android FrameLayout、iOS/macOS Frame、Wasm absolute div）。
/// </para>
///
/// <para>
/// <b>例外是 GTK / GTK4。</b> 它们共用的自研 <c>Layout</c> 是"由父容器统一记账、
/// 在分配阶段落地子元素位置"的模型，而 GTK 另有语义完全对等的原生容器
/// <c>Gtk.Fixed</c>（<c>Put</c> / <c>Move</c>——绝对坐标、不推挤、允许重叠），
/// 且 GTK3 与 GTK4 的这两个方法同形。Canvas 因此单独走 <c>CanvasPanelHandler</c>
/// 直接包一个 <c>Gtk.Fixed</c>，不参与自研 Layout 的记账机制；
/// <see cref="IStackPanel"/> / <see cref="IGrid"/> / <see cref="IPanel"/> 仍走原 <c>PanelHandler</c>。
/// </para>
///
/// <para>
/// 这处例外不改变本接口的语义 —— 它只是"同一份布局意图在某个平台上用更合适的
/// 原生容器承载"。桥接层按 <c>ICanvas</c> 优先于 <c>IPanel</c> 匹配，
/// 因此 <c>is ICanvas</c> 在 Core 里始终是可用的精确判据。
/// </para>
///
/// <para>
/// <b>为什么 GTK 需要这处例外？</b> 因为 GTK 的定位模型是「父容器决定子元素位置」——
/// 两版都没有 <c>child.SetPosition(x, y)</c> 这类 API，位置只能由父容器在自己的
/// 分配阶段落地。而其余平台（WinForms 的 <c>Control.Location</c>、WinUI 的
/// <c>Canvas.SetLeft/SetTop</c>、iOS 的 <c>UIView.Frame</c>、Wasm 的 CSS <c>left/top</c>）
/// 都是"位置写在子控件自己身上"，所以它们的 Canvas 映射一行就够了。
/// 这是 GTK 工具箱的固有限制，不是本框架的设计选择。
/// </para>
/// </summary>
public interface ICanvas : IPanel
{
}
