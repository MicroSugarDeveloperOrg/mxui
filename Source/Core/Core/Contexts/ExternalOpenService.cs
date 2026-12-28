namespace MicroSugar.Mxui.Contexts;

internal sealed class ExternalOpenService(Func<bool> invokeRequired) : IExternalOpen
{
    internal IExternalOpenProvider? Provider;
    internal bool Active;
    public ExternalOpenCapabilities Capabilities => Provider?.Capabilities ?? ExternalOpenCapabilities.None;
    public async Task<ExternalOpenResult> OpenAsync(ExternalOpenRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (cancellationToken.IsCancellationRequested) return new(ExternalOpenStatus.Cancelled);
        if (!Active) return new(ExternalOpenStatus.Unavailable);
        if (invokeRequired()) throw new InvalidOperationException("External opening requires the UI thread.");
        try
        {
            var result = await (Provider ?? ExternalOpenExtensions.Unsupported.Instance).OpenAsync(request, cancellationToken);
            return result.Status is >= ExternalOpenStatus.Accepted and <= ExternalOpenStatus.Cancelled ? result : new(ExternalOpenStatus.Failed, "Invalid provider result.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return new(ExternalOpenStatus.Cancelled); }
        catch (UnauthorizedAccessException error) { return new(ExternalOpenStatus.Denied, error.Message); }
        catch (Exception error) { return new(ExternalOpenStatus.Failed, error.Message); }
    }
}
