namespace MicroSugar.Mxui;

/// <summary>
/// 浮层（<see cref="IPopup"/>）相对锚点的<b>期望</b>放置位置。
///
/// <para>
/// 说"期望"是因为它可能被两件事推翻：
/// <list type="bullet">
/// <item><b>越界翻转</b>：期望位置放不下时（比如下方已经贴到屏幕边缘），
/// 平台会翻到对侧。是否允许由 <see cref="IPopup.FlipOnOverflow"/> 控制。</item>
/// <item><b>平台不支持</b>：有的原生浮层只支持有限的方向
/// （例如 macOS 的 <c>NSPopover</c> 只认四条边、不接受"居中"），
/// 此时桥接层按最接近的方向降级，<b>不抛异常</b>。</item>
/// </list>
/// 所以这个枚举表达的是<b>意图</b>，不是几何保证 —— 需要精确摆位的场景
/// 请用 <see cref="IPopup.HorizontalOffset"/> / <see cref="IPopup.VerticalOffset"/> 微调，
/// 但不要把"它一定出现在那儿"当成前提去设计交互。
/// </para>
///
/// <para>
/// <b>为什么由平台算位置而不是 Core 算</b>：Core 拿不到锚点在屏幕上的矩形
/// （要新增一条"取视图屏幕矩形"的桥接通道才能算），而各平台本来就有自己的
/// 放置与翻转规则（macOS 的箭头吸附、GTK4 的 popover 定位、iOS 的
/// <c>UIPopoverPresentationController</c> 箭头方向）。交给平台既省一条通道，
/// 又天然符合各平台的观感惯例。Core 只负责把意图传过去。
/// </para>
/// </summary>
public enum PopupPlacement
{
    /// <summary>
    /// 锚点<b>下方</b>，起始边与锚点的起始边对齐。下拉菜单 / 组合框的默认行为。
    /// </summary>
    Bottom,

    /// <summary>
    /// 锚点<b>上方</b>，起始边与锚点的起始边对齐。
    /// 空间不足时通常会被翻转到 <see cref="Bottom"/>。
    /// </summary>
    Top,

    /// <summary>
    /// 锚点<b>右侧</b>，顶边与锚点顶边对齐。级联菜单用这个。
    /// </summary>
    Right,

    /// <summary>
    /// 锚点<b>左侧</b>，顶边与锚点顶边对齐。级联菜单往回收时用这个。
    /// </summary>
    Left,

    /// <summary>
    /// 覆盖在锚点<b>之上</b>（起始边与顶边都对齐锚点），把锚点挡住。
    /// 上下文菜单、需要"从锚点里长出来"的效果用这个。
    /// </summary>
    Relative,

    /// <summary>
    /// 以锚点为<b>中心</b>。Tooltip 与居中提示用这个。
    ///
    /// <para>
    /// ⚠️ 这是<b>最可能被平台降级</b>的一档：macOS 的 <c>NSPopover</c> 没有"居中"
    /// 这个概念（它必须吸附到矩形的一条边），遇到本档位会退化为
    /// <see cref="Bottom"/> 或按桥接层的判断选一条边。
    /// </para>
    /// </summary>
    Center,

    /// <summary>
    /// At the pointer position when the popup opens (standard PlacementMode.Pointer). Drawn popups only: the native
    /// Popup control rejects it, and a drawn popup presented in a native surface is placed relative to that point.
    /// </summary>
    Pointer,
}
