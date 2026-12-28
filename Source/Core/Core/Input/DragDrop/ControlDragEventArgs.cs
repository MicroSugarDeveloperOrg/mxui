namespace MicroSugar.Mxui.Input;

/// <summary>Control dragging uses parent-local logical coordinates, not data-transfer drag/drop.</summary>
public sealed class DragStartedEventArgs(double horizontalOffset, double verticalOffset) : EventArgs
{
    public double HorizontalOffset { get; } = horizontalOffset;
    public double VerticalOffset { get; } = verticalOffset;
}
public sealed class DragDeltaEventArgs(double horizontalChange, double verticalChange) : EventArgs
{
    public double HorizontalChange { get; } = horizontalChange;
    public double VerticalChange { get; } = verticalChange;
}
public sealed class DragCompletedEventArgs(double horizontalChange, double verticalChange, bool canceled) : EventArgs
{
    public double HorizontalChange { get; } = horizontalChange;
    public double VerticalChange { get; } = verticalChange;
    public bool Canceled { get; } = canceled;
}
