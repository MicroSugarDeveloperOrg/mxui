using Android.Content;
namespace MicroSugar.Mxui.Android;
public sealed class ExternalOpenProvider : ExternalOpenProviderBase
{
    public override ExternalOpenCapabilities Capabilities => ExternalOpenCapabilities.Uri | ExternalOpenCapabilities.File;
    protected override Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken)
    {
        var activity = AndroidContext.CurrentActivity;
        if (activity is null || activity.IsFinishing || activity.IsDestroyed)
            return Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.Unavailable));
        using var uri = global::Android.Net.Uri.Parse(request.Target);
        if (request.Kind == ExternalOpenKind.File && uri?.Scheme != "content")
            return Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.Unsupported, "Use a granted content URI; raw file paths are not shared."));
        using var intent = new Intent(Intent.ActionView);
        if (request.Kind == ExternalOpenKind.File)
        { intent.SetDataAndType(uri, request.ContentType ?? activity.ContentResolver?.GetType(uri!) ?? "*/*"); intent.AddFlags(ActivityFlags.GrantReadUriPermission); }
        else intent.SetData(uri);
        try { activity.StartActivity(intent); return Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.Accepted)); }
        catch (ActivityNotFoundException error) { return Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.NoHandler, error.Message)); }
        catch (Java.Lang.SecurityException error) { return Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.Denied, error.Message)); }
    }
}
