using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>The part of a scrolled document that is prepared for independent inertia. It lies in the direction of the
/// motion: a fling can only stop at its edge and wait, so most flings should end before they reach it.</summary>
internal static class IndependentScrollWindow
{
    internal const double Behind = .25, MaximumAhead = 3;
    private const double Still = 5; // The same limit as the inertia itself.
    private const int MaximumPixels = 16384;

    /// <summary>A vertical list always prepares its full width (fixedWidth). otherBytes counts the pixels of the bars and
    /// of the viewport layer.</summary>
    internal static Rect Plan(Point offset, Point velocity, Size viewport, Size extent, double friction, bool fixedWidth,
        double scaleX, double scaleY, long otherBytes, long budgetBytes,
        IIndependentScrollBudget? backend = null, bool replacing = false)
    {
        var (smallWidth, width) = fixedWidth ? (viewport.Width, viewport.Width) : Lengths(offset.X, velocity.X, viewport.Width, extent.Width, friction);
        var (smallHeight, height) = Lengths(offset.Y, velocity.Y, viewport.Height, extent.Height, friction);
        double Between(double small, double large, double part) => small + (large - small) * part;
        bool Fits(double part)
        {
            var x = Math.Ceiling(Between(smallWidth, width, part) * scaleX); var y = Math.Ceiling(Between(smallHeight, height, part) * scaleY);
            // Replacing a window holds the old pixels, the new ones and a staging copy.
            return x <= MaximumPixels && y <= MaximumPixels && x * y * 12 + otherBytes <= budgetBytes &&
                (backend == null || backend.FitsWindow((long)(x * y) * 4, otherBytes / 2, replacing));
        }
        double share = 1;
        if (!Fits(1))
        {
            // Never less than two viewports, as far as the document goes; the caller checks that size against the budget.
            if (backend != null && !Fits(0)) return default;
            double low = 0, high = 1;
            for (var step = 0; step < 24; step++) { var middle = (low + high) / 2; if (Fits(middle)) low = middle; else high = middle; }
            share = low;
        }
        width = Between(smallWidth, width, share); height = Between(smallHeight, height, share);
        return new(fixedWidth ? 0 : Start(offset.X, velocity.X, viewport.Width, extent.Width, width), Start(offset.Y, velocity.Y, viewport.Height, extent.Height, height), width, height);
    }
    private static (double Small, double Wanted) Lengths(double offset, double velocity, double viewport, double extent, double friction)
    {
        var all = Math.Max(viewport, extent); var speed = Math.Abs(velocity);
        if (speed < Still) return (viewport, viewport);
        var small = Math.Min(all, viewport * 2);
        // The distance until the motion ends, and a pixel so that it ends inside. Nothing lies beyond the document.
        var ahead = Math.Min((speed - Still) / friction + 1, viewport * MaximumAhead);
        ahead = Math.Min(ahead, Math.Max(0, velocity > 0 ? all - viewport - offset : offset));
        return (small, Math.Min(all, Math.Max(small, viewport * (1 + Behind) + ahead)));
    }
    private static double Start(double offset, double velocity, double viewport, double extent, double length)
    {
        var behind = Math.Min(viewport * Behind, length - viewport);
        var start = Math.Abs(velocity) < Still ? offset : velocity > 0 ? offset - behind : offset + viewport + behind - length;
        return Math.Max(0, Math.Min(Math.Max(0, extent - length), start));
    }
}
