using System.Runtime.InteropServices;
using System.Text;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.HarmonyOS;

internal sealed class PickedFileBookmarkProvider : IPickedFileBookmarkProvider
{
    private const string Id = "HarmonyOS.FileShare.Read";
    public string ProviderId => Id;

    internal static bool IsDocument(string uri)
        => uri.StartsWith("file://docs/", StringComparison.Ordinal) &&
           !uri.Contains('\0') && !uri.Contains("%00", StringComparison.Ordinal) &&
           Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.IsFile &&
           parsed.Host == "docs" && parsed.Query.Length == 0 && parsed.Fragment.Length == 0;

    internal static PickedFile Create(string uri, bool requestRead, bool writable = false)
    {
        var name = uri[(Math.Max(uri.LastIndexOf('/'), uri.LastIndexOf('\\')) + 1)..];
        var access = requestRead && IsDocument(uri) && HarmonyOSContext.HasHostApi
            ? new PickedFileStorageAccess(persist: token => Task.Run(() =>
                token.IsCancellationRequested || !Grant(uri, persist: true) ? null : new PickedFileBookmark(Id, uri)))
            : null;
        return new PickedFile(uri, Uri.UnescapeDataString(name), null, null,
            () => Task.FromResult(Open(uri)),
            writable ? (source, token) => PickedFileStorage.SaveStreamAsync(() => OpenWrite(uri), source, token) : null,
            access);
    }

    public Task<PickedFile?> RestoreAsync(PickedFileBookmark bookmark, CancellationToken cancellationToken = default)
    {
        if (bookmark.ProviderId != Id || !IsDocument(bookmark.Data) || cancellationToken.IsCancellationRequested ||
            !HarmonyOSContext.HasHostApi) return Task.FromResult<PickedFile?>(null);
        return Task.Run(() =>
        {
            if (cancellationToken.IsCancellationRequested || !Grant(bookmark.Data, persist: false)) return null;
            using var stream = Open(bookmark.Data);
            return stream == null || cancellationToken.IsCancellationRequested ? null : Create(bookmark.Data, true);
        });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Policy
    {
        public nint Uri;
        public uint Length;
        public uint Mode;
    }

    private static unsafe bool Grant(string uri, bool persist)
    {
        var bytes = Encoding.UTF8.GetBytes(uri + "\0");
        fixed (byte* text = bytes)
        {
            Policy policy = new() { Uri = (nint)text, Length = (uint)bytes.Length - 1, Mode = 1 }; // READ_MODE
            nint errors = 0;
            uint count = 0;
            try
            {
                int rc = persist
                    ? Abi.OH_FileShare_PersistPermission((nint)(&policy), 1, (nint)(&errors), (nint)(&count))
                    : Abi.OH_FileShare_ActivatePermission((nint)(&policy), 1, (nint)(&errors), (nint)(&count));
                return rc == 0 && count == 0;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
            finally { if (errors != 0) Abi.OH_FileShare_ReleasePolicyErrorResult(errors, count); }
        }
    }

    // The drop grants read access to the URI for this process; there is no local path contract.
    internal static DragFile CreateDragFile(string uri)
        => new(DisplayName(uri), null, () => Open(uri) ?? throw new IOException("The dropped file is not readable."));

    /// <summary>A pasted file. Reading the clipboard grants access to it for this process.</summary>
    internal static ImportedFile CreateImport(string uri, Uri parsed)
        => new(DisplayName(uri) is { Length: > 0 } name ? name : uri, parsed,
            openReadAsync: parsed.IsFile ? token => Task.Run(() => Open(uri), token) : null);

    private static string DisplayName(string uri)
    {
        var end = uri.TrimEnd('/');
        return Uri.UnescapeDataString(end[(end.LastIndexOf('/') + 1)..]);
    }

    /// <summary>The URI other applications can open, or null when the system has none for the path.</summary>
    internal static unsafe string? GetUri(string path)
    {
        if (!HarmonyOSContext.HasHostApi) return null;
        var bytes = Encoding.UTF8.GetBytes(path + "\0");
        nint uri = 0;
        try
        {
            fixed (byte* text = bytes)
                return Abi.OH_FileUri_GetUriFromPath((nint)text, (uint)bytes.Length - 1, (nint)(&uri)) == 0 && uri != 0
                    ? Marshal.PtrToStringUTF8(uri) : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
        finally { NativeMemory.Free((void*)uri); }
    }

    internal static Stream? Open(string uri)
    {
        try
        {
            return ResolvePath(uri) is { } path && File.Exists(path) ? File.OpenRead(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    internal static Stream? OpenWrite(string uri)
        => ResolvePath(uri) is { } path
            ? new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous)
            : null;

    private static unsafe string? ResolvePath(string uri)
    {
        if (!uri.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            return uri;
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || !parsed.IsFile) return null;
        if (parsed.Host.Length == 0) return parsed.LocalPath;
        if (!HarmonyOSContext.HasHostApi) return null;
        var bytes = Encoding.UTF8.GetBytes(uri + "\0");
        nint path = 0;
        try
        {
            fixed (byte* text = bytes)
                return Abi.OH_FileUri_GetPathFromUri((nint)text, (uint)bytes.Length - 1, (nint)(&path)) == 0 && path != 0
                    ? Marshal.PtrToStringUTF8(path) : null;
        }
        finally { NativeMemory.Free((void*)path); }
    }
}
