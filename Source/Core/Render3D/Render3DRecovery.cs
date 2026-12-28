using System.Diagnostics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

public enum Render3DRecoveryStatus { Ready, Retiring, Recreating, Failed, Disposed }

/// <summary>Owner-thread recovery gate. Retirement is never synchronously waited on.
/// A timeout/fault never authorizes reuse, even if the device itself is lost.</summary>
public sealed class Render3DRecovery : IDisposable
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly int _maximumAttempts;
    private readonly TimeSpan _delay, _timeout;
    private readonly CancellationTokenSource _cancel = new();
    private Task _retirement = Task.CompletedTask;
    private long _stableSince;
    public Render3DRecoveryStatus Status { get; private set; }
    public Exception? Error { get; private set; }
    public int Attempts { get; private set; }
    public long Epoch { get; private set; }
    /// <summary>Only a wake-up signal. Always call TryResume on the graphics owner.</summary>
    public Task ReadyToRetry { get; private set; } = Task.CompletedTask;
    public Render3DRecovery(int maximumAttempts = 3, TimeSpan? retryDelay = null, TimeSpan? retirementTimeout = null)
    {
        _maximumAttempts = maximumAttempts; _delay = retryDelay ?? TimeSpan.FromMilliseconds(250);
        _timeout = retirementTimeout ?? TimeSpan.FromSeconds(30);
        if (maximumAttempts < 1 || _delay < TimeSpan.Zero || _timeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maximumAttempts));
    }
    public static bool CanRecover(Exception error)
    {
        if (error is AggregateException aggregate) return aggregate.InnerExceptions.Count != 0 && aggregate.InnerExceptions.All(CanRecover);
        if (error is GpuRenderingException) return true;
        if (unchecked((uint)error.HResult) is 0x887A0005 or 0x887A0006 or 0x887A0007 or 0x887A0020 or 0x8899000C) return true;
        return error.InnerException is { } inner && CanRecover(inner);
    }
    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Recovery belongs to the graphics owner thread.");
        if (Status == Render3DRecoveryStatus.Disposed) throw new ObjectDisposedException(nameof(Render3DRecovery));
    }
    public void Fail(Exception error, Task retirement, bool automatic)
    {
        Check(); if (error is null) throw new ArgumentNullException(nameof(error));
        if (retirement is null) throw new ArgumentNullException(nameof(retirement));
        _retirement = retirement; Error = error; _stableSince = 0; Epoch++;
        if (!automatic || Attempts >= _maximumAttempts)
        { Status = Render3DRecoveryStatus.Failed; ReadyToRetry = Task.CompletedTask; return; }
        Attempts++; Status = Render3DRecoveryStatus.Retiring;
        ReadyToRetry = WaitForRetirement(retirement, _delay, _timeout, _cancel.Token);
        // Observe even when the host closes before it can process the wake-up.
        _ = ReadyToRetry.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
    }
    private static async Task WaitForRetirement(Task retirement, TimeSpan delay, TimeSpan timeout, CancellationToken cancellation)
    {
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        {
            var expired = Task.Delay(timeout, deadline.Token);
            if (await Task.WhenAny(retirement, expired).ConfigureAwait(false) != retirement)
            {
                cancellation.ThrowIfCancellationRequested();
                throw new TimeoutException("GPU retirement timed out; old native resources remain isolated. No new producer was created.");
            }
            deadline.Cancel();
            await retirement.ConfigureAwait(false);
        }
        if (delay > TimeSpan.Zero) await Task.Delay(delay, cancellation).ConfigureAwait(false);
    }
    public bool TryResume()
    {
        Check();
        if (Status == Render3DRecoveryStatus.Failed) return false;
        if (Status != Render3DRecoveryStatus.Retiring) return true;
        if (!ReadyToRetry.IsCompleted) return false;
        try { ReadyToRetry.GetAwaiter().GetResult(); Status = Render3DRecoveryStatus.Recreating; return true; }
        catch (Exception error) { Error = new AggregateException("GPU recovery blocked by retirement.", Error!, error); Status = Render3DRecoveryStatus.Failed; return false; }
    }
    /// <summary>Explicit retry may renew the attempt budget only after safe retirement.</summary>
    public bool RequestRetry()
    {
        Check();
        if (!_retirement.IsCompletedSuccessfullyCompat()) return false;
        Epoch++; Attempts = 0; Error = null; _stableSince = 0;
        Status = Render3DRecoveryStatus.Recreating; return true;
    }
    public void Presented()
    {
        Check(); Status = Render3DRecoveryStatus.Ready; Error = null;
        var now = Stopwatch.GetTimestamp();
        if (_stableSince == 0) _stableSince = now;
        // One intermittent successful frame cannot enable an endless retry loop.
        if ((double)(now - _stableSince) / Stopwatch.Frequency >= 30) Attempts = 0;
    }
    public void Dispose()
    {
        if (Status == Render3DRecoveryStatus.Disposed) return; Check(); Epoch++;
        Status = Render3DRecoveryStatus.Disposed; _cancel.Cancel(); _cancel.Dispose();
    }
}

internal static class RecoveryTaskExtensions
{
    internal static bool IsCompletedSuccessfullyCompat(this Task task) => task.Status == TaskStatus.RanToCompletion;
}
