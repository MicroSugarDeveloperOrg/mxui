namespace MicroSugar.Mxui;

/// <summary>
/// One nested wait started with <see cref="MxuiDispatcherExtensions.PushFrame"/>. The wait ends when <see cref="Continue"/>
/// becomes false. A frame is used for one wait at a time.
/// </summary>
public sealed class DispatcherFrame
{
    private readonly object _gate = new();
    private Action? _wake;
    private bool _continue = true;

    /// <summary>Whether the wait goes on. Any thread may set it to false.</summary>
    public bool Continue
    {
        get { lock (_gate) return _continue; }
        set
        {
            Action? wake;
            lock (_gate)
            {
                if (_continue == value) return;
                _continue = value;
                wake = value ? null : _wake;
            }
            wake?.Invoke();
        }
    }

    /// <summary>Binds the frame to the running wait; <paramref name="wake"/> makes the message loop look at the frame again.</summary>
    internal void Enter(Action wake)
    {
        lock (_gate)
        {
            if (_wake is not null) throw new InvalidOperationException("This frame is already waiting.");
            _wake = wake;
        }
    }

    internal void Leave() { lock (_gate) _wake = null; }
}
