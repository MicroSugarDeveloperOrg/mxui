namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Borrowed producer surface, with one presenter. It does not contain a camera, mesh or UI children.</summary>
public sealed class CompositionGpuSurfaceVisual : CompositionVisual
{
    private IGpuSurfaceLease? _surface;
    public IGpuSurfaceLease? Surface
    {
        get { CheckAccess(); return _surface; }
        set
        {
            CheckAccess();
            // Host/presentation generation and graphics-device generation are independent.
            // A resize can recreate a host while its shared device remains generation 1.
            // The importer validates the actual device/queue/generation contract.
            if (value is not null && (!value.IsValid || !Compositor.CanImport(value.Descriptor)))
                throw new InvalidOperationException("GPU surface belongs to an expired/different graphics device, queue or generation.");
            if (ReferenceEquals(value, _surface)) return; _surface = value; Changed();
        }
    }
    internal CompositionGpuSurfaceVisual(MxuiCompositor compositor) : base(compositor) { }
    /// <summary>Request one on-demand frame after producer publication, not a permanent frame loop.</summary>
    public void NotifyFrameAvailable() => Changed();
}
