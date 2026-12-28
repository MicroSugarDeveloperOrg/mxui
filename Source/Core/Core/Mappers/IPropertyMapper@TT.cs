namespace MicroSugar.Mxui;

public interface IPropertyMapper<out TVirtualView, out TViewHandler> : IPropertyMapper 
    where TVirtualView : IVirtualView
    where TViewHandler : IViewHandler 
{
    void Add(string key, Action<TViewHandler, TVirtualView> action);
}
