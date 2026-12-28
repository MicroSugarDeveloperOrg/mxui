using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.WinUI.Rendering;

// Native operations are deliberately whole-group or single-clock operations. This seam
// permits fault/lifetime tests without inventing per-property UI timers or native mocks
// inside the production clock. The bridge below implements it with real Composition objects.
internal interface IWinUICompositionGroupNative
{
    void Check(bool threadOnly = false);
    void Prepare(WinUICompositionGroupPlan plan, Action completed);
    void Install();
    void Activate();
    void StartClock();
    void PauseClock();
    void ResumeClock();
    void Restore(bool previous);
    void Release();
    void Retire();
    void Detached();
    void Report(Exception error);
}

internal sealed class WinUICompositionGroupSession(WinUICompositionGroupPlan plan,
    IWinUICompositionGroupNative native) : IIndependentCompositionAnimation
{
    private bool _clockStarted;
    public bool IsCompleted { get; private set; }
    public bool IsCanceled { get; private set; }
    public bool IsPaused { get; private set; }
    public event EventHandler? Completed;

    internal void Start()
    {
        native.Check(threadOnly: true);
        try
        {
            native.Check();
            native.Prepare(plan, NativeCompleted);
            native.Install();
            // Initially paused groups never start and then pause a running clock.
            if (!plan.StartsPaused) { native.StartClock(); _clockStarted = true; }
            native.Activate(); IsPaused = plan.StartsPaused;
        }
        catch (Exception error)
        {
            IsCanceled = true; Completed = null;
            DrawingSessionCleanup.Rollback(error, () => RestoreOrRetire(previous: true),
                ReleaseOrRetire, native.Detached);
        }
    }

    private void NativeCompleted()
    {
        if (IsCanceled || IsCompleted) return;
        // Notification only. Fill and no-fill are already evaluated by native expressions;
        // completed members stay owned until cancellation, even if UI delivery is delayed.
        IsCompleted = true; IsPaused = false;
        try { Completed?.Invoke(this, EventArgs.Empty); }
        catch (Exception error) { native.Report(error); }
        finally { Completed = null; }
    }

    public void Pause()
    {
        native.Check(threadOnly: true); if (IsCanceled || IsCompleted || IsPaused) return;
        try { native.Check(); native.PauseClock(); IsPaused = true; }
        catch (Exception error) { Fail(error); }
    }

    public void Resume()
    {
        native.Check(threadOnly: true); if (IsCanceled || IsCompleted || !IsPaused) return;
        try
        {
            native.Check();
            if (_clockStarted) native.ResumeClock();
            else { native.StartClock(); _clockStarted = true; }
            IsPaused = false;
        }
        catch (Exception error) { Fail(error); }
    }

    private void Fail(Exception error)
    {
        IsCanceled = true; IsPaused = false; Completed = null;
        DrawingSessionCleanup.Rollback(error, native.Retire, ReleaseOrRetire, native.Detached);
    }

    private void RestoreOrRetire(bool previous)
    {
        try { native.Restore(previous); }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, native.Retire); }
    }

    private void ReleaseOrRetire()
    {
        try { native.Release(); }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, native.Retire); }
    }

    public void Dispose()
    {
        native.Check(threadOnly: true); if (IsCanceled) return;
        IsCanceled = true; IsPaused = false; Completed = null;
        DrawingSessionCleanup.Run(() => RestoreOrRetire(previous: false), ReleaseOrRetire, native.Detached);
    }
}
