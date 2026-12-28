namespace MicroSugar.Mxui.Input;

/// <summary>拖拽操作希望呈现的效果。与各平台的原生效果枚举一一对应
///（OLE <c>DROPEFFECT_*</c> / GDK <c>Gdk.DragAction</c> / HTML5 <c>dataTransfer.dropEffect</c>）。</summary>
[Flags]
public enum DragEffect
{
    /// <summary>不接受本次拖拽（目标未命中、或消费方拒绝）。</summary>
    None,

    /// <summary>复制：源保留，目标获得副本。</summary>
    Copy,

    /// <summary>移动：源删除，目标获得。</summary>
    Move,

    /// <summary>链接：建立引用（源与目标都不转移数据）。</summary>
    Link = 4,
}
