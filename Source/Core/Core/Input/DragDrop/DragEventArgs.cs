namespace MicroSugar.Mxui.Input;

/// <summary>
/// 拖拽命中目标视图的事件参数（<see cref="IDropTarget"/> 的四个事件共用）。
///
/// <para>
/// <see cref="X"/> / <see cref="Y"/> 是<b>目标视图的本地坐标</b>（DIP，左上原点）——
/// 与 <see cref="IPointerTarget"/> 六事件的坐标同一约定，消费方不需要换算。
/// </para>
///
/// <para>
/// <see cref="Effect"/> 是<b>消费方的回答</b>：进入/悬停时声明接受为哪种效果（驱动平台光标/视觉），
/// <c>Drop</c> 之后引擎把最终效果交还给发起侧（v1 仅进程内回传，OS 级受平台能力限制）。
/// 没有任何一级回答时为 <see cref="DragEffect.None"/>。
/// </para>
///
/// <para>
/// 事件从最近的放置目标开始，逐级向上报给每个父级；任何一级把 <see cref="Handled"/> 设为 <c>true</c> 就停。
/// 上报时 <see cref="X"/>、<see cref="Y"/> 换算成当前这一级的本地坐标。
/// </para>
/// </summary>
public sealed class DragEventArgs : EventArgs
{
    /// <summary>会话数据（与起拖时 <see cref="DragStartingEventArgs.Data"/> 是同一份实例）。
    /// 进程内拖拽可读 <see cref="DragData.Payload"/>；OS 级拖入只有 <see cref="DragData.Text"/> 有值。</summary>
    public DragData Data { get; }

    /// <summary>指针位置，目标视图本地坐标 X（DIP）。</summary>
    public double X { get; private set; }

    /// <summary>指针位置，目标视图本地坐标 Y（DIP）。</summary>
    public double Y { get; private set; }

    /// <summary>消费方声明接受的效果。Enter/Over 上设置；引擎不替消费方"乐观"，
    /// 默认 <see cref="DragEffect.None"/>（没回答 = 不接受）。</summary>
    public DragEffect Effect { get; set; } = DragEffect.None;

    /// <summary>Stops the event from reaching the parents.</summary>
    public bool Handled { get; set; }

    /// <summary>The element the drag started from. Null for a drag that comes from another application.</summary>
    public object? Source { get; }

    /// <summary>The modifier keys that are held, by convention Ctrl to copy and Shift to move. None when the platform does not report them.</summary>
    public ModifierKeys Modifiers { get; }

    /// <summary>The effects the source permits. Copy when the platform does not report them.</summary>
    public DragEffect AllowedEffects { get; }

    /// <summary>The pointer position in the coordinates of a view of the same window, in DIP.</summary>
    public Point GetPosition(IView relativeTo)
    {
        if (relativeTo is null) throw new ArgumentNullException(nameof(relativeTo));
        var from = OffsetOf(_at); var to = OffsetOf(relativeTo as IVirtualView);
        return new(X + from.X - to.X, Y + from.Y - to.Y);
    }

    /// <summary>Drawn content has no target at this position, which is not the same as a target that gave no answer.</summary>
    internal bool HasNoTarget { get; set; }
    private View? _at;

    internal DragEventArgs(DragData data, double x, double y, View? at = null, object? source = null,
        ModifierKeys modifiers = ModifierKeys.None, DragEffect allowedEffects = DragEffect.Copy)
    {
        Data = data;
        X = x;
        Y = y;
        _at = at;
        Source = source;
        Modifiers = modifiers;
        AllowedEffects = allowedEffects;
    }

    internal void MoveTo(View view)
    {
        if (_at is not null && !ReferenceEquals(_at, view)) { var point = GetPosition(view); X = point.X; Y = point.Y; }
        _at = view;
    }

    private static Point OffsetOf(IVirtualView? view)
    {
        double x = 0, y = 0;
        for (; view is not null; view = view.Parent)
            if (view is IView node) { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
        return new(x, y);
    }
}
