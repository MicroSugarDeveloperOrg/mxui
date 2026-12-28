using AppKit;
using Foundation;
using System.IO;
namespace MicroSugar.Mxui.macOS;
public sealed class ExternalOpenProvider : ExternalOpenProviderBase
{
    public override ExternalOpenCapabilities Capabilities => ExternalOpenCapabilities.Uri | ExternalOpenCapabilities.File | ExternalOpenCapabilities.Folder;
    protected override Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken)
    {
        if (request.Kind != ExternalOpenKind.Uri && !Path.IsPathFullyQualified(request.Target))
            return Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.Failed, "A fully qualified local path is required."));
        using var url = request.Kind == ExternalOpenKind.Uri ? new NSUrl(request.Target) : NSUrl.FromFilename(request.Target);
        return Task.FromResult(new ExternalOpenResult(NSWorkspace.SharedWorkspace.OpenUrl(url) ? ExternalOpenStatus.Accepted : ExternalOpenStatus.NoHandler));
    }
}
