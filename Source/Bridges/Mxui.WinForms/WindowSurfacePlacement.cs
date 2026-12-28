using System.Drawing;

namespace MicroSugar.Mxui.WinForms;

internal interface IWindowCaptionControl { }

/// <summary>Physical native-client placement, independent of software/GPU implementation.</summary>
public readonly record struct WindowSurfacePlacement(Rectangle Bounds, Rectangle Clip, int ZOrder)
{
    public static WindowSurfacePlacement Get(Form window, Control surface)
    {
        if (surface.FindForm() != window) throw new InvalidOperationException("Surface belongs to a different window.");
        var clientOrigin = window.PointToScreen(System.Drawing.Point.Empty);
        var origin = surface.PointToScreen(System.Drawing.Point.Empty);
        var bounds = new Rectangle(origin.X - clientOrigin.X, origin.Y - clientOrigin.Y, surface.ClientSize.Width, surface.ClientSize.Height);
        var clip = Rectangle.Intersect(bounds, new Rectangle(System.Drawing.Point.Empty, window.ClientSize));
        for (Control? current = surface; current is not null && current != window; current = current.Parent)
        {
            if (!current.Visible) { clip = Rectangle.Empty; break; }
            var p = current.PointToScreen(System.Drawing.Point.Empty);
            clip = Rectangle.Intersect(clip, new Rectangle(p.X - clientOrigin.X, p.Y - clientOrigin.Y, current.ClientSize.Width, current.ClientSize.Height));
        }
        var rank = 0;
        bool Find(Control parent)
        {
            for (var i = parent.Controls.Count - 1; i >= 0; i--)
            { var child = parent.Controls[i]; rank++; if (child == surface || Find(child)) return true; }
            return false;
        }
        Find(window); return new(bounds, clip, rank);
    }
}
