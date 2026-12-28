using System.Runtime.InteropServices.JavaScript;
namespace MicroSugar.Mxui.Wasm;
public sealed partial class ExternalOpenProvider : ExternalOpenProviderBase, IApplicationInitializationProvider
{
    public override ExternalOpenCapabilities Capabilities => ExternalOpenCapabilities.Uri;
    public IEnumerable<ApplicationInitialization> GetInitializations() => [WasmApplicationRegistration.CoreInitialization()];
    [JSImport("openExternalUri", "mxui")]
    private static partial int OpenUri(string target);
    protected override Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken)
        => Task.FromResult(new ExternalOpenResult((ExternalOpenStatus)OpenUri(request.Target)));
}
