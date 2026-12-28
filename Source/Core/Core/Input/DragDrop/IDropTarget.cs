namespace MicroSugar.Mxui.Input;

/// <summary>
/// 「本视图可作为拖放目标」的 opt-in 契约。四个事件<b>不冒泡</b>：
/// 引擎命中谁就只派发给谁 —— 拖放惯例（WPF/HTML5 同此），消费方要做整块区域就把它做成一个目标。
///
/// <para>
/// <b>目标解析规则</b>：引擎从命中视图起沿 <c>Parent</c> 链向上找<b>最近的一个</b>
/// <see cref="AllowDrop"/> 为 <c>true</c> 的本接口实现者，事件只派发给它（祖先不再收到）。
/// </para>
///
/// <para>
/// <b>生命周期</b>：目标变化时 <see cref="DragEnter"/> / <see cref="DragLeave"/>（只发一次），
/// 悬停期间 <see cref="DragOver"/>（每次移动）；<b>在目标上松手</b> ⇒ <see cref="Drop"/>。
/// 悬停在目标之外松手 = 拖拽取消（不发 Drop，也不发 Leave —— 指针从没离开过就没有"离开"可报；
/// 会话直接结束，这与 WPF 一致）。
/// </para>
///
/// <para>
/// 实现者通常直接用 <c>DragDrop.EnableDrop(view)</c> 拿控制器（它实现本接口），
/// 不必手写。参数可空容错与 <see cref="IPointerTarget.OnPointerPressed"/> 同形。
/// </para>
/// </summary>
public interface IDropTarget
{
    /// <summary>是否接受拖放。引擎只把 <see cref="AllowDrop"/> 为 <c>true</c> 的实现者当目标。
    /// XAML 化后即 <c>AllowDrop</c> 附加属性的同名映射。</summary>
    bool AllowDrop { get; set; }

    /// <summary>拖拽进入本视图（每次会话每目标至多一次）。</summary>
    event EventHandler<DragEventArgs>? DragEnter;

    /// <summary>拖拽悬停本视图（指针移动即触发，坐标实时）。</summary>
    event EventHandler<DragEventArgs>? DragOver;

    /// <summary>拖拽离开本视图（进入别的目标或会话结束经由此路径离开时）。</summary>
    event EventHandler<DragEventArgs>? DragLeave;

    /// <summary>在本视图上松手投放。</summary>
    event EventHandler<DragEventArgs>? Drop;

    /// <summary>平台 / 引擎在拖拽进入时调用。语义同 <see cref="IPointerTarget.OnPointerPressed"/>。</summary>
    void OnDragEnter(DragEventArgs? e = null);

    /// <summary>平台 / 引擎在拖拽悬停时调用。</summary>
    void OnDragOver(DragEventArgs? e = null);

    /// <summary>平台 / 引擎在拖拽离开时调用。</summary>
    void OnDragLeave(DragEventArgs? e = null);

    /// <summary>平台 / 引擎在投放时调用。</summary>
    void OnDrop(DragEventArgs? e = null);
}
