namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable spatial parameters shared by client Brush declarations and compiled CSS.
/// These describe paint coordinates, not control layout. Defaults require no application configuration.</summary>
public sealed class DrawingBrushOptions : IEquatable<DrawingBrushOptions>
{
    public static DrawingBrushOptions Default { get; } = new();
    public DrawingBrushList<DrawingBrushPosition> Position { get; }
    public DrawingBrushList<DrawingBrushSize> Size { get; }
    public DrawingBrushList<DrawingBrushRepeat> Repeat { get; }
    public DrawingBrushList<DrawingBrushBox> Origin { get; }
    public DrawingBrushList<DrawingBrushBox> Clip { get; }
    public DrawingBrushOptions(DrawingBrushList<DrawingBrushPosition>? position = null,
        DrawingBrushList<DrawingBrushSize>? size = null, DrawingBrushList<DrawingBrushRepeat>? repeat = null,
        DrawingBrushList<DrawingBrushBox>? origin = null, DrawingBrushList<DrawingBrushBox>? clip = null)
    {
        Position = position ?? new(new DrawingBrushPosition(default,default)); Size = size ?? new(new DrawingBrushSize(null,null));
        Repeat = repeat ?? new(new DrawingBrushRepeat(DrawingBrushRepeatMode.Repeat,DrawingBrushRepeatMode.Repeat));
        Origin = origin ?? new(DrawingBrushBox.BorderBox); Clip = clip ?? new(DrawingBrushBox.BorderBox);
        if (Origin.Concat(Clip).Any(box => box is not (DrawingBrushBox.BorderBox or DrawingBrushBox.PaddingBox or DrawingBrushBox.ContentBox)) ||
            Position.Any(p => !DrawingLength.IsFinite(p.X) || !DrawingLength.IsFinite(p.Y)) ||
            Size.Any(s => s.Width is { } w && !DrawingLength.IsFinite(w) || s.Height is { } h && !DrawingLength.IsFinite(h) || s.Mode is < DrawingBrushSizeMode.Explicit or > DrawingBrushSizeMode.Contain) ||
            Repeat.Any(r => r.X is < DrawingBrushRepeatMode.Repeat or > DrawingBrushRepeatMode.Round || r.Y is < DrawingBrushRepeatMode.Repeat or > DrawingBrushRepeatMode.Round))
            throw new ArgumentException("Invalid brush geometry.");
    }
    public bool Equals(DrawingBrushOptions? other) => ReferenceEquals(this,other) || other is not null && Position.Equals(other.Position) &&
        Size.Equals(other.Size) && Repeat.Equals(other.Repeat) && Origin.Equals(other.Origin) && Clip.Equals(other.Clip);
    public override bool Equals(object? other) => other is DrawingBrushOptions value && Equals(value);
    public override int GetHashCode() => Position.GetHashCode() ^ Size.GetHashCode() ^ Repeat.GetHashCode() ^ Origin.GetHashCode() ^ Clip.GetHashCode();
}
