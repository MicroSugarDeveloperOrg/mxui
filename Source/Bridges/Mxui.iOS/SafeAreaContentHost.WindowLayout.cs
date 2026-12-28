#if NET11_0_OR_GREATER
using System.Runtime.Versioning;
using UIKit;

namespace MicroSugar.Mxui.iOS;

internal sealed partial class SafeAreaContentHost
{
    private UIViewReservedRegionKind? _divisionKind, _occlusionKind;

    partial void ReconnectWindowLayoutFeatures()
    {
        WindowLayoutFeatures = null;
        if (OperatingSystem.IsIOSVersionAtLeast(27, 1) && Window is not null)
            SetNeedsUpdateConstraints();
    }

    public override void UpdateConstraints()
    {
        // UIKit tracks reserved regions read during this callback. Their activity
        // can change even when the view's width, height and safe area stay equal.
        if (OperatingSystem.IsIOSVersionAtLeast(27, 1) && Window is { } window && CaptureReservedRegions(window))
            SetNeedsLayout();
        base.UpdateConstraints();
    }

    partial void ResolveWindowLayoutFeatures()
    {
        if (OperatingSystem.IsIOSVersionAtLeast(27, 1) && Window is { } window)
            CaptureReservedRegions(window);
    }

    [SupportedOSPlatform("ios27.1")]
    private bool CaptureReservedRegions(UIWindow window)
    {
        var features = new List<WindowLayoutFeature>();
        void Add(UIViewReservedRegionKind kind, bool divides)
        {
            foreach (var region in GetReservedRegions(kind))
            {
                if (!region.Active) continue;
                // The UIKit frame already includes interaction margins. Preserve
                // the whole reserved division independently of opaque occlusion.
                var frame = ConvertRectToView(region.Frame, window);
                if (frame.IsNull() || frame.IsInfinite()) continue;
                var bounds = new Rect((double)frame.X, (double)frame.Y, (double)frame.Width, (double)frame.Height);
                var axis = bounds.Width >= bounds.Height ? WindowDivisionAxis.Horizontal : WindowDivisionAxis.Vertical;
                features.Add(new(bounds, divides ? axis : null, IsOccluding: !divides) { ReserveDivisionBounds = divides });
            }
        }
        Add(_divisionKind ??= UIViewReservedRegionKind.CreateDivision(), divides: true);
        Add(_occlusionKind ??= UIViewReservedRegionKind.CreateOcclusion(), divides: false);
        if (WindowLayoutFeatures is { } previous && features.SequenceEqual(previous)) return false;
        WindowLayoutFeatures = features.AsReadOnly();
        return true;
    }
}
#endif
