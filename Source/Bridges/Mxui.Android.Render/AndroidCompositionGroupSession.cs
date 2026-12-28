using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Android.Rendering;

internal interface IAndroidCompositionGroupNative
{
    void Check(bool threadOnly = false);
    void Prepare(AndroidCompositionGroupPlan plan, Action completed);
    // One synchronous UI Looper turn, no await/frame publication between writes.
    void Atomic(Action changes);
    void Install(bool paused);
    void Start();
    void Pause();
    void Resume();
    void Restore(bool previous);
    void Release();
    void Retire();
    void Detached(AndroidCompositionGroupSession session);
    void Report(Exception error);
}

internal sealed class AndroidCompositionGroupSession(AndroidCompositionGroupPlan plan,
    IAndroidCompositionGroupNative native) : IIndependentCompositionAnimation
{
    private bool _started;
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
            Canceled(); DrawingSessionCleanup.Rollback(error, () => Restore(true), Release, () => native.Detached(this));
        }
        IsPaused = plan.StartsPaused; _started = !plan.StartsPaused;
        Publish(() => native.Install(plan.StartsPaused), initial: true);
    }
    private void Publish(Action changes, bool initial = false)
    {
        var restored = false;
        try
        {
            native.Check(); native.Atomic(() =>
            {
                try { changes(); }
                catch (Exception error)
                {
                    Canceled(); restored = true;
                    DrawingSessionCleanup.Rollback(error, () => RestoreCore(initial));
                }
            });
        }
        catch (Exception error)
        {
            Canceled(); DrawingSessionCleanup.Rollback(error, () => { if (!restored) native.Retire(); }, Release, () => native.Detached(this));
        }
    }
    public void Pause()
    {
        native.Check(threadOnly: true); if (IsCanceled || IsCompleted || IsPaused) return;
        Publish(native.Pause); IsPaused = true;
    }
    public void Resume()
    {
        native.Check(threadOnly: true); if (IsCanceled || IsCompleted || !IsPaused) return;
        Publish(_started ? native.Resume : native.Start); _started = true; IsPaused = false;
    }
    private void NativeCompleted()
    {
        if (IsCanceled || IsCompleted) return; IsCompleted = true; IsPaused = false;
        try { Completed?.Invoke(this, EventArgs.Empty); }
        catch (Exception error) { native.Report(error); }
        finally { Completed = null; }
    }
    private void Canceled() { IsCanceled = true; IsPaused = false; Completed = null; }
    private void RestoreCore(bool previous)
    { try { native.Restore(previous); } catch (Exception error) { DrawingSessionCleanup.Rollback(error, native.Retire); } }
    private void Restore(bool previous)
    { try { native.Atomic(() => RestoreCore(previous)); } catch (Exception error) { DrawingSessionCleanup.Rollback(error, native.Retire); } }
    private void Release()
    { try { native.Release(); } catch (Exception error) { DrawingSessionCleanup.Rollback(error, native.Retire); } }
    public void Dispose()
    {
        native.Check(threadOnly: true); if (IsCanceled) return; Canceled();
        DrawingSessionCleanup.Run(() => Restore(false), Release, () => native.Detached(this));
    }
}
