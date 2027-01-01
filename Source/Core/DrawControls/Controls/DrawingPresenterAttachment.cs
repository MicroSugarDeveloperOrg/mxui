namespace MicroSugar.Mxui.DrawControls;

/// <summary>Registers before calling extension code, and disposes a late-returned lease after reentry.</summary>
internal sealed class DrawingPresenterAttachment : IDisposable
{
    private Action? _retire;
    private IDisposable? _lease;
    private DrawingTemplatedControl? _owner;
    private IDrawingElement? _part;
    private DrawingPresenterAttachment(Action retire) => _retire = retire;
    internal static DrawingPresenterAttachment Attach(DrawingTemplatedControl owner, IDrawingElement part, Action retire, Func<IDisposable> attach)
    {
        var session = new DrawingPresenterAttachment(retire);
        try
        {
            owner.RegisterTemplateCleanup(session);
            session._owner = owner;
            session._part = part;
            DrawingTree.SetPresenterOwner(part, owner);
            part.Disposed += session.PartDisposed;
            if (session._retire is null || part.IsDisposed)
            { session.Dispose(); part.Disposed -= session.PartDisposed; return session; }
            var lease = attach() ?? throw new InvalidOperationException("Presenter Attach must return a lease.");
            if (session._retire is null) lease.Dispose(); else session._lease = lease;
            return session;
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => throw error); cleanup.Run(session.Dispose); cleanup.ThrowIfAny(); throw;
        }
    }
    private void PartDisposed(object? sender, EventArgs args) => Dispose();
    public void Dispose()
    {
        var retire = _retire; _retire = null;
        var lease = _lease; _lease = null;
        var owner = _owner; _owner = null;
        var part = _part; _part = null;
        var cleanup = new DrawingNotificationBatch();
        if (part is not null && owner is not null && ReferenceEquals(DrawingTree.GetPresenterOwner(part), owner))
            DrawingTree.SetPresenterOwner(part, null);
        if (retire is not null) cleanup.Run(retire);
        if (part is not null) cleanup.Run(() => part.Disposed -= PartDisposed);
        cleanup.Dispose(lease); cleanup.ThrowIfAny();
    }
}
