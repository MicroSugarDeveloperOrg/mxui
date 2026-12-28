using Command = System.Action<MicroSugar.Mxui.IViewHandler, MicroSugar.Mxui.IVirtualView, object?>;

namespace MicroSugar.Mxui;

public interface ICommandMapper
{
    Command? GetCommand(string key);

    bool Invoke(IViewHandler viewHandler, IVirtualView? virtualView, string property, object? args);
}
