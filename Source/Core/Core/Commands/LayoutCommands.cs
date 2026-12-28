namespace MicroSugar.Mxui;

/// <summary>
/// 布局相关的 Handler 命令名。
///
/// 走的是 <see cref="IViewHandler.Invoke(string, object?)"/> 这条已有通道，
/// 不新增机制：子视图增删是"动作"而不是"属性"，所以用 Command 而不是 PropertyMapper。
///
/// 平台侧只要在 CommandMapper 里注册这几个键，就能接管容器行为；
/// 没注册的键 <c>Invoke</c> 返回 false，Core 侧不依赖返回值，属于可降级的能力。
/// </summary>
public static class LayoutCommands
{
    /// <summary>把子视图追加到容器末尾。args 为 <see cref="LayoutChildChange"/>。</summary>
    public const string Add = "Add";

    /// <summary>
    /// 在指定位置插入子视图。args 为 <see cref="LayoutChildChange"/>。
    ///
    /// <para>
    /// <b>平台侧必须消费 <see cref="LayoutChildChange.Index"/>，不能当成 Add 处理</b>
    /// （2026-09 确立的契约，此前 10 个平台里有 9 个把它降级成了 Add）。
    /// </para>
    ///
    /// <para>
    /// 理由：<b>子视图的顺序同时就是绘制层次</b>。Core 的 <c>ViewChildrenCollection</c>
    /// 是一个有序列表，而各平台的原生容器（WinForms <c>Controls</c>、WinUI <c>Canvas.Children</c>、
    /// Android <c>FrameLayout</c>、iOS/macOS <c>Subviews</c>、Wasm DOM、GTK <c>Layout</c>）
    /// 在"按索引插入"的同时也决定"谁画在谁上面"。
    /// 如果平台侧忽略 index 一律追加，就会出现
    /// <b>Core 里排第一、屏幕上却画在最上面</b> —— 两边对"顺序"的理解直接矛盾，
    /// 且不抛任何异常（静默错误）。这与 <see cref="SetFrame"/> 的单位约定属于同一类：
    /// 是接口两侧必须对齐的隐含前提。
    /// </para>
    ///
    /// <para>
    /// <b>允许降级的唯一情形</b>：宿主本身没有索引概念。
    /// 目前只有 GTK / GTK4 的 <c>Gtk.Fixed</c>（Canvas 专用宿主）属于此类 ——
    /// 它只有 <c>Put(child, x, y)</c>。这类情况下 Canvas 靠绝对坐标摆放，
    /// 层次需求可由调用方调整 <c>Children</c> 顺序 + 重新挂载满足，
    /// 属于"平台确实不支持"而非"该做而漏了"。这类降级点必须在桥接代码里有明确注释。
    /// </para>
    ///
    /// <para>
    /// <b>平台侧的层次方向各不相同，必要时必须翻转索引</b>：本框架的顺序语义是
    /// <b>靠后的画在上面</b>（索引越大越靠上）。多数平台原生就是这个方向
    /// （WinUI <c>Canvas.Children</c>、Wasm DOM、Android/iOS/macOS 的 <c>Subviews</c>），
    /// 直接同序插入即可。但 <b>WinForms 的 <c>Controls</c> 恰好相反</b> ——
    /// <c>Controls[0]</c> 在最上层（实测：两个重叠控件，索引小者赢得 <c>GetChildAtPoint</c>；
    /// <c>BringToFront()</c> 会把控件挪到索引 0）。因此在 WinForms 侧必须写
    /// <c>SetChildIndex(child, Count - 1 - coreIndex)</c>，直接照抄索引会把层次整个倒过来
    /// （2026-09-15 实机踩到：Grid 同一格里后加的小控件被先加的大控件盖住、完全看不见）。
    /// 新接一个平台时，先实测"原生索引 0 是最上层还是最下层"再决定要不要翻转。
    /// </para>
    /// </summary>
    public const string Insert = "Insert";

    /// <summary>
    /// 从容器移除子视图。args 为 <see cref="LayoutChildChange"/>。
    ///
    /// <para>
    /// <b>平台侧同样需要消费 <see cref="LayoutChildChange.Index"/> 来定位</b>：
    /// 它是"被移除者在 Core 列表中的原始位置"，用于在原生容器里找到同一个子元素。
    /// 按视图对象移除（而不是按索引）能够正确工作，所以本键的 index 属于辅助信息；
    /// 但<b>一旦平台侧开始消费 Insert 的 index，Remove 就也必须保持两侧索引一致</b> ——
    /// 否则移除后 Core 的索引重排了、平台侧没有，后续 Insert 的 index 会错位。
    /// </para>
    /// </summary>
    public const string Remove = "Remove";

    /// <summary>清空容器所有子视图。args 为 null。</summary>
    public const string Clear = "Clear";

    /// <summary>把布局结果落到平台原生视图上（位置 + 尺寸）。args 为 <see cref="Rect"/>。</summary>
    public const string SetFrame = "SetFrame";
}
