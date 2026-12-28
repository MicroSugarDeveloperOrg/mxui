namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private readonly List<FrameParticipant> _frameParticipants = new();
    private bool _cancellingFrameParticipants;
    private bool _advancingFrameParticipants;

    /// <summary>Runs work on successive UI frames before layout and painting.</summary>
    /// <param name="owner">Element in this scene that owns the work.</param>
    /// <param name="advance">Receives a nonnegative frame delta, possibly zero. Return true to continue or false to complete.</param>
    /// <param name="cancelled">Called once on cancellation, never on normal completion.</param>
    /// <param name="options">Hidden elements pause by default. Use CancelWhenHidden or CancelOnFocusLost to cancel instead.</param>
    /// <returns>A lease to dispose when the behavior ends, or null if the owner cannot be registered.</returns>
    /// <remarks>Subscribe on the UI thread, even before renderer attachment. The callback never
    /// runs inline. Removing the owner, detaching the scene, disposing the lease or an exception
    /// from the callback cancels the subscription. For one frame, with no owner element, use <see cref="RequestAnimationFrame"/>.</remarks>
    /// <example>
    /// <code>
    /// public static System.IDisposable? FadeIn(DrawingScene scene, DrawingBorder item)
    /// {
    ///     // Add item to the scene before calling this method. Keep the returned lease.
    ///     double elapsed = 0;
    ///     return scene.SubscribeFrames(item, delta =>
    ///     {
    ///         elapsed += delta.TotalSeconds;
    ///         item.Opacity = System.Math.Min(1.0, elapsed / 0.25);
    ///         return item.Opacity != 1.0;
    ///     });
    /// }
    /// </code>
    /// </example>
    public IDisposable? SubscribeFrames(IDrawingElement owner, Func<TimeSpan, bool> advance,
        Action? cancelled = null, DrawingFrameOptions options = DrawingFrameOptions.None)
    {
        if (owner is null) throw new ArgumentNullException(nameof(owner));
        if (advance is null) throw new ArgumentNullException(nameof(advance));
        if ((options & ~(DrawingFrameOptions.CancelOnFocusLost | DrawingFrameOptions.CancelWhenHidden)) != 0)
            throw new ArgumentOutOfRangeException(nameof(options));
        if (_cancellingFrameParticipants || !FrameOwnerState(owner, out var visible) ||
            !visible && (options & DrawingFrameOptions.CancelWhenHidden) != 0) return null;
        var entry = new FrameParticipant(this, owner, advance, cancelled, options);
        _frameParticipants.Add(entry);
        try { if (visible) { RecordDamage(owner); RequestContinuationFrame(); } }
        catch { entry.Dispose(); throw; }
        return entry;
    }

    // Visual ownership, not a control catalogue or a requirement to inherit DrawingElement.
    private bool FrameOwnerState(IDrawingElement owner, out bool visible)
    {
        visible = true;
        for (IDrawingElement? node = owner; node is not null; node = node.VisualParent)
        {
            if (node.IsDisposed) return false;
            visible &= node.IsVisible;
            if (ReferenceEquals(node, this)) return true;
        }
        return false;
    }

    internal void AdvanceFrameParticipants(TimeSpan delta)
    {
        if (_advancingFrameParticipants) throw new InvalidOperationException("Frame callbacks cannot be reentered.");
        if (_frameParticipants.Count == 0) return;
        var snapshot = _frameParticipants.ToArray();
        delta = delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
        var notifications = new DrawingNotificationBatch();
        _advancingFrameParticipants = true;
        try
        {
            foreach (var entry in snapshot)
                notifications.Run((Entry: entry, Delta: delta), static work => work.Entry.Advance(work.Delta));
        }
        finally { _advancingFrameParticipants = false; }
        notifications.ThrowIfAny();
    }

    private void RequestParticipantFrames()
    {
        if (_frameParticipants.Count == 0) return;
        var notifications = new DrawingNotificationBatch();
        foreach (var entry in _frameParticipants.ToArray()) notifications.Run(entry, static participant => participant.RequestFrame());
        notifications.ThrowIfAny();
    }

    private void CancelFrameParticipants(bool focusLost = false, bool detaching = false)
    {
        var notifications = new DrawingNotificationBatch();
        if (!focusLost && !(detaching && _frameRequestsAwaitSurface)) CancelAnimationFrames();
        var cancelling = _cancellingFrameParticipants; _cancellingFrameParticipants = true;
        try
        {
            foreach (var entry in _frameParticipants.ToArray())
                if (!focusLost || (entry.Options & DrawingFrameOptions.CancelOnFocusLost) != 0)
                    notifications.Dispose(entry);
        }
        finally { _cancellingFrameParticipants = cancelling; }
        notifications.ThrowIfAny();
    }

    private sealed class FrameParticipant : IDisposable
    {
        private DrawingScene? _scene;
        private IDrawingElement? _owner;
        private Func<TimeSpan, bool>? _advance;
        private Action? _cancelled;
        internal DrawingFrameOptions Options { get; }
        internal FrameParticipant(DrawingScene scene, IDrawingElement owner, Func<TimeSpan, bool> advance,
            Action? cancelled, DrawingFrameOptions options)
        {
            _scene = scene; _owner = owner; _advance = advance; _cancelled = cancelled; Options = options;
            owner.AncestryChanged += OwnerChanged; owner.Disposed += OwnerChanged;
            if (owner is IDrawingRootAware aware) aware.VisualRootChanged += OwnerRootChanged;
        }
        private void OwnerRootChanged(object? sender, DrawingRootChangedEventArgs e)
        { if (e.OldRoot is not null && !ReferenceEquals(e.OldRoot, e.NewRoot)) Dispose(); }
        private void OwnerChanged(object? sender, EventArgs e)
        { if (_scene is { } scene && _owner is { } owner && !scene.FrameOwnerState(owner, out _)) Dispose(); }
        private bool CanAdvance()
        {
            if (_scene is not { } scene || _owner is not { } owner) return false;
            if (!scene.FrameOwnerState(owner, out var visible) ||
                !visible && (Options & DrawingFrameOptions.CancelWhenHidden) != 0)
            { Dispose(); return false; }
            return visible;
        }
        internal void Advance(TimeSpan delta)
        {
            if (!CanAdvance()) return;
            try { if (!_advance!(delta)) Complete(); }
            catch (Exception error)
            {
                // Cancellation failure must not hide the original callback error or strand peers.
                var notifications = new DrawingNotificationBatch();
                notifications.Run(() => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw());
                notifications.Dispose(this); notifications.ThrowIfAny();
            }
        }
        internal void RequestFrame()
        { if (CanAdvance() && _scene is { } scene && _owner is { } owner) { scene.RecordDamage(owner); scene.RequestContinuationFrame(); } }
        private Action? Release()
        {
            var scene = _scene; var owner = _owner;
            _scene = null; _owner = null; _advance = null;
            var cancel = _cancelled; _cancelled = null;
            if (owner is not null) { owner.AncestryChanged -= OwnerChanged; owner.Disposed -= OwnerChanged; }
            if (owner is IDrawingRootAware aware) aware.VisualRootChanged -= OwnerRootChanged;
            scene?._frameParticipants.Remove(this);
            return cancel;
        }
        private void Complete() => Release();
        public void Dispose() => Release()?.Invoke();
    }
}
