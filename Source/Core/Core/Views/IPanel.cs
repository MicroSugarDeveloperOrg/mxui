namespace MicroSugar.Mxui;

public interface IPanel : IView, IVirtualView
{
    /// <summary>
    /// 子视图集合。
    ///
    /// 增删会同步维护 <see cref="IVirtualView.Parent"/>，并通过 Handler 的
    /// <see cref="LayoutCommands.Add"/> / <see cref="LayoutCommands.Remove"/> 通知平台容器，
    /// 所以不需要（也不应该）在集合之外再手动同步一次。
    /// </summary>
    IList<IVirtualView> Children { get; }
}
