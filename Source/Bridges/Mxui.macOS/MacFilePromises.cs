using AppKit;
using Foundation;
using System.IO;

namespace MicroSugar.Mxui.macOS;

internal static class MacFilePromises
{
    internal static bool Contains(NSPasteboard pasteboard) => (pasteboard.Types ?? Array.Empty<string>()).Intersect(NSFilePromiseReceiver.ReadableDraggedTypes).Any();
    internal static async Task<FileImportBatch?> ReadAsync(NSPasteboard pasteboard, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var objects = pasteboard.ReadObjectsForClasses(new[] { new ObjCRuntime.Class(typeof(NSFilePromiseReceiver)) }, null) ?? Array.Empty<NSObject>();
        var receivers = objects.OfType<NSFilePromiseReceiver>().ToArray();
        var files = new List<ImportedFile>();
        var folder = Path.Combine(Path.GetTempPath(), "mxui-promise-" + Guid.NewGuid().ToString("N"));
        try
        {
            var count = receivers.Sum(receiver => receiver.FileNames.Length);
            if (count == 0) return null;
            if (count > TransferUriList.MaximumItems) throw new FormatException("Too many file promises.");
            Directory.CreateDirectory(folder);
            using var destination = NSUrl.FromFilename(folder);
            using var options = new NSDictionary();
            using var queue = new NSOperationQueue { MaxConcurrentOperationCount = 1 };
            var pending = count; var failed = false; long remaining = 268435456;
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            foreach (var receiver in receivers)
            {
                try
                {
                    receiver.ReceivePromisedFiles(destination, options, queue, (url, error) =>
                    {
                        try
                        {
                            token.ThrowIfCancellationRequested();
                            if (error is not null || url?.Path is not { } path || !url.IsFileUrl) { failed = true; return; }
                            var full = Path.GetFullPath(path);
                            if (!full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new IOException("Promise escaped its destination.");
                            using var source = File.OpenRead(full);
                            var file = VirtualFileImport.Capture(url.LastPathComponent ?? "file", source, Math.Min(67108864, remaining), cancellationToken: token);
                            files.Add(file); remaining -= file.Length ?? 0;
                        }
                        catch { failed = true; }
                        finally { if (Interlocked.Decrement(ref pending) == 0) completion.TrySetResult(true); }
                    });
                }
                catch { failed = true; if (Interlocked.Add(ref pending, -receiver.FileNames.Length) == 0) completion.TrySetResult(true); }
            }
            await completion.Task; token.ThrowIfCancellationRequested();
            return failed ? null : new(files);
        }
        finally
        {
            foreach (var file in files) file.Dispose();
            foreach (var item in objects) item.Dispose();
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
