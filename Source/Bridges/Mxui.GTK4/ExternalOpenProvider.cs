namespace MicroSugar.Mxui.GTK4;
public sealed class ExternalOpenProvider : ExternalOpenProviderBase
{
    public override ExternalOpenCapabilities Capabilities => ExternalOpenCapabilities.Uri | ExternalOpenCapabilities.File | ExternalOpenCapabilities.Folder;
    protected override Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken)
        => Task.FromResult(PlatformState.GtkExternalOpen.Open(request));
}
