using MicroSugar.Mxui.Contexts;

namespace MicroSugar.Mxui;

public abstract partial class MxuiApplication
{
    /// <inheritdoc />
    public IFileDialogService FileDialogs { get; private set; }

    /// <inheritdoc />
    public IMessageBoxService MessageBoxes { get; private set; }

    private bool _dialogServicesRegistered;
    private CancellationTokenSource? _dialogSession;

    private int _dialogUiThread;
    private IMxuiDispatcher? _dialogContextDispatcher;
    internal bool FileDialogsRequireUserActivation { get; private set; }

    internal bool IsDialogDispatchRequired
    {
        get
        {
            var native = _dispatcher.ConfiguredDispatcher;
            if (native?.IsInvokeRequired == true) return true;
            return (native is null || FileDialogsRequireUserActivation) &&
                _dialogUiThread != Environment.CurrentManagedThreadId;
        }
    }

    internal IMxuiDispatcher? GetDialogDispatcher()
    {
        var native = _dispatcher.ConfiguredDispatcher;
        return native?.IsInvokeRequired == true ? native : _dialogContextDispatcher;
    }

    internal CancellationTokenSource? CurrentDialogSession
        => ReferenceEquals(this, SharedApplication) ? Volatile.Read(ref _dialogSession) : null;

    internal void AttachDialogServices(IFileDialogService? fileDialogs, IMessageBoxService? messageBoxes, bool browser)
    {
        if (fileDialogs is not null) FileDialogs = fileDialogs;
        if (messageBoxes is not null) MessageBoxes = messageBoxes;
        FileDialogsRequireUserActivation = browser;
        _dialogUiThread = Environment.CurrentManagedThreadId;
        // The default context is a thread pool fallback and cannot dispatch dialog UI work.
        if (_dispatcher.ConfiguredDispatcher is null || browser)
        {
            var context = SynchronizationContext.Current;
            if (context is not null && context is not MxuiSynchronizationContext &&
                context.GetType() != typeof(SynchronizationContext) &&
                !ApplicationInitializationExecution.IsPreparationContext(context))
                _dialogContextDispatcher = new SynchronizationContextDispatcher(context);
        }
        _dialogServicesRegistered = true;
        StartDialogSession();
    }

    private void StartDialogSession()
    {
        if (_dialogServicesRegistered && _dialogSession is null)
            Volatile.Write(ref _dialogSession, new CancellationTokenSource());
    }

    private void StopDialogSession() => Interlocked.Exchange(ref _dialogSession, null)?.Cancel();

    /// <summary>Lets platform code hand an exception to the application's <see cref="OnError"/>.</summary>
    internal void ReportError(Exception exception) => OnError(exception);
}
