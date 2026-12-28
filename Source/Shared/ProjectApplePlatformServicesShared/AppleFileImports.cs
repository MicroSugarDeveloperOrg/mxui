using Foundation;
using System.IO;
#if IOS
namespace MicroSugar.Mxui.iOS;
#else
namespace MicroSugar.Mxui.macOS;
#endif

internal static class AppleFileImports
{
    /// <summary>Use the completion-handler API: NSItemProvider deletes its temporary
    /// representation after this callback, so Task&lt;NSUrl&gt; is not a safe hand-off.</summary>
    internal static Task<ImportedFile?> FromProviderAsync(NSItemProvider provider, CancellationToken token = default,
        long maximumBytes = 67108864, BatchBudget? budget = null)
    {
        var completion = new TaskCompletionSource<ImportedFile?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // A named .txt promise is a file; selected text without a file name stays in the MIME channel.
            var name = provider.SuggestedName;
            var named = name?.Contains('.') == true;
            var type = provider.RegisteredTypeIdentifiers.FirstOrDefault(value => value is not ("public.file-url" or "public.url") &&
                !value.Contains("microsugar") && (named || value is not ("public.text" or "public.plain-text" or "public.utf8-plain-text" or "public.html" or "public.rtf" or "public.data" or "public.content")) && provider.HasItemConformingTo(value));
            if (type is null || token.IsCancellationRequested)
                return Task.FromResult<ImportedFile?>(null);

            provider.LoadFileRepresentation(type, (url, error) =>
            {
                ImportedFile? file = null; Exception? failure = null;
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (error is not null || url?.Path is not { } path || !url.IsFileUrl) throw new IOException("File provider could not supply its temporary representation.");
                    using var source = File.OpenRead(path);
                    var fileName = name ?? url.LastPathComponent ?? "file";
                    file = budget is null
                        ? VirtualFileImport.Capture(fileName, source, maximumBytes, cancellationToken: token)
                        : budget.Capture(fileName, source, maximumBytes, token);
                    token.ThrowIfCancellationRequested();
                }
                catch (Exception exception) { file?.Dispose(); file = null; failure = exception; }
                finally { if (failure is not null) completion.TrySetException(failure); else completion.TrySetResult(file); }
            });
        }
        catch (Exception error) { completion.TrySetException(error); }
        return completion.Task;
    }
    // Start all provider requests in the native drop callback and serialize temporary copies
    // so concurrent completions share the same storage limit.
    internal sealed class BatchBudget(long maximumBytes)
    {
        private readonly object _gate = new();
        private long _remaining = maximumBytes;

        internal ImportedFile Capture(string name, Stream source, long maximumBytes, CancellationToken token)
        {
            lock (_gate)
            {
                var file = VirtualFileImport.Capture(name, source, Math.Min(maximumBytes, _remaining), cancellationToken: token);
                _remaining -= file.Length ?? 0;
                return file;
            }
        }
    }

    internal static ImportedFile FromUrl(NSUrl url)
    {
        var uri = new Uri(url.AbsoluteString!);
        if (!url.IsFileUrl) return FileImportBatch.FromUri(uri);
        var owned = (NSUrl)url.Copy();
        try
        {
            var path = owned.Path ?? throw new FormatException("File URL has no local path.");
            var access = PickedFileBookmarkProvider.CreateAccess(owned, false, false);
            return new(string.IsNullOrEmpty(owned.LastPathComponent) ? path : owned.LastPathComponent, uri, path,
                openReadAsync: token => Task.Run<Stream?>(() =>
                {
                    token.ThrowIfCancellationRequested(); var started = owned.StartAccessingSecurityScopedResource();
                    try { return new SecurityScopedStream(File.OpenRead(path), () => { if (started) owned.StopAccessingSecurityScopedResource(); }); }
                    catch { if (started) owned.StopAccessingSecurityScopedResource(); throw; }
                }, token), persistReadAccessAsync: access.PersistAsync, lease: owned);
        }
        catch { owned.Dispose(); throw; }
    }
}
