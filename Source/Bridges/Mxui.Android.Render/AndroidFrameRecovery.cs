using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Android.Rendering;

// The host owns the target, not the renderer's independent resources.
internal sealed class AndroidFrameRecovery(Func<Exception?> error, Func<bool> available, Func<bool> retry)
    : IRenderSurfaceFailureFeature, IRenderSurfaceResourceRecoveryFeature
{
    internal static bool Handles<T>() => typeof(T) == typeof(IRenderSurfaceFailureFeature)
        || typeof(T) == typeof(IRenderSurfaceRecoveryFeature)
        || typeof(T) == typeof(IRenderSurfaceResourceRecoveryFeature);

    public Exception? LastError => error();
    public bool IsRecovering { get; private set; }
    public bool IsRecoveryReady => !IsRecovering && LastError is null && available();

    public bool RequestRecovery()
    {
        if (IsRecovering) return false;
        IsRecovering = true;
        try { return retry(); }
        finally { IsRecovering = false; }
    }
}
