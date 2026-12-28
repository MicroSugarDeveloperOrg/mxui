using System.Collections.Generic;

namespace MicroSugar.Mxui.Android;

/// <summary>按实例聚合所有 Activity，去重且不依赖回调计数永远成对。暂停不等于后台。</summary>
internal sealed class ApplicationActivityTracker<T> where T : notnull
{
    readonly HashSet<T> _started = new(), _resumed = new();
    public bool HasObservation { get; private set; }
    public ApplicationStateSnapshot Current => !HasObservation ? ApplicationStateSnapshot.Unknown :
        new(_started.Count != 0 ? ApplicationVisibility.Foreground : ApplicationVisibility.Background,
            _resumed.Count != 0 ? ApplicationActivity.Active : ApplicationActivity.Inactive);
    public void Started(T activity) { HasObservation = true; _started.Add(activity); }
    public void Resumed(T activity) { Started(activity); _resumed.Add(activity); }
    public void Paused(T activity) { Started(activity); _resumed.Remove(activity); }
    public void Stopped(T activity) { HasObservation = true; _started.Remove(activity); _resumed.Remove(activity); }
    public void Clear() { _started.Clear(); _resumed.Clear(); HasObservation = false; }
}
