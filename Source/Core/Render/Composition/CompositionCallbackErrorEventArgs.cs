namespace MicroSugar.Mxui.Rendering.Composition;

public sealed class CompositionCallbackErrorEventArgs(Exception error) : EventArgs
{
    public Exception Error { get; } = error ?? throw new ArgumentNullException(nameof(error));
}
