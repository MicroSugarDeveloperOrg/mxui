namespace MicroSugar.Mxui.DrawControls;

/// <summary>Proposed committed text. Cancel to retain the current editing session.</summary>
public sealed class DrawingInlineEditCommittingEventArgs : EventArgs
{
    /// <summary>Creates a proposal from committed text, excluding IME preedit.</summary>
    public DrawingInlineEditCommittingEventArgs(string text) => Text = text ?? throw new ArgumentNullException(nameof(text));
    /// <summary>The text to store.</summary>
    public string Text { get; }
    /// <summary>Set to true to keep editing.</summary>
    public bool Cancel { get; set; }
}

/// <summary>Overlays a standard text box at owner-local coordinates. The owner should be focusable.</summary>
public sealed class DrawingInlineTextEditor : IDisposable
{
    private sealed class Overlay : DrawingAdorner
    {
        internal readonly DrawingTextBox Box = new();
        internal readonly DrawingAdornerLayer Layer;
        internal Rect CellBounds;

        internal Overlay(DrawingElement owner, DrawingAdornerLayer layer, Rect bounds) : base(owner)
        {
            Layer = layer;
            CellBounds = bounds;
            IsHitTestVisible = true;
            Child = Box;
        }

        protected override void ArrangeOverride(Size size) => Box.Arrange(CellBounds);
    }

    private readonly DrawingElement _owner;
    private readonly List<DrawingElement> _path = new();
    private Overlay? _active, _committing;
    private bool _disposed;

    /// <summary>Associates the editor with the visual that owns the cells.</summary>
    public DrawingInlineTextEditor(DrawingElement owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

    /// <summary>Whether an editing session is open.</summary>
    public bool IsActive => _active is not null;
    /// <summary>Raised before a commit, including a commit on focus loss.</summary>
    public event EventHandler<DrawingInlineEditCommittingEventArgs>? Committing;
    /// <summary>Raised after removing the editor and returning focus to the owner when appropriate.</summary>
    public event EventHandler? Closed;

    /// <summary>Starts editing in a cell, replacing any previous session. CellBounds are local to the owner.</summary>
    public void Begin(Rect bounds, string text, bool selectAll = true)
    {
        if (_disposed || _owner.IsDisposed) throw new ObjectDisposedException(nameof(DrawingInlineTextEditor));
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (_active is { } prior) Close(prior, false);
        if (_active is not null || _disposed) return; // A Closed callback took over.
        var layer = DrawingAdornerLayer.Resolve(_owner, true)
            ?? throw new InvalidOperationException("Attach the owner to a scene before editing.");
        var overlay = new Overlay(_owner, layer, bounds);
        _active = overlay;
        // A scene can already host editing before it has a mounted visual root.
        for (IDrawingElement? item = _owner; item is not null; item = item.VisualParent)
        {
            if (item is not DrawingElement element) continue;
            _path.Add(element);
            element.VisualParentChanged += ParentChanged;
        }
        _owner.DetachedFromVisualTree += Detached;
        _owner.Disposed += Disposed;
        try
        {
            var box = overlay.Box;
            box.Text = text;
            layer.Add(overlay);
            if (_active != overlay) return;
            box.LostFocus += LostFocus;
            box.Focus();
            if (_active == overlay) box.SelectText(selectAll ? 0 : text.Length, text.Length);
        }
        catch
        {
            if (_active == overlay) Close(overlay, false);
            throw;
        }
    }

    /// <summary>Moves the existing text box without resetting focus, selection or composition.</summary>
    public void UpdateBounds(Rect bounds)
    {
        if (_active is not { } session || session.CellBounds.Equals(bounds)) return;
        session.CellBounds = bounds;
        session.InvalidateArrange();
    }

    /// <summary>Submits committed text. Returns false if inactive or vetoed.</summary>
    public bool Commit() => Commit(true);

    private bool Commit(bool restore)
    {
        if (_active is not { } session || _committing == session) return false;
        var prior = _committing;
        _committing = session;
        try
        {
            var proposal = new DrawingInlineEditCommittingEventArgs(session.Box.Text);
            Committing?.Invoke(this, proposal);
            if (_active != session) return !proposal.Cancel;
            if (proposal.Cancel)
            {
                if (!session.Box.IsFocused) session.Box.Focus();
                return false;
            }
            Close(session, restore);
            return true;
        }
        finally { _committing = prior; }
    }

    /// <summary>Discards edits without sending a commit proposal.</summary>
    public void Cancel()
    {
        if (_active is { } session) Close(session, true);
    }

    private void LostFocus(object? sender, EventArgs args)
    {
        if (sender != _active?.Box) return;
        if (sender is DrawingTextBox { HasOpenEditorMenu: true } box) box.AfterMenuFocus(CommitLostFocus);
        else Commit(false);
    }

    private void CommitLostFocus(object? sender, EventArgs args)
    {
        if (sender == _active?.Box) Commit(false);
    }

    private void ParentChanged(object? sender, DrawingParentChangedEventArgs args)
    {
        if (_active is { } session) Close(session, false);
    }

    private void Detached(object? sender, DrawingRootChangedEventArgs args)
    {
        if (_active is { } session) Close(session, false);
    }

    private void Disposed(object? sender, EventArgs args) => Dispose();

    private void Close(Overlay session, bool restore)
    {
        _active = null;
        foreach (var element in _path) element.VisualParentChanged -= ParentChanged;
        _path.Clear();
        _owner.DetachedFromVisualTree -= Detached;
        _owner.Disposed -= Disposed;
        session.Box.LostFocus -= LostFocus;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => session.Layer.Remove(session));
        cleanup.Dispose(session);
        if (restore && !_owner.IsDisposed && _active is null) cleanup.Run(() => _owner.Focus());
        cleanup.Run(() => Closed?.Invoke(this, EventArgs.Empty));
        cleanup.ThrowIfAny();
    }

    /// <summary>Ends editing and detaches all subscriptions.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_active is { } session) Close(session, false);
    }
}
