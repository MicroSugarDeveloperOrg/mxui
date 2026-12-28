namespace MicroSugar.Mxui.Apple;

internal static class AppleLinearGradientAxis
{
    internal static Point ProjectEnd(Point start, Point end, Size size)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        if (dx == 0 || dy == 0 || size.Width == size.Height || !(size.Width > 0 && size.Height > 0))
            return end;

        // Core Animation projects in unit space. Mxui projects after scaling by the
        // layer size, so the unit-space coefficient is S²d / |Sd|².
        var sizeScale = Math.Max(size.Width, size.Height);
        var axisScale = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (double.IsInfinity(sizeScale) || double.IsInfinity(axisScale))
            return end;

        var w = size.Width / sizeScale;
        var h = size.Height / sizeScale;
        var x = dx / axisScale;
        var y = dy / axisScale;
        var wx = w * w * x;
        var hy = h * h * y;
        var lengthSquared = wx * wx + hy * hy;
        if (!(lengthSquared > 0))
            return end;

        var scale = (x * wx + y * hy) / lengthSquared;
        var result = new Point(start.X + axisScale * (wx * scale), start.Y + axisScale * (hy * scale));
        return double.IsNaN(result.X) || double.IsInfinity(result.X) ||
               double.IsNaN(result.Y) || double.IsInfinity(result.Y) ? end : result;
    }
}
