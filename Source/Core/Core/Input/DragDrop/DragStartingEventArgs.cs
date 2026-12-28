namespace MicroSugar.Mxui.Input;

/// <summary>
/// <see cref="IDragSource.DragStarting"/> 的事件参数：应用在这里<b>填充 <see cref="Data"/></b>，
/// 填完即起拖。数据是<b>在起拖时刻一次性提供</b>的（声明式）—— 这不是风格偏好，而是跨平台的结构约束：
/// HTML5 DnD 由浏览器原生发起、数据在 <c>dragstart</c> 里供出；iOS 是附加交互、Android 是系统调用。
/// WPF 式"命令式 <c>DoDragDrop(data)</c>"在 Web/移动结构性做不出来，所以框架从第一天就不提供它。
/// </summary>
public sealed class DragStartingEventArgs : EventArgs
{
    /// <summary>要拖拽的数据。应用在处理器里填 <see cref="DragData.Text"/> / <see cref="DragData.Payload"/>；
    /// 留空（<see cref="DragData.IsEmpty"/>）时引擎放弃本次起拖。</summary>
    public DragData Data { get; } = new();

    /// <summary>置 <c>true</c> 取消本次拖拽：引擎当作没有发生（指针恢复普通移动，
    /// <see cref="PointerView.PointerReleased"/> 照常到达，点击类手势不受影响）。</summary>
    public bool Cancel { get; set; }
}
