namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>Named requests to the ArkTS host for system services that have no NDK API. The host sets
/// <see cref="Send"/> when it attaches; optional bridges share this channel instead of adding ABI entries.</summary>
public static class HarmonyOSHostCommands
{
    /// <summary>Arguments are the command, the request identity (zero without a reply) and its payload.
    /// Returns zero when the host accepted the command.</summary>
    public static Func<string, long, string, int>? Send { get; set; }

    internal static bool Post(string command, string payload)
        => Send?.Invoke(command, 0, payload) == 0;

    /// <summary>Completes with the host reply. Throws when no host supports the command.</summary>
    public static async Task<HarmonyOSAsyncResponse> RequestAsync(string command, string payload, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var (id, task) = HarmonyOSAsyncRequests.Create();
        int accepted = -1;
        try { accepted = Send?.Invoke(command, id, payload) ?? -1; }
        finally { if (accepted != 0) HarmonyOSAsyncRequests.Cancel(id); }
        if (accepted != 0) throw new NotSupportedException($"The HarmonyOS host does not support '{command}'.");
        using var registration = token.Register(static state => HarmonyOSAsyncRequests.Cancel((long)state!), id);
        var response = await task.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return response;
    }
}
