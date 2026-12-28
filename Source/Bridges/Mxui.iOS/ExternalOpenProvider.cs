using Foundation;
using UIKit;
namespace MicroSugar.Mxui.iOS;
public sealed class ExternalOpenProvider : ExternalOpenProviderBase
{
    // Document presentation/sharing needs an owner and must not be disguised as a global URL opener.
    public override ExternalOpenCapabilities Capabilities => ExternalOpenCapabilities.Uri;
    protected override async Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken)
    {
        using var url = new NSUrl(request.Target);
        var accepted = await UIApplication.SharedApplication.OpenUrlAsync(url, new UIApplicationOpenUrlOptions());
        return new(accepted ? ExternalOpenStatus.Accepted : ExternalOpenStatus.NoHandler);
    }
}
