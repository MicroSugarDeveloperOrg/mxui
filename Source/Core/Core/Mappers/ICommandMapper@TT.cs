namespace MicroSugar.Mxui;

public interface ICommandMapper<out TVirtualView, out TViewHandler> : ICommandMapper
    where TVirtualView : IVirtualView
    where TViewHandler : IViewHandler
{
    void Add(string key, Action<TViewHandler, TVirtualView> action);

    void Add(string key, Action<TViewHandler, TVirtualView, object?> action);
}
