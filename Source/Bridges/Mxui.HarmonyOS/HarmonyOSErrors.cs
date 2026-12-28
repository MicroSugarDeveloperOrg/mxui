using System.Runtime.CompilerServices;
using System.Text;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>Where exceptions go that must not cross a native callback.</summary>
public static unsafe class HarmonyOSErrors
{
    private static readonly MxuiDispatcher Dispatcher = new();
    [ThreadStatic] private static bool _reporting;

    /// <summary>Logs an exception that a system callback raised and hands it to the application's <c>OnError</c> on the
    /// UI thread. Never throws.</summary>
    public static void Report(Exception error, [CallerMemberName] string source = "")
    {
        Log(error, source);
        if (HarmonyOSContext.ShutdownCallbacks?.OnError is not { } handler) return;
        try
        {
            if (HarmonyOSContext.HasHostApi && Dispatcher.IsInvokeRequired) Dispatcher.Invoke(() => Deliver(handler, error));
            else Deliver(handler, error);
        }
        catch (Exception failure) { Log(failure, source); }
    }

    private static void Deliver(Action<Exception> handler, Exception error)
    {
        // OnError may itself enter a callback that fails.
        if (_reporting) return;
        _reporting = true;
        try { handler(error); }
        catch (Exception failure) { Log(failure, "OnError"); }
        finally { _reporting = false; }
    }

    /// <summary>Logs a failure that the caller already answers, by an empty result or because nothing depends on it.
    /// Never throws.</summary>
    public static void Log(Exception error, [CallerMemberName] string source = "")
    {
        // Requests are canceled whenever their view or window goes.
        if (error is OperationCanceledException) return;
        try
        {
            if (!HarmonyOSContext.HasHostApi || HarmonyOSContext.HostApi.LogMessage is null) return;
            fixed (byte* tag = "Mxui\0"u8)
            fixed (byte* message = Encoding.UTF8.GetBytes($"{source}: {error}\0"))
                HarmonyOSContext.HostApi.LogMessage(3, tag, message);
        }
        catch (Exception) { /* Logging is the last resort. */ }
    }
}
