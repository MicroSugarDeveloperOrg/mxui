namespace MicroSugar.Mxui.Rendering;

public enum RenderRecoveryPhase { Ready, Faulted, Recovering, WaitingForFrame, Closed }
public enum RenderRecoveryStage { None, Frame, NativeSurface, Resources, Presentation, FirstFrame }

/// <summary>Immutable UI-thread diagnostic. Ready follows a completed scene frame;
/// a subsequent native submission failure immediately replaces it with Faulted.</summary>
public sealed class RenderRecoveryStatus
{
    public RenderRecoveryPhase Phase { get; }
    public RenderRecoveryStage Stage { get; }
    public long Generation { get; }
    public int Attempt { get; }
    public Exception? Error { get; }
    public string? Code => Error is null ? null : Stage == RenderRecoveryStage.Frame ? "MXUIREC001" :
        Stage == RenderRecoveryStage.Resources ? "MXUIREC002" : Stage == RenderRecoveryStage.Presentation ? "MXUIREC003" :
        Stage == RenderRecoveryStage.FirstFrame ? "MXUIREC004" : "MXUIREC005";
    public RenderRecoveryStatus(RenderRecoveryPhase phase, RenderRecoveryStage stage = RenderRecoveryStage.None,
        long generation = 0, int attempt = 0, Exception? error = null)
    { Phase = phase; Stage = stage; Generation = generation; Attempt = attempt; Error = error; }
}

/// <summary>Native callback errors which occur outside the renderer's Render call.</summary>
public interface IRenderSurfaceFailureFeature : IRenderSurfaceFeature
{
    Exception? LastError { get; }
}
