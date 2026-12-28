namespace MicroSugar.Mxui.Rendering;
/// <summary>Joins background CPU recording and the actual consumer frame's publication.
/// Never submit GPU waits against a signal in a discarded command buffer. Callbacks
/// may run on either participating thread; native adapters must support that explicitly.</summary>
public sealed class GpuDeferredSubmissionGate
{
    private readonly object _gate = new();
    private Action? _commit, _discard;
    private bool _recorded, _published, _aborted, _settled;
    private Exception? _failure;
    public void Recorded(Action commit, Action discard)
    {
        if (commit is null || discard is null)
            throw new ArgumentNullException(nameof(commit));
        lock (_gate)
        {
            if (_recorded)
                throw new InvalidOperationException("Already recorded.");
            _recorded = true;
            _commit = commit;
            _discard = discard;
            Settle();
        }
    }

    public void Publication(bool submitted)
    {
        lock (_gate)
        {
            if (_settled)
                return;
            if (submitted)
                _published = true;
            else
                _aborted = true;
            Settle();
        }
    }

    public void Cancel()
    {
        lock (_gate)
        {
            if (_settled)
                return;
            _aborted = true;
            Settle();
        }
    }

    public void CheckUsable()
    {
        lock (_gate)
        {
            if (_failure is not null)
                throw new InvalidOperationException("Native submission failed.", _failure);
            if (_aborted)
                throw new InvalidOperationException("Consumer frame or background submission was discarded.");
            if (!_recorded)
                throw new InvalidOperationException("Commands are not recorded.");
        }
    }

    private void Settle()
    {
        if (!_recorded || _settled || !_aborted && !_published)
            return;
        _settled = true;
        try
        {
            if (_aborted)
                _discard!();
            else
                _commit!();
        }
        catch (Exception error)
        {
            _failure = error;
            throw;
        }
        finally
        {
            _commit = null;
            _discard = null;
        }
    }
}
