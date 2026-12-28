using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.Apple;

internal interface IAppleCompositionGroupNative
{
    void Check(bool threadOnly = false);
    void Prepare(AppleCompositionGroupPlan plan, Action completed);
    double ParentTime();
    // A throwing action still commits: rollback must therefore happen INSIDE it.
    // A commit failure must retire the layer, even if the action already failed.
    void Transaction(Action changes);
    void SetTiming(AppleCompositionLayerTiming timing);
    void Install();
    void Restore(bool previous);
    void Release();
    void Retire();
    void Detached();
    void Report(Exception error);
}

internal sealed class AppleCompositionGroupSession(AppleCompositionGroupPlan plan,
    IAppleCompositionGroupNative native) : IIndependentCompositionAnimation
{
    private AppleCompositionLayerTiming _timing;
    public bool IsCompleted { get; private set; }
    public bool IsCanceled { get; private set; }
    public bool IsPaused { get; private set; }
    public event EventHandler? Completed;

    internal void Start()
    {
        native.Check(threadOnly: true);
        try { native.Check(); native.Prepare(plan, NativeCompleted); }
        catch (Exception error)
        {
            Canceled();
            DrawingSessionCleanup.Rollback(error, () => RestoreTransaction(previous: true), ReleaseOrRetire, native.Detached);
        }
        Publish(() =>
        {
            var time = native.ParentTime(); plan.ValidateParentTime(time);
            _timing = AppleCompositionLayerTiming.Start(time, plan.StartsPaused, plan.InitialPosition);
            native.SetTiming(_timing); native.Install();
        }, initial: true);
        IsPaused = plan.StartsPaused;
    }

    private void Publish(Action changes, bool initial)
    {
        var restoredInside = false;
        try
        {
            native.Check();
            native.Transaction(() =>
            {
                try { changes(); }
                catch (Exception error)
                {
                    Canceled(); restoredInside = true;
                    // Never commit a partially installed group and then open another
                    // transaction to undo it. Restore or remove the entire layer first.
                    DrawingSessionCleanup.Rollback(error, () => RestoreOrRetire(initial));
                }
            });
        }
        catch (Exception error)
        {
            Canceled();
            DrawingSessionCleanup.Rollback(error, () => { if (!restoredInside) native.Retire(); }, ReleaseOrRetire, native.Detached);
        }
    }

    public void Pause()
    {
        native.Check(threadOnly: true); if (IsCanceled || IsCompleted || IsPaused) return;
        var next = _timing;
        Publish(() => { next = _timing.Pause(native.ParentTime()); native.SetTiming(next); }, initial: false);
        _timing = next; IsPaused = true;
    }
    public void Resume()
    {
        native.Check(threadOnly: true); if (IsCanceled || IsCompleted || !IsPaused) return;
        var next = _timing;
        Publish(() => { next = _timing.Resume(native.ParentTime()); native.SetTiming(next); }, initial: false);
        _timing = next; IsPaused = false;
    }
    private void NativeCompleted()
    {
        if (IsCanceled || IsCompleted) return;
        IsCompleted = true; IsPaused = false;
        // Native fill/model baselines have already settled. Retain the entire group,
        // including completed held members, until explicit cancellation.
        try { Completed?.Invoke(this, EventArgs.Empty); }
        catch (Exception error) { native.Report(error); }
        finally { Completed = null; }
    }
    private void Canceled() { IsCanceled = true; IsPaused = false; Completed = null; }
    private void RestoreOrRetire(bool previous)
    {
        try { native.Restore(previous); }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, native.Retire); }
    }
    private void RestoreTransaction(bool previous)
    {
        try { native.Transaction(() => RestoreOrRetire(previous)); }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, native.Retire); }
    }
    private void ReleaseOrRetire()
    {
        try { native.Release(); }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, native.Retire); }
    }
    public void Dispose()
    {
        native.Check(threadOnly: true); if (IsCanceled) return; Canceled();
        DrawingSessionCleanup.Run(() => RestoreTransaction(previous: false), ReleaseOrRetire, native.Detached);
    }
}
