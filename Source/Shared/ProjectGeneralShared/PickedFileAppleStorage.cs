using Foundation;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MicroSugar.Mxui;

/// <summary>Apple 桥的 Save 授权提交：安全作用域与文件协调都在操作结束时释放。</summary>
internal static class PickedFileAppleStorage
{
    internal static Task<PickedFileSaveStatus> SaveAsync(NSUrl url, Stream source, CancellationToken token)
        => Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            var started = url.StartAccessingSecurityScopedResource();
            try
            {
                using var coordinator = new NSFileCoordinator();
                Exception? failure = null;
                var completed = false;
                coordinator.CoordinateWrite(url, NSFileCoordinatorWritingOptions.ForReplacing, out var error, target =>
                {
                    // 不允许 managed 异常跨越 ObjC 回调边界。
                    try
                    {
                        token.ThrowIfCancellationRequested();
                        var path = target.Path ?? throw new IOException("The coordinated URL has no local path.");
                        using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            source.CopyToAsync(output, 81920, token).ConfigureAwait(false).GetAwaiter().GetResult();
                            output.Flush();
                            token.ThrowIfCancellationRequested();
                        }
                        completed = true;
                    }
                    catch (Exception exception) { failure = exception; }
                });
                using (error)
                {
                    if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                    if (error is not null) throw new IOException(error.LocalizedDescription);
                    if (!completed) throw new IOException("File coordination did not execute the save operation.");
                }
                return PickedFileSaveStatus.Saved;
            }
            finally
            {
                if (started) url.StopAccessingSecurityScopedResource();
            }
        }, token);
}
