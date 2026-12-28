using Android.App;
using AndroidX.Core.Content;
using AndroidX.Core.Util;
using AndroidX.Window.Java.Layout;
using AndroidX.Window.Layout;
using Java.Interop;

namespace MicroSugar.Mxui.Android;

internal sealed class AndroidFoldObservation(Action invalidate) : Java.Lang.Object, IConsumer
{
    private WindowInfoTrackerCallbackAdapter? _adapter;
    private WindowLayoutFeature[]? _features;

    internal void Start(Activity activity)
    {
        if (ContextCompat.GetMainExecutor(activity) is not { } executor) return;
        var adapter = new WindowInfoTrackerCallbackAdapter(WindowInfoTracker.GetOrCreate(activity));
        _adapter = adapter;
        adapter.AddWindowLayoutInfoListener(activity, executor, this);
    }

    public void Accept(Java.Lang.Object? value)
    {
        if (_adapter is null || value is not WindowLayoutInfo info) return;
        var features = new List<WindowLayoutFeature>();
        foreach (var displayFeature in info.DisplayFeatures)
        {
            // WindowLayoutInfo can expose a managed IDisplayFeature wrapper for a Java FoldingFeature.
            if (!displayFeature.TryJavaCast<IFoldingFeature>(out var fold) || fold is null) continue;
            var bounds = fold.Bounds;
            var posture = Equals(fold.State, FoldingFeatureState.HalfOpened) ? WindowFoldPosture.HalfOpened :
                Equals(fold.State, FoldingFeatureState.Flat) ? WindowFoldPosture.Flat : (WindowFoldPosture?)null;
            var division = !fold.IsSeparating ? (WindowDivisionAxis?)null :
                Equals(fold.Orientation, FoldingFeatureOrientation.Vertical) ? WindowDivisionAxis.Vertical : WindowDivisionAxis.Horizontal;
            features.Add(new(new Rect(bounds.Left, bounds.Top, bounds.Width(), bounds.Height()), division,
                Equals(fold.OcclusionType, FoldingFeatureOcclusionType.Full), posture));
        }
        if (_features is not null && features.SequenceEqual(_features)) return;
        _features = features.ToArray();
        invalidate();
    }

    internal WindowEnvironmentSnapshot Apply(WindowEnvironmentSnapshot snapshot, float density)
    {
        if (_features is not { } features || _adapter is null) return snapshot;
        if (density <= 0) return snapshot;
        var logical = new WindowLayoutFeature[features.Length];
        for (var i = 0; i < features.Length; i++)
        {
            var bounds = features[i].Bounds;
            logical[i] = features[i] with
            { Bounds = new Rect(bounds.X / density, bounds.Y / density, bounds.Width / density, bounds.Height / density) };
        }
        return snapshot.WithLayoutFeatures(logical);
    }

    protected override void Dispose(bool disposing)
    {
        try
        {
            if (disposing && _adapter is { } adapter)
            {
                _adapter = null;
                _features = null;
                try { adapter.RemoveWindowLayoutInfoListener(this); } finally { adapter.Dispose(); }
            }
        }
        finally { base.Dispose(disposing); }
    }
}
