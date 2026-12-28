using System.ComponentModel;
using System.Diagnostics;
using System.IO;
namespace MicroSugar.Mxui.WinForms;
public sealed class ExternalOpenProvider : ExternalOpenProviderBase
{
    public override ExternalOpenCapabilities Capabilities => ExternalOpenCapabilities.Uri | ExternalOpenCapabilities.File | ExternalOpenCapabilities.Folder;
    protected override Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken)
    {
        if (request.Kind != ExternalOpenKind.Uri && !Path.IsPathFullyQualified(request.Target))
            return Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.Failed, "A fully qualified local path is required."));
        try
        {
            using var process = Process.Start(new ProcessStartInfo(request.Target) { UseShellExecute = true, Verb = "open" });
            return Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.Accepted));
        }
        catch (Win32Exception error)
        { return Task.FromResult(new ExternalOpenResult(error.NativeErrorCode == 5 ? ExternalOpenStatus.Denied :
            error.NativeErrorCode is 31 or 1155 ? ExternalOpenStatus.NoHandler : ExternalOpenStatus.Failed, error.Message)); }
    }
}
