namespace MicroSugar.Mxui.Contexts;

internal abstract class ApplicationDialogService(MxuiApplication application)
{
    // Zero is unknown, one is unsupported, and two is supported.
    private int _support;
    private int _scheduled;
    private bool _probing;

    protected MxuiApplication Application { get; } = application;

    protected bool QuerySupport()
    {
        var session = Application.CurrentDialogSession;
        if (session is null) return false;

        var support = Volatile.Read(ref _support);
        if (support != 0) return support == 2;
        if (!Application.IsDialogDispatchRequired) return ProbeOnUiThread(session);

        if (Application.GetDialogDispatcher() is { } dispatcher &&
            Interlocked.CompareExchange(ref _scheduled, 1, 0) == 0)
            _ = QueueProbeAsync(dispatcher, session);
        return false;
    }

    protected abstract bool Probe();

    private bool ProbeOnUiThread(CancellationTokenSource session)
    {
        if (!ReferenceEquals(session, Application.CurrentDialogSession) || Application.IsDialogDispatchRequired || _probing)
            return false;
        var support = Volatile.Read(ref _support);
        if (support != 0) return support == 2;

        _probing = true;
        try
        {
            var supported = Probe();
            Volatile.Write(ref _support, supported ? 2 : 1);
            return supported && ReferenceEquals(session, Application.CurrentDialogSession);
        }
        finally { _probing = false; }
    }

    private async Task QueueProbeAsync(IMxuiDispatcher dispatcher, CancellationTokenSource session)
    {
        try { await dispatcher.InvokeAsync(() => { ProbeOnUiThread(session); }, session.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { }
        catch (Exception exception)
        {
            try { Application.ReportError(exception); }
            catch { /* A scheduled capability query has no caller to receive a diagnostic failure. */ }
        }
        finally { Interlocked.Exchange(ref _scheduled, 0); }
    }

    protected async Task<TResult> PresentAsync<TResult>(Func<Task<TResult>> present, bool requireUserActivation = false)
    {
        // A known unsupported service answers at once on any thread, without queueing UI work.
        var session = Application.CurrentDialogSession;
        if (session is null || Volatile.Read(ref _support) == 1) return default!;

        async Task<TResult> PresentOnUiThread()
        {
            // A capability probe queued ahead of this request may have completed meanwhile.
            if (Volatile.Read(ref _support) == 1 || !ReferenceEquals(session, Application.CurrentDialogSession) ||
                Application.IsDialogDispatchRequired)
                return default!;
            var result = await present();
            return ReferenceEquals(session, Application.CurrentDialogSession) ? result : default!;
        }

        if (!Application.IsDialogDispatchRequired) return await PresentOnUiThread();
        if (requireUserActivation || Application.GetDialogDispatcher() is not { } dispatcher) return default!;

        // Like WPF Dispatcher.InvokeAsync, a request waits until the UI thread runs it or the
        // dialog session ends. A configured dispatcher that never runs queued work blocks it.
        var entered = 0;
        try
        {
            return await dispatcher.InvokeAsync<TResult>(() =>
            {
                Volatile.Write(ref entered, 1);
                return PresentOnUiThread();
            }, session.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { return default!; }
        catch (InvalidOperationException) when (Volatile.Read(ref entered) == 0) { return default!; }
    }
}

internal sealed class ApplicationFileDialogService(MxuiApplication application)
    : ApplicationDialogService(application), IFileDialogService
{
    public bool IsSupported(FileDialogMode mode) => IsValidMode(mode) && QuerySupport();

    protected override bool Probe()
    {
        using var dialog = new OpenFileDialog(Application);
        return dialog.IsSupported;
    }

    public Task<FileDialogResult?> ShowAsync(FileDialogOptions options, IVirtualView? owner = null)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (!IsValidMode(options.Mode)) return Task.FromResult<FileDialogResult?>(null);
        var filters = options.Filters.Select(filter => filter.Snapshot()).ToArray();
        return PresentAsync(ShowOnUiThread, Application.FileDialogsRequireUserActivation);

        async Task<FileDialogResult?> ShowOnUiThread()
        {
            using var dialog = new OpenFileDialog(Application);
            if (!dialog.IsSupported) return null;
            dialog.Mode = options.Mode;
            dialog.Title = options.Title;
            dialog.AllowMultiple = options.AllowMultiple;
            dialog.InitialDirectory = options.InitialDirectory;
            dialog.SuggestedStartLocation = options.SuggestedStartLocation;
            dialog.SuggestedFileName = options.SuggestedFileName;
            dialog.ViewMode = options.ViewMode;
            dialog.CommitButtonText = options.CommitButtonText;
            foreach (var filter in filters) dialog.Filters.Add(filter);
            return await dialog.ShowAsync(owner);
        }
    }

    private static bool IsValidMode(FileDialogMode mode)
        => mode is FileDialogMode.Open or FileDialogMode.SelectFolder or FileDialogMode.Save;
}

internal sealed class ApplicationMessageBoxService(MxuiApplication application)
    : ApplicationDialogService(application), IMessageBoxService
{
    public bool IsSupported => QuerySupport();

    protected override bool Probe()
    {
        using var dialog = new MessageBox(Application);
        return dialog.IsSupported;
    }

    public Task<MessageBoxResult?> ShowAsync(MessageBoxOptions options, IVirtualView? owner = null)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        return PresentAsync(ShowOnUiThread);

        async Task<MessageBoxResult?> ShowOnUiThread()
        {
            using var dialog = new MessageBox(Application);
            if (!dialog.IsSupported) return null;
            dialog.Title = options.Title;
            dialog.Message = options.Message;
            dialog.Detail = options.Detail;
            dialog.Buttons = options.Buttons;
            dialog.Icon = options.Icon;
            dialog.DefaultResult = options.DefaultResult;
            if (options.OkText is not null) dialog.OkText = options.OkText;
            if (options.CancelText is not null) dialog.CancelText = options.CancelText;
            if (options.YesText is not null) dialog.YesText = options.YesText;
            if (options.NoText is not null) dialog.NoText = options.NoText;
            return await dialog.ShowAsync(owner);
        }
    }
}
