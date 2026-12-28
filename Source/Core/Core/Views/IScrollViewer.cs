using System;

namespace MicroSugar.Mxui;

/// <summary>
/// 「滚动容器」的意图声明：一个<b>视口固定、内容可以比视口大</b>的容器。
///
/// <para>
/// <b>本接口只放「八个平台都成立」的交叉属性</b>（2026-09-16 逐个读绑定 / 探针取证后提炼）。
/// 平台特有的手感属性（iOS 的 <c>Bounces</c> / <c>PagingEnabled</c>、macOS 的
/// <c>*ScrollElasticity</c>、Android 的 <c>OverScrollMode</c>、GTK 的 <c>KineticScrolling</c>、
/// WinUI 的缩放系列）<b>一律不放</b> —— 放进来的代价是七个平台为它写降级代码，
/// 而这些差异本来就是"用原生滚动"的定义性特征。
/// </para>
///
/// <para>
/// <b>三个尺寸概念的分工</b>（这是滚动容器唯一需要额外说清的事）：
/// <list type="bullet">
/// <item><b>Viewport（视口）</b> —— 滚动容器自己的可见大小，由布局决定，<b>钳在父容器给的约束内</b>。
/// 与本框架其它容器上报的 <see cref="IView.DesiredSize"/> 是同一件事。
/// <b>两个读数</b>：<see cref="ViewportWidth"/> 是布局槽位；
/// <see cref="EffectiveViewportWidth"/> 是<b>平台实测</b>的有效可视区（占位式滚动条会抢走一块，
/// 见那条注释）—— 裁决可滚量与偏移钳制时以**后者**为准。</item>
/// <item><b>Extent（内容）</b> —— 里面所有子视图撑开后的完整大小，<b>不受视口约束</b>。
/// 这是本接口唯一打破既有约定的地方：框架的其它容器一律"只能收缩、不能超出"
/// （<c>Panel</c> / <c>StackPanel</c> 里都写着 <c>if (w &gt; constraint.Width) w = constraint.Width;</c>）。</item>
/// <item><b>Offset（偏移）</b> —— 视口在内容里的位置。合法区间是
/// <c>[0, Extent − Viewport]</c>，<b>两个方向各自独立</b>。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>偏移是双向的，也是本控件唯一一处需要防重入的地方</b>：
/// 用户滚动时平台产生新偏移，经 <see cref="OnScrollOffsetChanged"/> 回灌给 Core；
/// 程序化滚动时 Core 经 <see cref="ScrollTo"/> 下发给平台。
/// 两条路若互相触发就会形成 <c>Core → 平台 → Core</c> 的死循环 ——
/// 闸门由实现方承担（见 <c>ScrollViewer</c> 的 <c>_applyingFromPlatform</c>），
/// 平台桥<b>不需要</b>自己判重，只要"收到就报、让设就设"。
/// </para>
/// </summary>
public interface IScrollViewer : IPanel
{
    /// <summary>
    /// 视口在内容里的横向位置。合法区间 <c>[0, ExtentWidth − ViewportWidth]</c>，单位逻辑像素。
    ///
    /// <para>
    /// <b>平台桥的职责</b>：读 = 上报自己的当前偏移；写 = 把自己滚过去。
    /// 各平台的单位与符号不同（WinForms 的 <c>AutoScrollPosition</c> 是<b>设备像素且为负</b>、
    /// Android 的 <c>ScrollX</c>/<c>ScrollY</c> 是物理像素要过 <c>Dpi</c>、
    /// WinUI 的 <c>HorizontalOffset</c> <b>只读</b>、写必须走 <c>ChangeView</c>），
    /// 换算一律由桥负责，Core 只认逻辑像素。
    /// </para>
    /// </summary>
    double HorizontalOffset { get; set; }

    /// <inheritdoc cref="HorizontalOffset" />
    double VerticalOffset { get; set; }

    /// <summary>
    /// 内容的完整宽度（<b>不受视口约束</b>）。只读 —— 由 Core 在测量时算出，平台读它去设原生内容尺寸。
    ///
    /// <para>
    /// 这是"内容尺寸"这条新通道的 Core 侧出口（GTK 侧实测：桥把内层宿主尺寸设成这个值，
    /// <c>ScrolledWindow</c> 的 <c>upper</c> 就自然等于它）。
    /// </para>
    /// </summary>
    double ExtentWidth { get; }

    /// <inheritdoc cref="ExtentWidth" />
    double ExtentHeight { get; }

    /// <summary>
    /// 视口的宽度。只读 —— 由布局决定。
    ///
    /// <para>
    /// ⚠️ <b>滚动条会吃掉视口</b>（2026-09-16 Wasm 实测：容器 200×100、内容 500×1000 时
    /// <c>clientWidth</c>/<c>clientHeight</c> 是 <b>185 / 85</b>，各少 15px 的经典滚动条宽度）。
    /// 本属性是<b>布局算出来的槽位</b>；平台实际可视区小于它时，见
    /// <see cref="EffectiveViewportWidth"/>。
    /// </para>
    /// </summary>
    double ViewportWidth { get; }

    /// <inheritdoc cref="ViewportWidth" />
    double ViewportHeight { get; }

