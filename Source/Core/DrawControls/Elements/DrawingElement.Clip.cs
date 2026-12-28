using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    private (Size Size, CornerRadius Corners)? _roundedClipKey;
    private DrawingPathGeometrySnapshot? _roundedClip;
    private bool _hasClip;
    public static readonly BindableProperty<DrawingElement, DrawingGeometry?> ClipProperty =
        BindableProperty<DrawingElement, DrawingGeometry?>.Create(nameof(Clip), null,
            propertyChanged: static (element, _, value) => element._hasClip = value is not null,
            options: BindablePropertyOptions.AffectsRender);
    public DrawingGeometry? Clip { get => _hasClip ? GetValue(ClipProperty) : null; set => SetValue(ClipProperty, value); }
    IDrawingGeometry? IDrawingGeometryClip.Clip
    { get => Clip; set => Clip = value is null ? null : DrawingGeometry.Freeze(value); }
    private DrawingGeometry? _clipSource;
    private DrawingPathGeometrySnapshot? _clipSnapshot;
    public bool ContainsClipPoint(Point localPoint)
    {
        if (IsDisposed || double.IsNaN(localPoint.X) || double.IsInfinity(localPoint.X) ||
            double.IsNaN(localPoint.Y) || double.IsInfinity(localPoint.Y)) return false;
        if (ClipToBounds && (LayoutRect.Width <= 0 || LayoutRect.Height <= 0)) return false;
        if (ClipToBounds && !CornerRadius.IsZero)
        {
            var key = (new Size(LayoutRect.Width, LayoutRect.Height), CornerRadius);
            if (_roundedClipKey != key)
            {
                _roundedClip = DrawingRoundedRectangle.GetPath(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), CornerRadius).CreateGeometrySnapshot();
                _roundedClipKey = key;
            }
            if (!_roundedClip!.FillContains(localPoint)) return false;
        }
        var clip = Clip;
        if (clip is null) return true;
        if (clip.Bounds is not Rect bounds || bounds.IsEmpty || localPoint.X < bounds.Left ||
            localPoint.X > bounds.Right || localPoint.Y < bounds.Top || localPoint.Y > bounds.Bottom) return false;
        if (!ReferenceEquals(clip, _clipSource)) { _clipSource = clip; _clipSnapshot = null; }
        _clipSnapshot ??= clip.Path.CreateGeometrySnapshot();
        return _clipSnapshot.FillContains(localPoint, clip.FillRule);
    }
    private void ReleaseClipSnapshot() { _clipSource = null; _clipSnapshot = null; _roundedClipKey = null; _roundedClip = null; }
}
