namespace MicroSugar.Mxui;

[Flags]
public enum ExternalOpenCapabilities { None = 0, Uri = 1, File = 2, Folder = 4 }
public enum ExternalOpenKind { Uri, File, Folder }
public enum ExternalOpenStatus { Accepted, Unsupported, Unavailable, Denied, NoHandler, UserActionRequired, Failed, Cancelled }
/// <summary>Accepted means OS handoff, not completion in the external app.</summary>
public readonly struct ExternalOpenResult(ExternalOpenStatus status, string? message = null)
{
    public ExternalOpenStatus Status { get; } = status;
    public string? Message { get; } = message;
    public bool IsAccepted => Status == ExternalOpenStatus.Accepted;
}
public sealed class ExternalOpenRequest
{
    public ExternalOpenKind Kind { get; }
    public string Target { get; }
    public string? ContentType { get; }
    public ExternalOpenRequest(ExternalOpenKind kind, string target, string? contentType = null)
    {
        if (kind < ExternalOpenKind.Uri || kind > ExternalOpenKind.Folder) throw new ArgumentOutOfRangeException(nameof(kind));
        if (string.IsNullOrWhiteSpace(target) || target.IndexOf('\0') >= 0) throw new ArgumentException("A target is required.", nameof(target));
        if (kind == ExternalOpenKind.Uri && (!System.Uri.TryCreate(target, UriKind.Absolute, out var uri) ||
            uri.IsFile || uri.Scheme is "javascript" or "data" or "vbscript"))
            throw new ArgumentException("An absolute external URI is required; use File/Folder for local paths.", nameof(target));
        Kind = kind; Target = target; ContentType = contentType;
    }
}
public interface IExternalOpen
{
    ExternalOpenCapabilities Capabilities { get; }
    /// <summary>UI thread only; browsers require a direct user action. Cancellation cannot undo OS handoff.</summary>
    Task<ExternalOpenResult> OpenAsync(ExternalOpenRequest request, CancellationToken cancellationToken = default);
}
public interface IExternalOpenProvider : IExternalOpen { }
public interface IExternalOpenHost { IExternalOpen ExternalOpen { get; } }
public static class ExternalOpenExtensions
{
    public static IExternalOpen GetExternalOpen(this IMxuiApplication app)
        => (app ?? throw new ArgumentNullException(nameof(app))) is IExternalOpenHost host ? host.ExternalOpen : Unsupported.Instance;
    internal sealed class Unsupported : ExternalOpenProviderBase
    {
        internal static readonly Unsupported Instance = new();
        public override ExternalOpenCapabilities Capabilities => ExternalOpenCapabilities.None;
        protected override Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new ExternalOpenResult(ExternalOpenStatus.Unsupported));
    }
}
/// <summary>Constructors must not acquire native resources. Capability is not permission or handler availability.</summary>
public abstract class ExternalOpenProviderBase : IExternalOpenProvider
{
    public abstract ExternalOpenCapabilities Capabilities { get; }
    public async Task<ExternalOpenResult> OpenAsync(ExternalOpenRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (cancellationToken.IsCancellationRequested) return new(ExternalOpenStatus.Cancelled);
        if ((Capabilities & (ExternalOpenCapabilities)(1 << (int)request.Kind)) == 0) return new(ExternalOpenStatus.Unsupported);
        try { return await OpenCoreAsync(request, cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return new(ExternalOpenStatus.Cancelled); }
        catch (UnauthorizedAccessException error) { return new(ExternalOpenStatus.Denied, error.Message); }
        catch (Exception error) { return new(ExternalOpenStatus.Failed, error.Message); }
    }
    protected abstract Task<ExternalOpenResult> OpenCoreAsync(ExternalOpenRequest request, CancellationToken cancellationToken);
}
