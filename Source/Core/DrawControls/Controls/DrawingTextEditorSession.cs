namespace MicroSugar.Mxui.DrawControls;

/// <summary>A template-scoped functional subscription, not ownership of the editor.</summary>
internal sealed class DrawingTextEditorSession : IDisposable
{
    private DrawingTemplatedControl? _owner;
    private DrawingTemplateAppliedEventArgs? _template;
    private readonly EventHandler _changed;
    private readonly EventHandler? _lost;
    private EventHandler? _onChanged, _onLost;
    private Func<KeyEventArgs, bool>? _reservation;
    private bool _changedSubscribed, _lostSubscribed;
    private IDisposable? _keys;
    private bool _disposed;
    internal IDrawingTextEditorPart Editor { get; }
    internal bool IsActive => !_disposed && _owner is { IsDisposed: false } owner && !Editor.IsDisposed &&
        ReferenceEquals(owner.TemplateNameScope, _template?.NameScope);

    private DrawingTextEditorSession(DrawingTemplatedControl owner, DrawingTemplateAppliedEventArgs template,
        IDrawingTextEditorPart editor, EventHandler changed, EventHandler? lost)
    {
        _owner = owner; _template = template; Editor = editor;
        _onChanged = changed; _onLost = lost;
        _changed = (sender, args) => { if (IsActive) _onChanged?.Invoke(sender, args); };
        if (lost is not null) _lost = EditorLostFocus;
    }

    private void EditorLostFocus(object? sender, EventArgs args)
    {
        if (!IsActive) return;
        if (sender is DrawingTextBox { HasOpenEditorMenu: true } box) box.AfterMenuFocus(CommitLostFocus);
        else CommitLostFocus(sender, args);
    }

    private void CommitLostFocus(object? sender, EventArgs args)
    {
        if (IsActive) _onLost?.Invoke(sender, args);
    }

    internal static DrawingTextEditorSession Attach(DrawingTemplatedControl owner,
        DrawingTemplateAppliedEventArgs template, IDrawingTextEditorPart editor,
        Func<KeyEventArgs, bool> reservation, EventHandler changed, EventHandler? lost = null)
    {
        var session = new DrawingTextEditorSession(owner, template, editor, changed, lost);
        session._reservation = reservation;
        try
        {
            owner.RegisterTemplateCleanup(session);
            session._changedSubscribed = true;
            editor.TextChanged += session._changed;
            // An event accessor can reenter template retirement before completing its add.
            session._changedSubscribed = true;
            if (session.IsActive && session._lost is not null)
            {
                session._lostSubscribed = true;
                editor.LostFocus += session._lost;
                session._lostSubscribed = true;
            }
            if (session.IsActive)
            {
                var lease = editor.RegisterKeyReservation(session.Reserves)
                    ?? throw new InvalidOperationException("An editor must return a key reservation lease.");
                if (session.IsActive) session._keys = lease; else lease.Dispose();
            }
            if (!session.IsActive) { session.Dispose(); session.RetireSubscriptions(); }
            return session;
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw());
            cleanup.Dispose(session); cleanup.Run(session.RetireSubscriptions); cleanup.ThrowIfAny();
            throw;
        }
    }
    private bool Reserves(KeyEventArgs key) => IsActive && !key.IsComposing &&
        Editor.EditingState?.Composition is null && _reservation?.Invoke(key) == true;

    internal void Initialize(Action initialize)
    {
        if (!IsActive) return;
        try { initialize(); }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw());
            cleanup.Dispose(this); cleanup.ThrowIfAny();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _owner = null; _template = null; _onChanged = _onLost = null; _reservation = null;
        var keys = _keys; _keys = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(RetireSubscriptions);
        cleanup.Dispose(keys); cleanup.ThrowIfAny();
    }
    private void RetireSubscriptions()
    {
        var changed = _changedSubscribed; var lost = _lostSubscribed;
        _changedSubscribed = _lostSubscribed = false;
        var cleanup = new DrawingNotificationBatch();
        if (changed) cleanup.Run(() => Editor.TextChanged -= _changed);
        if (lost) cleanup.Run(() => Editor.LostFocus -= _lost!);
        cleanup.ThrowIfAny();
    }
}
