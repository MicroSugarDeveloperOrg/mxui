using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

// These tests explicitly exercise Ctrl+Y and Shift+Delete/Insert, which are Standard bindings.
internal sealed class StandardKeyboardScope : IDisposable
{
    private readonly KeyboardConvention _previous = KeyboardConventions.Current;

    internal StandardKeyboardScope() => KeyboardConventions.Current = KeyboardConvention.Standard;

    public void Dispose() => KeyboardConventions.Current = _previous;
}
