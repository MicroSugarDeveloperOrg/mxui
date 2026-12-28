using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Color ramps with a white ring thumb; slider geometry and input remain in Core.</summary>
public sealed class AntDesignColorSliderPresenter : DrawingRangePresenter
{
    private static readonly Brush CheckerDark = new SolidColorBrush(Color.FromHtml("#D9D9D9"));
    protected override void OnDraw(IDrawingContext context)
    {
        if (DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) is not DrawingColorSlider owner || owner.RampBrush is null) return;
        var vertical = owner.Orientation == Orientation.Vertical;
        var width = LayoutRect.Width; var height = LayoutRect.Height;
        var inset = Math.Min(ThumbDiameter / 2, (vertical ? height : width) / 2);
        var track = vertical ? new Rect((width - TrackThickness) / 2, inset, TrackThickness, Math.Max(0, height - inset * 2)) :
            new Rect(inset, (height - TrackThickness) / 2, Math.Max(0, width - inset * 2), TrackThickness);
        if (track.Width <= 0 || track.Height <= 0) return;
        if (owner.Component == ColorComponent.Alpha)
        {
            AntDesignBrushPainter.FillRoundedRectangle(context, track, CornerRadius, Brushes.White);
            var tile = 4d;
            for (var row = 0; row * tile < track.Height; row++)
                for (var column = (row + 1) % 2; column * tile < track.Width; column += 2)
                    AntDesignBrushPainter.FillRoundedRectangle(context, new Rect(track.X + column * tile, track.Y + row * tile, Math.Min(tile, track.Width - column * tile), Math.Min(tile, track.Height - row * tile)), new CornerRadius(0), CheckerDark);
        }
        AntDesignBrushPainter.FillRoundedRectangle(context, track, CornerRadius, owner.RampBrush);
        var fraction = Math.Max(0, Math.Min(1, owner.RangeFraction));
        var reversed = vertical ? !owner.IsDirectionReversed : owner.IsDirectionReversed ^ DrawingFlowLayout.IsRightToLeft(owner);
        if (reversed) fraction = 1 - fraction;
        var x = vertical ? width / 2 : inset + fraction * (width - inset * 2);
        var y = vertical ? inset + fraction * (height - inset * 2) : height / 2;
        var thumb = new Rect(x - ThumbDiameter / 2, y - ThumbDiameter / 2, ThumbDiameter, ThumbDiameter);
        AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(thumb).Build(), thumb, ThumbBrush ?? Brushes.White);
        var center = new Rect(thumb.X + 2, thumb.Y + 2, Math.Max(0, thumb.Width - 4), Math.Max(0, thumb.Height - 4));
        var color = owner.Component == ColorComponent.Hue ? Color.FromHsv(owner.Value, 1, 1) : Color.FromArgb(255, owner.SelectedColor.R, owner.SelectedColor.G, owner.SelectedColor.B);
        AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(center).Build(), center, new SolidColorBrush(color));
    }
}

public sealed class AntDesignColorSpectrumPresenter : DrawingColorSpectrumPresenter
{
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) is not DrawingColorSpectrum owner) return;
        var diameter = Math.Min(MarkerDiameter, Math.Min(LayoutRect.Width, LayoutRect.Height)); if (diameter <= 4) return;
        var x = Math.Max(0, Math.Min(LayoutRect.Width - diameter, owner.Saturation * LayoutRect.Width - diameter / 2));
        var y = Math.Max(0, Math.Min(LayoutRect.Height - diameter, (1 - owner.Value) * LayoutRect.Height - diameter / 2));
        var inner = new Rect(x + 2, y + 2, diameter - 4, diameter - 4);
        AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(inner).Build(), inner, new SolidColorBrush(Color.FromArgb(255, owner.SelectedColor.R, owner.SelectedColor.G, owner.SelectedColor.B)));
    }
}

public sealed class AntDesignColorGradientPresenter : DrawingControl
{
    public AntDesignColorGradientPresenter() => IsHitTestVisible = false;
    protected override void OnDraw(IDrawingContext context)
    {
        if (DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) is not DrawingColorGradientBar owner) return;
        var inset = Math.Min(owner.TrackInset, LayoutRect.Width / 2); var width = Math.Max(0, LayoutRect.Width - inset * 2);
        if (width <= 0) return;
        var bounds = new Rect(inset, (LayoutRect.Height - 8) / 2, width, 8);
        AntDesignBrushPainter.FillRoundedRectangle(context, bounds, new CornerRadius(4), Brushes.White);
        AntDesignBrushPainter.FillRoundedRectangle(context, bounds, new CornerRadius(4), owner.Gradient);
        for (var i = 0; i < owner.Gradient.GradientStops.Count; i++)
        {
            var stop = owner.Gradient.GradientStops[i]; var x = inset + width * stop.Offset;
            var marker = new Rect(x - 6, LayoutRect.Height / 2 - 6, 12, 12);
            if (i == owner.SelectedIndex)
            {
                var outer = new Rect(marker.X - 2, marker.Y - 2, 16, 16);
                AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(outer).Build(), outer, BorderBrush ?? Brushes.Black);
            }
            AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(marker).Build(), marker, Brushes.White);
            var inner = new Rect(marker.X + 2, marker.Y + 2, 8, 8);
            AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(inner).Build(), inner, new SolidColorBrush(stop.Color));
        }
    }
}
