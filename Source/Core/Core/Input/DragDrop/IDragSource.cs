namespace MicroSugar.Mxui.Input;

/// <summary>
/// 「本视图可作为拖拽源」的 opt-in 契约。订阅 <see cref="DragStarting"/> 即完成 opt-in
///（订阅即声明，不设 <c>CanDrag</c> 属性 —— 少一个可忘的开关）。
///
/// <para>
/// <b>还需要一行接线</b>：本接口只声明意图；指针合成（按下 → 超阈值 → 触发起拖）由
/// <c>DragDrop.EnableDragDropSource(view)</c> 接通（netstandard2.0 没有默认接口成员，
/// 没法在接口里自动订阅视图自身的指针事件 —— 这是 Core TFM 的结构性限制，不是设计疏忽）。
/// </para>
///
/// <para>
/// <b>起拖语义</b>：按下后移动超过引擎阈值（Core 常量，4 DIP）⇒ 触发一次本事件；
/// 应用填 <see cref="DragStartingEventArgs.Data"/>（留空 = 放弃）或置
/// <see cref="DragStartingEventArgs.Cancel"/>。拖拽进行中，后续 <see cref="PointerView.PointerMoved"/>
/// 仍会到达本视图（原生捕获语义），但目标视图的 Enter/Over/Drop 由引擎派发；
/// <b>本视图的点击类手势不受影响</b>（未超阈值即松手 = 普通点击）。
/// </para>
///
/// <para>
/// <b>事件 + 路由点成对</b>（与 <see cref="IPointerTarget"/> 同形）：引擎从合成器一侧调用
/// <see cref="OnDragStarting"/>，实现者在其中 Raise 自己的事件。常用路径不必手写本接口 ——
/// <c>EnableDragDropSource</c> 返回的控制器已经实现它。
/// </para>
/// </summary>
public interface IDragSource
{
    /// <summary>拖拽即将开始：超过阈值时触发一次。填 <see cref="DragStartingEventArgs.Data"/>
    /// 或置 <see cref="DragStartingEventArgs.Cancel"/>。</summary>
    event EventHandler<DragStartingEventArgs>? DragStarting;

    /// <summary>拖拽引擎在超过阈值时调用。实现者在此 Raise <see cref="DragStarting"/>
    ///（与 <see cref="IPointerTarget.OnPointerPressed"/> 同一姿势；参数可空容错，<b>绝不抛</b>）。</summary>
    void OnDragStarting(DragStartingEventArgs? e = null);
}
