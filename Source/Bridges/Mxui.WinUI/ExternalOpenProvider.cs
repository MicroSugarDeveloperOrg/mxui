using System.IO;
using Windows.Storage;
using Windows.System;
namespace MicroSugar.Mxui.WinUI;
public sealed class ExternalOpenProvider : ExternalOpenProviderBase
{
    public override ExternalOpenCapabilities Capabilities => ExternalOpenCapabilities.Uri | ExternalOpenCapabilities.File | ExternalOpenCapabilities.Folder;
    protected override async Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken)
    {
        if (request.Kind != ExternalOpenKind.Uri && !Path.IsPathFullyQualified(request.Target))
            return new(ExternalOpenStatus.Failed, "A fully qualified local path is required.");
        bool accepted;
        switch (request.Kind)
        {
            case ExternalOpenKind.File:
                var file = await StorageFile.GetFileFromPathAsync(request.Target);
                cancellationToken.ThrowIfCancellationRequested();
                accepted = await Launcher.LaunchFileAsync(file); break;
            case ExternalOpenKind.Folder:
                var folder = await StorageFolder.GetFolderFromPathAsync(request.Target);
                cancellationToken.ThrowIfCancellationRequested();
                accepted = await Launcher.LaunchFolderAsync(folder); break;
            default: accepted = await Launcher.LaunchUriAsync(new System.Uri(request.Target)); break;
        }
        return new(accepted ? ExternalOpenStatus.Accepted : ExternalOpenStatus.NoHandler);
    }
}
