using CoreAnimation;
using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Apple;

internal static class AppleLinearGradientLayer
{
    internal static void Apply(CAGradientLayer layer, CGRect frame, LinearGradientBrush brush,
        CGColor[] colors, NSNumber[] locations)
    {
        CATransaction.Begin();
        try
        {
            CATransaction.DisableActions = true;
            layer.Frame = frame;
            layer.LayerType = CAGradientLayerType.Axial;
            layer.StartPoint = new CGPoint(brush.StartPoint.X, brush.StartPoint.Y);
            layer.EndPoint = ProjectEnd(brush, frame.Size);
            layer.Colors = colors;
            layer.Locations = locations;
        }
        finally { CATransaction.Commit(); }
    }

    internal static void SetFrame(CALayer? layer, CGRect frame, LinearGradientBrush? brush)
    {
        if (layer is null) return;
        var previousFrame = layer.Frame;
        if (previousFrame == frame) return;
        if (brush is null || layer is not CAGradientLayer gradient)
        {
            layer.Frame = frame;
            return;
        }

        CATransaction.Begin();
        try
        {
            CATransaction.DisableActions = true;
            gradient.Frame = frame;
            if (previousFrame.Size != frame.Size)
                gradient.EndPoint = ProjectEnd(brush, frame.Size);
        }
        finally { CATransaction.Commit(); }
    }

    private static CGPoint ProjectEnd(LinearGradientBrush brush, CGSize size)
    {
        var end = AppleLinearGradientAxis.ProjectEnd(brush.StartPoint, brush.EndPoint, new Size(size.Width, size.Height));
        return new CGPoint(end.X, end.Y);
    }
}
