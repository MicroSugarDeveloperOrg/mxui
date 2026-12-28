namespace MicroSugar.Mxui.DrawControls;

/// <summary>A routed drawing keyboard event retaining the platform-facing key arguments.</summary>
public sealed class DrawingRoutedKeyEventArgs : DrawingRoutedEventArgs
{
    public DrawingRoutedKeyEventArgs(KeyEventArgs key)
    {
        Key = key ?? throw new ArgumentNullException(nameof(key));
        Handled = key.Handled;
    }

    public KeyEventArgs Key { get; }
}
