namespace MicroSugar.Mxui;

/// <summary>
/// 子视图增删事件的参数。
///
/// 用同一个类型承载 Add / Insert / Remove 三种命令：平台侧只关心"哪个视图、在第几位"，
/// 分开定义三个类只会增加分支判断却带不来信息量。
/// </summary>
public sealed class LayoutChildChange
{
    public LayoutChildChange(IVirtualView child, int index)
    {
        Child = child;
        Index = index;
    }

    public IVirtualView Child { get; }

    /// <summary>
    /// 变更发生的位置。<c>-1</c> 表示"追加到末尾"（平台侧取容器现有数量即可）。
    ///
    /// <para>
    /// <b>平台侧必须消费这个值</b>，不能一律追加到末尾 —— 子视图的排列顺序同时就是
    /// 绘制层次，忽略它会让"Core 里排第一"与"屏幕上画在最上面"互相矛盾。
    /// 详见 <see cref="LayoutCommands.Insert"/> 的契约说明。
    /// </para>
    /// </summary>
    public int Index { get; }
}
