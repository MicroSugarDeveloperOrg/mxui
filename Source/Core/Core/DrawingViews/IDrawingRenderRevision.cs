namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional trustworthy revisions for command and effect caches. Unknown elements remain uncached.</summary>
public interface IDrawingRenderRevision
{
    long DrawingContentVersion { get; }
    uint EffectEpoch { get; }
    /// <summary>Called by a damage host when a descendant changes this element's effect output.</summary>
    void AdvanceEffectEpoch();
}

/// <summary>Optional local ink bound when drawing is not clipped to its layout slot; null means unknown.</summary>
public interface IDrawingInkBounds
{
    Rect? LocalInkBounds { get; }
}
