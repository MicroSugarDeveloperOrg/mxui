namespace MicroSugar.Mxui.Rendering.IndependentGpu;

// A server-preferred color volume is required in addition to FP16 buffers. Merely
// advertising the color manager does not mean the active output is in HDR mode.
internal sealed class WaylandHdrOutputState
{
    internal bool Complete;
    internal uint ReferenceWhite, PrimaryMaximum, TargetMaximum;
    internal void Changed() { Complete = false; ReferenceWhite = PrimaryMaximum = TargetMaximum = 0; }
    internal void Validate()
    {
        if (!Complete || ReferenceWhite == 0 || PrimaryMaximum < ReferenceWhite ||
            (TargetMaximum == 0 ? PrimaryMaximum : TargetMaximum) <= ReferenceWhite)
            throw new NotSupportedException("The current Wayland preferred output does not expose a ready HDR target volume; SDR fallback is disabled.");
    }
}
