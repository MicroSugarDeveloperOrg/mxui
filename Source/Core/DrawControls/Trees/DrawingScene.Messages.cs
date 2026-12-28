namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private DrawingMessageService? _messages;
    public DrawingMessageService Messages => !IsDisposed
        ? _messages ??= new DrawingMessageService(this)
        : throw new ObjectDisposedException(nameof(DrawingScene));
}
