namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene : IDrawingAnnouncementSource
{
    public event EventHandler<DrawingAnnouncementEventArgs>? AnnouncementRequested;
    /// <summary>Request a polite announcement without changing keyboard focus.</summary>
    public bool Announce(IDrawingElement source, string text)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (string.IsNullOrWhiteSpace(text) || text.Length > 2048 || !IsPresentationLoaded || Window is not null && !IsWindowActive || !DrawingSemanticTree.Contains(this, source)) return false;
        AnnouncementRequested?.Invoke(this, new(source, text)); return true;
    }
}
