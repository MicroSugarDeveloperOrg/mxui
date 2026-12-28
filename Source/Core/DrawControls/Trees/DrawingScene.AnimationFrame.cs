namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private int _frameThread;
    private Queue<AnimationFrameRequest>? _animationFrameRequests;
    private Queue<AnimationFrameRequest>? _dispatchingAnimationFrames;
    // The queue holds requests made without a surface that no frame has served yet. A failed attachment keeps them.
    private bool _frameRequestsAwaitSurface;

    /// <summary>Requests one callback on the UI thread before the next frame is painted. Without a surface, for example in
    /// Window.Shown on some platforms, the request waits and runs in order before the first frame after attachment.
    /// The elapsed time is the host frame timestamp. Requesting a frame does not invalidate pixels.
    /// Dispose the returned handle on any thread to cancel a callback that has not started.</summary>
    /// <param name="callback">Receives the frame timestamp, not the delta since the previous frame.</param>
    /// <returns>A cancellation handle for this request only.</returns>
    /// <remarks>A request made inside the callback runs on a later frame. For repeated work
    /// tied to an element, use <see cref="SubscribeFrames"/>: it needs an owner in this scene, returns null when
    /// that owner cannot be registered, and pauses while the owner is hidden. This method belongs to the scene alone. Unloading,
    /// detaching or disposing the scene cancels its pending requests; a scene that never gets a surface keeps
    /// them until it is disposed. Invalidate the affected visual if your callback changes state outside the property system.</remarks>
    /// <exception cref="InvalidOperationException">The caller is not on the UI thread, or the attached scene is unloaded.</exception>
    public IDisposable RequestAnimationFrame(Action<TimeSpan> callback)
    {
        if (callback is null) throw new ArgumentNullException(nameof(callback));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScene));
        if (_rendererAttached ? IsPresentationSuspended || Environment.CurrentManagedThreadId != _frameThread : !OnOwnerThread())
            throw new InvalidOperationException("Request an animation frame on the UI thread, not from an unloaded scene that is still attached.");

        var request = new AnimationFrameRequest(callback);
        var queue = _animationFrameRequests ??= new();
        queue.Enqueue(request);
        if (!_rendererAttached) _frameRequestsAwaitSurface = true;
        else if (queue.Count == 1)
        {
            try { RequestContinuationFrame(); }
            catch
            {
                request.Dispose();
                if (queue.Count != 0 && ReferenceEquals(queue.Peek(), request)) queue.Dequeue();
                throw;
            }
        }
        return request;
    }

    // No surface has fixed the frame thread yet: the thread that made the scene, or that of its application.
    private bool OnOwnerThread() => Animations.IsOwnerThread || Application?.Dispatcher is { IsInvokeRequired: false };

    /// <summary>The surface is attached: requests that waited for it get a frame of their own accord.</summary>
    private void RequestWaitingFrames()
    { if (_animationFrameRequests is { Count: > 0 }) RequestContinuationFrame(); }

    private sealed class AnimationFrameRequest(Action<TimeSpan> callback) : IDisposable
    {
        private Action<TimeSpan>? _callback = callback;
        public void Dispose() => System.Threading.Interlocked.Exchange(ref _callback, null);
        internal void Invoke(TimeSpan timestamp) => System.Threading.Interlocked.Exchange(ref _callback, null)?.Invoke(timestamp);
    }

    private void DispatchAnimationFrames(TimeSpan timestamp)
    {
        _frameRequestsAwaitSurface = false;
        if (_animationFrameRequests is not { Count: > 0 } batch) return;
        // New requests go into a different queue. Teardown can drain both queues during a callback.
        _animationFrameRequests = null;
        _dispatchingAnimationFrames = batch;
        var notifications = new DrawingNotificationBatch();
        try
        {
            while (batch.Count > 0)
                notifications.Run((Request: batch.Dequeue(), Time: timestamp), static item => item.Request.Invoke(item.Time));
        }
        finally
        {
            _dispatchingAnimationFrames = null;
            _animationFrameRequests ??= batch;
        }
        notifications.ThrowIfAny();
    }

    private void CancelAnimationFrames()
    {
        _frameRequestsAwaitSurface = false;
        while (_animationFrameRequests is { Count: > 0 } pending) pending.Dequeue().Dispose();
        while (_dispatchingAnimationFrames is { Count: > 0 } active) active.Dequeue().Dispose();
    }
}
