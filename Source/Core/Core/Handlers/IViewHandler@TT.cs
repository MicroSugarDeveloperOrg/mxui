namespace MicroSugar.Mxui;

public interface IViewHandler<TVirtualView, TPlatformView> : IViewHandler 
    where TVirtualView : IVirtualView 
    where TPlatformView : IPlatformView
{
    new TVirtualView VirtualView { get; }
    new TPlatformView PlatformView { get; }
}
