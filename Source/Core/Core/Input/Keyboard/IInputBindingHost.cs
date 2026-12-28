namespace MicroSugar.Mxui.Input;

/// <summary>A local, nonvisual command scope shared by native and drawing views.</summary>
public interface IInputBindingHost
{
    InputBindingCollection InputBindings { get; }
    /// <summary>Invoked after focused input handlers, never as a global keyboard hook.</summary>
    bool TryInvokeInputBinding(KeyEventArgs args);
}
