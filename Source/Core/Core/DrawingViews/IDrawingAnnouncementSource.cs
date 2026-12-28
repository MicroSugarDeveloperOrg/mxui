namespace MicroSugar.Mxui.DrawControls;

/// <summary>A polite screen-reader request; submission is not evidence that speech occurred.</summary>
public sealed class DrawingAnnouncementEventArgs(IDrawingElement source, string text) : EventArgs
{
    public IDrawingElement Source { get; } = source ?? throw new ArgumentNullException(nameof(source));
    public string Text { get; } = text is { Length: > 0 and <= 2048 } ? text : throw new ArgumentException(nameof(text));
}
public interface IDrawingAnnouncementSource
{
    event EventHandler<DrawingAnnouncementEventArgs>? AnnouncementRequested;
}
