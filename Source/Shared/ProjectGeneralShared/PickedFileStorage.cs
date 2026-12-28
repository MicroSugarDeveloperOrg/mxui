using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MicroSugar.Mxui;

/// <summary>桥内复用的流提交实现；只由获得 Save 授权的 Handler 接线。</summary>
internal static class PickedFileStorage
{
    internal const string BookmarkProviderId = "Mxui.LocalPath.v1";
    internal static bool IsFullyQualifiedPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)) return path[0] == '/';
        return path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && path[2] is '/' or '\\' ||
            path.Length >= 3 && (path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal));
    }
    internal static PickedFileStorageAccess CreateAccess(string path, bool directory, bool writable)
        => new(directory ? new LocalDirectory(path) : null, token =>
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult<PickedFileBookmark?>(new(BookmarkProviderId, (directory ? "D" : "F") + (writable ? "W" : "R") +
                Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(System.IO.Path.GetFullPath(path)))));
        }, writable && !directory ? (source, token) => SavePathAtomicallyAsync(path, source, token) : null, CreateWatch(path, directory));
    private static Func<Action, IDisposable>? CreateWatch(string path, bool directory)
    {
#if NET5_0_OR_GREATER
        if (OperatingSystem.IsBrowser()) return null;
#endif
        return changed => new LocalWatch(path, directory, changed);
    }
    internal static PickedFile? Restore(PickedFileBookmark bookmark)
    {
        if (bookmark.ProviderId != BookmarkProviderId || bookmark.Data.Length < 3 || bookmark.Data.Length > 65536 ||
            bookmark.Data[0] is not ('D' or 'F') || bookmark.Data[1] is not ('W' or 'R')) return null;
        var path = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(bookmark.Data.Substring(2)));
        if (!IsFullyQualifiedPath(path)) return null;
        var directory = bookmark.Data[0] == 'D'; var writable = bookmark.Data[1] == 'W';
        if (directory ? !Directory.Exists(path) : !File.Exists(path) && !writable) return null;
        return CreatePath(path, directory, writable);
    }
    internal static PickedFile CreatePath(string path, bool directory, bool writable)
        => new(path, System.IO.Path.GetFileName(path), directory || !File.Exists(path) ? null : new FileInfo(path).Length, null,
            () => { try { return Task.FromResult<Stream?>(directory ? null : File.OpenRead(path)); } catch { return Task.FromResult<Stream?>(null); } },
            writable && !directory ? (source, token) => SavePathAsync(path, source, token) : null, CreateAccess(path, directory, writable));
    // Created only by the already-authorized local picker/bookmark provider. No content is read via the watcher.
    sealed class LocalWatch : IDisposable
    {
        readonly FileSystemWatcher _watcher;
        internal LocalWatch(string path,bool directory,Action changed)
        {
#if NET5_0_OR_GREATER
            if (OperatingSystem.IsBrowser()) throw new PlatformNotSupportedException("Browser file grants cannot watch OS paths.");
#endif
            _watcher=new FileSystemWatcher(directory?path:System.IO.Path.GetDirectoryName(path)!,directory?"*":System.IO.Path.GetFileName(path))
            {IncludeSubdirectories=directory,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size|NotifyFilters.Security};
            void Hint(){try{changed();}catch{}}
            _watcher.Changed+=(_,_)=>Hint();_watcher.Created+=(_,_)=>Hint();_watcher.Deleted+=(_,_)=>Hint();_watcher.Renamed+=(_,_)=>Hint();_watcher.Error+=(_,_)=>Hint();
            try{_watcher.EnableRaisingEvents=true;}catch{_watcher.Dispose();throw;}
        }
        public void Dispose()=>_watcher.Dispose();
    }
    sealed class LocalDirectory(string path) : IPickedDirectory
    {
        public Task<IReadOnlyList<PickedFile>> GetItemsAsync(CancellationToken cancellationToken = default)
            => Task.Run<IReadOnlyList<PickedFile>>(() =>
            {
                var items = new List<PickedFile>();
                foreach (var child in Directory.EnumerateFileSystemEntries(path))
                { cancellationToken.ThrowIfCancellationRequested(); items.Add(CreatePath(child, Directory.Exists(child), true)); }
                return items.AsReadOnly();
            }, cancellationToken);
    }
    internal static Task<PickedFileSaveStatus> SavePathAtomicallyAsync(string path, Stream source, CancellationToken token)
        => Task.Run(async () =>
        {
            token.ThrowIfCancellationRequested();
            var full = System.IO.Path.GetFullPath(path);
            var temporary = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(full)!, ".mxui-save-" + Guid.NewGuid().ToString("N"));
            Exception? failure = null;
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
                { await source.CopyToAsync(output, 81920, token).ConfigureAwait(false); await output.FlushAsync(token).ConfigureAwait(false); }
                token.ThrowIfCancellationRequested();
                // Same-directory commit; no delete-and-recreate fallback. Replacement preserves the original on failure.
                if (File.Exists(full)) File.Replace(temporary, full, null); else File.Move(temporary, full);
                return PickedFileSaveStatus.Saved;
            }
            catch (Exception error) { failure = error; throw; }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (Exception) when (failure is not null) { }
            }
        }, token);
    internal static Task<PickedFileSaveStatus> SavePathAsync(string path, Stream source, CancellationToken token)
        => SaveStreamAsync(() => new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None,
            81920, FileOptions.Asynchronous), source, token);

    internal static Task<PickedFileSaveStatus> SaveStreamAsync(Func<Stream?> open, Stream source, CancellationToken token)
        => Task.Run(async () =>
        {
            token.ThrowIfCancellationRequested();
            // 原生打开流也可能阻塞（如 Android 云端 provider），不在 UI 线程上执行。
            var target = open() ?? throw new IOException("The save target could not be opened.");
            Exception? failure = null;
            try
            {
                await source.CopyToAsync(target, 81920, token).ConfigureAwait(false);
                await target.FlushAsync(token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
            }
            catch (Exception error) { failure = error; throw; }
            finally
            {
                try { target.Dispose(); }
                catch (Exception) when (failure is not null) { } // 清理失败不得遮盖原始读写异常。
            }
            // Close 的异常也必须传播到 PickedFile 的 Failed 结果，不能提前报成功。
            return PickedFileSaveStatus.Saved;
        }, token);
}
