namespace MicroSugar.Mxui;

internal static class AppleWheel
{
    // AppKit reports accelerated lines or precise points. Keep a slow detent usable.
    internal static double MacDelta(double delta, bool precise)
        => precise || delta == 0 ? delta : Math.Sign(delta) * Math.Max(Math.Abs(delta), 1) * 40;

    // UIKit pan translation follows content. Right/down moves the viewport left/up.
    internal static (double X, double Y) IPadDelta(double x, double y, bool precise)
        => precise ? (x, y) : (Math.Sign(x) * 120, Math.Sign(y) * 120);
}
