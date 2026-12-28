using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MicroSugar.Mxui.Wasm;

/// <summary>分块传输真实内容；提交之前不下载，失败/取消总是释放 JS 缓存。</summary>
internal static class DownloadContentWriter
{
    internal static async Task<PickedFileSaveStatus> SaveAsync(Stream source, CancellationToken token,
        Func<int> begin, Action<int, byte[], int> append, Func<int, bool> commit, Action<int> abort)
    {
        token.ThrowIfCancellationRequested();
        var id = begin();
        Exception? failure = null;
        try
        {
            var buffer = new byte[81920];
            int count;
            while ((count = await source.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(true)) != 0)
            {
                token.ThrowIfCancellationRequested();
                append(id, buffer, count);
            }
            token.ThrowIfCancellationRequested();
            if (!commit(id)) throw new IOException("The download request could not be issued.");
            return PickedFileSaveStatus.DownloadRequested;
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            try { abort(id); }
            catch (Exception) when (failure is not null) { } // 清理异常不得遮盖原始失败。
        }
    }
}
