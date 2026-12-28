namespace MicroSugar.Mxui;

public interface IPropertyMapper
{
    Action<IViewHandler, IVirtualView>? GetProperty(string key);
    IEnumerable<string> GetKeys();
    void UpdateProperties(IViewHandler viewHandler, IVirtualView virtualView);
    void UpdateProperty(IViewHandler viewHandler, IVirtualView virtualView, string property);
}