    /// <summary>
    /// <b>平台实测的有效视口</b>（宽 / 高）。平台没报过时为 <c>0</c>。
    ///
    /// <para>
    /// 与 <see cref="ViewportWidth"/> 的差别只有一处、但方向很要紧：<b>占位式（经典）滚动条
    /// 是从可视区里抢空间的</b> —— WinForms 的 <c>AutoScroll</c> 与浏览器的 <c>overflow:auto</c>
    /// 都属于这一类。于是"内容只比视口矮一点点"的页面会出现：
    /// <b>横向条一出现 ⇒ 吃掉纵向 17px ⇒ 纵向条也跟着出现</b>，
    /// 而 Core 按槽位算出来的"纵向可滚量"仍然是 <c>0</c> —— 数字与画面矛盾
    /// （2026-10-01 用户在 WinForms 上实测报障）。
    /// </para>
    ///
    /// <para>
    /// 浮层滚动条（GTK4 / WinUI / Android / iOS / macOS 默认如此）不抢空间 ⇒ 视口恒等于槽位。
    /// ★ <b>GTK3 也归这一类</b>：它的 <c>ScrolledWindow</c> 默认开 <c>overlay-scrolling</c>，
    /// 实测"Viewport 分配尺寸"与布局槽位逐位相同（452×496 对 452×496）⇒ 报了也没有信息量，
    /// 该桥因此<b>不上报</b>。
    /// </para>
    /// </summary>
    double EffectiveViewportWidth { get; }

    /// <inheritdoc cref="EffectiveViewportWidth" />
    double EffectiveViewportHeight { get; }

    /// <summary>横向滚动条策略。默认 <see cref="ScrollBarVisibility.Auto"/>。</summary>
    ScrollBarVisibility HorizontalScrollBarVisibility { get; set; }

    /// <summary>纵向滚动条策略。默认 <see cref="ScrollBarVisibility.Auto"/>。</summary>
    ScrollBarVisibility VerticalScrollBarVisibility { get; set; }

    /// <summary>
    /// 偏移变化后触发（用户滚动、程序化滚动都会触发）。
    ///
    /// <para>
    /// <b>刻意不带参数</b>：偏移已经在 <see cref="HorizontalOffset"/> /
    /// <see cref="VerticalOffset"/> 上，订阅方直接读即可 —— 与
    /// <see cref="IView.SizeChanged"/> 同一个形状（"我变了"，细节自己来看）。
    /// </para>
    /// </summary>
    event EventHandler? ScrollOffsetChanged;

    /// <summary>
    /// 平台桥在原生滚动事件里调用：把"用户滚到哪了"上报给虚拟视图。
    ///
    /// <para>
    /// <b>带参而非无参</b>：与 <see cref="IButton.OnClick"/> 不同，偏移是<b>平台产生的值</b>，
    /// Core 事先不知道 —— 形状与 <see cref="IWindow.Closing"/> 一致（"事件参数 + 带参的 On* 方法"）。
    /// </para>
    ///
    /// <para>
    /// <b>平台会自己 clamp，报上来的就是最终值</b>（Wasm 实测：设 99999 拿到 915）：
    /// 实现方必须<b>原样接受</b>，不要再夹一次 —— 否则内容变小 / 视口变大之后，
    /// 平台把偏移夹到小区间、Core 却还留着旧值，两侧模型就此分叉。
    /// </para>
    ///
    /// <para>
    /// <b>本调用不会倒流回平台</b>：实现方内部有闸门（见类型注释），
    /// 所以桥可以放心"每收到一次原生事件就报一次"，不必自己判"是不是我刚设下去的"。
    /// </para>
    /// </summary>
    void OnScrollOffsetChanged(double horizontalOffset, double verticalOffset);

    /// <summary>
    /// 平台桥在<b>原生视口尺寸变化</b>时调用：把"用户实际看得到的可视区"报给虚拟视图。
    ///
    /// <para>
    /// 触发时机是**占位滚动条的出现/消失**（经典滚动条一出现，可视区就少一条边宽）
    /// 与窗口缩放。形状与 <see cref="OnScrollOffsetChanged"/> 同族：<b>带参而非无参</b>
    /// （值是平台产生的，Core 事先算不出），实现方<b>原样接受</b>，不夹第二次。
    /// </para>
    ///
    /// <para>
    /// <b>与布局无关</b>：本调用<b>不触发重新测量</b>（内容尺寸与视口无关是滚动容器的题中之意），
    /// 只更新可滚量与偏移钳制用的那个视口 —— 见 <see cref="EffectiveViewportWidth"/>。
    /// 于是"横向条一出现就多出一条纵向条"那种级联，在 Core 侧的数字上也对得上了。
    /// </para>
    ///
    /// <para>
    /// 传 <c>0</c> 或非法值（NaN / 负数）表示"撤下报告"，退回按布局槽位算 ——
    /// 平台重新量出来之后再报一次即可。
    /// </para>
    /// </summary>
    void OnViewportChanged(double width, double height);

    /// <summary>
    /// 程序化滚动到指定位置（立即跳过去，不做平滑动画 —— 平滑与平台自身的动画会打架，本轮不做）。
    ///
    /// <para>
    /// 超出范围的输入由实现方夹到 <c>[0, Extent − Viewport]</c>。
    /// <see cref="ScrollBarVisibility.Disabled"/> 时本方法<b>不生效</b>。
    /// </para>
    /// </summary>
    void ScrollTo(double horizontalOffset, double verticalOffset);

    /// <summary>
    /// 使用内容坐标（逻辑单位）以最小偏移显示指定区域。已完整可见时保持当前位置；
    /// 区域大于视口并覆盖视口时也不移动。Disabled 的方向不滚动。
    /// </summary>
    void BringIntoView(Rect contentBounds);
}
