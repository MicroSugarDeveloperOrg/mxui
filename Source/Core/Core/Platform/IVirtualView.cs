namespace MicroSugar.Mxui;

public interface IVirtualView
{
    IViewHandler? Handler { get; set; }
    IVirtualView? Parent { get; set; }
}
