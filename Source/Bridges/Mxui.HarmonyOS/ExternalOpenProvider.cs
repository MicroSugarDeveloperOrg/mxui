using System.Text;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS <see cref="IExternalOpenProvider"/> dispatching URI handoff requests to
/// <see cref="MxuiOhosHostApiV1.ExternalOpenUri"/> (ArkTS <c>context.openLink</c>).
/// Degrades gracefully to <see cref="ExternalOpenStatus.Unavailable"/> when the host API is absent.
/// </summary>
public sealed unsafe class ExternalOpenProvider : ExternalOpenProviderBase
{
    public override ExternalOpenCapabilities Capabilities => ExternalOpenCapabilities.Uri;

    protected override Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken)
    {
        if (!HarmonyOSContext.HasHostApi || HarmonyOSContext.HostApi.ExternalOpenUri is null)
            return Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.Unavailable, "HarmonyOS host API unavailable."));

        byte[] utf8 = Encoding.UTF8.GetBytes(request.Target + "\0");
        int rc;
        fixed (byte* ptr = utf8)
        {
            rc = HarmonyOSContext.HostApi.ExternalOpenUri(ptr);
        }

        ExternalOpenStatus status = rc switch
        {
            0 => ExternalOpenStatus.Accepted,
            -1 => ExternalOpenStatus.Unavailable,
            -2 => ExternalOpenStatus.NoHandler,
            -3 => ExternalOpenStatus.Denied,
            _ => ExternalOpenStatus.Failed,
        };
        return Task.FromResult(new ExternalOpenResult(status));
    }
}
