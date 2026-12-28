using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 命中测试接口：<b>宿主表面</b>回答"这个坐标落在哪个控件上"的入口契约。
///
/// <para>
/// <b>为什么需要它</b>：当前架构中每个控件映射一个原生视图，平台替你做命中测试
/// —— 原生视图收到事件后桥直接转发给 <see cref="IPointerTarget"/>。
/// 而"一个原生表面承载多个逻辑控件"的形态（自绘画布）里，平台只报
/// "指针在画布 (x, y)"，框架必须自己走视觉树、按 z-order 找到最顶层命中控件。
/// </para>
///
/// <para>
/// <b>算法只有一个家</b>：本接口<b>只是入口契约</b>，不含算法 ——
/// 全部遍历逻辑在 <see cref="PointerHitTest"/> 里，实现退化成一行委托。
/// 之所以要分成两半：
/// <list type="bullet">
/// <item><b>接口这一半是给桥看的</b>：桥持有的是 <see cref="IVirtualView"/>，
/// 用 <c>view is IHitTest hit</c> 判定能力后调 <c>hit.HitTest(x, y)</c>，
/// 与 <see cref="ICursorSetter"/> / <see cref="IClipBoundsSetter"/> 同一族的写法。</item>
/// <item><b>静态类那一半是给调用方和测试看的</b>：纯函数式的
/// <c>PointerHitTest.HitTest(view, x, y)</c> 不依赖任何实例状态，
/// 契约测试可以直接喂坐标进来，也不必先造一个 handler。</item>
/// </list>
/// 所以<b>不要</b>把遍历逻辑搬进本接口的实现里 —— 那会立刻出现两份会漂移的算法。
/// </para>
///
/// <para>
/// <b>实现落在 <see cref="View"/> 上，且是显式实现</b>：所有真实视图
/// （<c>Window</c> / <c>Panel</c> 一族 / <c>Button</c> …）都继承 <see cref="View"/>，
/// 于是全都满足本接口，不需要各自写一遍。
/// 用显式实现（而不是普通公开方法）是为了避开一个真实陷阱：本接口的成员名
/// <c>HitTest</c> 与 <see cref="PointerHitTest"/> 上的扩展方法<b>同名</b>，
/// 若 <see cref="View"/> 再公开一个 <c>HitTest</c> 实例方法，那么
/// <c>view.HitTest(x, y)</c> 的解析结果会随 <c>view</c> 的<b>静态类型</b>而变
///（<c>View</c> → 实例方法、<c>IVirtualView</c> → 扩展方法）—— 同一次调用两种解释，
/// 是那种"看起来能跑、出问题时完全无从下手"的分裂。显式实现让
/// <c>view.HitTest(...)</c> 永远落在扩展方法上，而桥的
/// <c>is IHitTest</c> 判定照常成立。
/// </para>
///
/// <para>
/// <b>与 Pointer 模型的关系</b>：命中测试是<b>路由层</b>的职责，不影响
/// <see cref="IPointerTarget"/> / <see cref="PointerEventArgs"/> /
/// <see cref="PointerCaptureService"/> 的契约。两条路径最终都汇聚到
/// <c>IPointerTarget.OnPointerXxx</c> —— 变的只是"谁做命中测试"：
/// </para>
/// <list type="bullet">
/// <item>原生视图控件：平台命中测试 → 桥 → Owner.OnPointerXxx()</item>
/// <item>自绘控件：平台事件 → 宿主桥 → IHitTest.HitTest → target.OnPointerXxx()</item>
/// </list>
///
/// <para>
/// <b>Hover 合成</b>：自绘模式下平台只报"指针进了画布"，框架必须自己合成
/// <see cref="IPointerTarget.PointerEntered"/> / <see cref="IPointerTarget.PointerExited"/>：
/// 每次 Moved 时对比命中结果与上次是否变化，变化则对旧目标 Exited、新目标 Entered。
/// 此合成逻辑放在自绘宿主桥，不放在 Core —— 与"Core 只透传"一致。
/// <b>本接口不负责这件事</b>：它只回答"此刻是谁"。
/// </para>
///
/// <para>
/// <b>坐标系</b>：<c>x</c> / <c>y</c> 是宿主表面的
/// 逻辑坐标（DIP，左上原点、Y 向下），与 <c>PointerEventArgs.X</c> /
/// <c>PointerEventArgs.Y</c> 同空间。命中测试内部负责将表面坐标转换为各子控件的本地坐标。
/// </para>
///
/// <para>
/// <b>调用方要保证的一件事</b>：点在表面内。本接口<b>不</b>检查这一点 ——
/// 表面的 <see cref="IView.LayoutRect"/> 是相对它父容器的，与它自己的本地坐标
/// 差一个原点，拿来比是错的。平台报来的坐标本来就是表面内的，所以这不是额外负担。
/// </para>
///
/// <para>
/// <b>能力边界（与 <see cref="PointerHitTest"/> 一致，不在这里重复算法）</b>：
/// 结果是<b>几何答案</b>，不是"平台会把事件路由给谁" ——
/// 不建模 <see cref="IView.ClipToBounds"/>、可见性、<see cref="IWindow.IsInputTransparent"/>、
/// <see cref="IWindow.Shape"/>、平台命中区域、<c>IsEnabled</c>、以及
/// <see cref="PointerCaptureService"/> 的捕获覆盖；
/// <see cref="IPopup"/> 不在视觉树里，永远遍历不到。
/// </para>
/// </summary>
public interface IHitTest
{
    /// <summary>
    /// 在视觉树中找到指定坐标下的最顶层指针目标。
    ///
    /// <para>
    /// 遍历顺序：从顶层 z-order 倒序，对每个实现 <see cref="IPointerTarget"/>
    /// 的子控件检查点是否在其布局矩形内。返回第一个命中；
    /// 子视图全部落空时才轮到自己（<b>容器本身就是指针目标</b>，
    /// 所以点在容器的空白处返回的是容器）；无命中返回 <c>null</c>。
    /// </para>
    ///
    /// <para>
    /// 完整语义、坐标系约定与"刻意不做的事"见 <see cref="PointerHitTest"/> 的类型注释；
    /// 本方法的实现就是一行委托。
    /// </para>
    /// </summary>
    /// <param name="x">宿主表面 X 坐标（DIP，调用方保证点在表面内）。</param>
    /// <param name="y">宿主表面 Y 坐标（DIP，调用方保证点在表面内）。</param>
    /// <returns>最顶层命中的指针目标，无命中为 <c>null</c>。</returns>
    IPointerTarget? HitTest(double x, double y);
}
