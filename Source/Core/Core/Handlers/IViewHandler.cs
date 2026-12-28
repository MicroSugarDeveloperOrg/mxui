namespace MicroSugar.Mxui;

public interface IViewHandler
{
    IVirtualView? VirtualView { get; }
    IPlatformView? PlatformView { get;}


    void SetVirtualView(IVirtualView virtualView);
    void UpdateValue(string property);
    bool Invoke(string command, object? args = null);
    void DisconnectHandler();
}
