using System.IO;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK4;

public sealed partial class Gtk4ClipboardPlatform : IClipboardFileImportProvider, IClipboardFileExportProvider
{
    public bool CanPublishFiles => true;
    public Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default) => SetDataAsync(files.GetUriData(), cancellationToken);
    public async Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default)
    {
        try { var data = await GetDataAsync(new[] { TransferUriList.Format }, cancellationToken); return data is null ? null : NativeFileImports.UriList(data.GetText(TransferUriList.Format)); }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }
    public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var clipboard = ClipboardOrNull();
            return Task.FromResult(clipboard is not null && Gtk4ClipboardData.Write(clipboard.Handle.DangerousGetHandle(), data));
        }
        catch { return Task.FromResult(false); }
    }
    public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
        => ReadTargets(formats, cancellationToken, null);

    private Task<DataTransferPackage?> ReadTargets(IReadOnlyList<string> formats, CancellationToken cancellationToken, Action? ownerLost)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { return ClipboardOrNull() is { } clipboard ? Gtk4ClipboardData.ReadAsync(clipboard.Handle.DangerousGetHandle(), formats, cancellationToken, ownerLost: ownerLost) : Task.FromResult<DataTransferPackage?>(null); }
        catch { return Task.FromResult<DataTransferPackage?>(null); }
    }
}

// Stable async ABI for methods absent from GirCore 0.8.1. Each native operation
// owns its clipboard reference, cancellable, stream, callback handle and buffers.
internal static class Gtk4ClipboardData
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Ready(nint source, nint result, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Ref(nint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Release(nint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Union([In] nint[] providers, nuint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Set(nint clipboard, nint provider);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint New();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Start(nint clipboard, nint mime, int priority, nint cancellable, Ready callback, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Finish(nint clipboard, nint result, out nint mime, out nint error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Chunk(nint stream, nuint count, int priority, nint cancellable, Ready callback, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint ChunkFinish(nint stream, nint result, out nint error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint BytesData(nint bytes, out nuint size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Changed(nint source, nint data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nuint Connect(nint source, [MarshalAs(UnmanagedType.LPUTF8Str)] string signal, Changed callback, nint data, nint destroy, int flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Disconnect(nint source, nuint handler);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Contains(nint formats, [MarshalAs(UnmanagedType.LPUTF8Str)] string mime);
    private sealed class Api
    {
        private static nint Load(string windows, string linux, string apple) => NativeLibrary.Load(OperatingSystem.IsWindows() ? windows : OperatingSystem.IsMacOS() ? apple : linux);
        private static T Get<T>(nint module, string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module, name));
        private readonly nint _gtk = Load("libgtk-4-1.dll", "libgtk-4.so.1", "libgtk-4.1.dylib");
        private readonly nint _gio = Load("libgio-2.0-0.dll", "libgio-2.0.so.0", "libgio-2.0.0.dylib");
        private readonly nint _glib = Load("libglib-2.0-0.dll", "libglib-2.0.so.0", "libglib-2.0.0.dylib");
        private readonly nint _objects = Load("libgobject-2.0-0.dll", "libgobject-2.0.so.0", "libgobject-2.0.0.dylib");
        internal readonly Ref Content;
        internal readonly Ref Retain; internal readonly Release Unref, ErrorFree, BytesUnref, Cancel; internal readonly Union Combine; internal readonly Set Publish;
        internal readonly New NewCancellation; internal readonly Start Read, ReadDrop; internal readonly Finish End, EndDrop; internal readonly Chunk ReadChunk; internal readonly ChunkFinish EndChunk; internal readonly BytesData GetBytes;
        internal readonly Connect Watch; internal readonly Disconnect Unwatch; internal readonly Ref ClipboardFormats, DropFormats; internal readonly Contains HasFormat;
        internal Api()
        {
            Content = Get<Ref>(_gtk, "gdk_clipboard_get_content");
            Retain = Get<Ref>(_objects, "g_object_ref"); Unref = Get<Release>(_objects, "g_object_unref"); ErrorFree = Get<Release>(_glib, "g_error_free"); BytesUnref = Get<Release>(_glib, "g_bytes_unref");
            Combine = Get<Union>(_gtk, "gdk_content_provider_new_union"); Publish = Get<Set>(_gtk, "gdk_clipboard_set_content"); Read = Get<Start>(_gtk, "gdk_clipboard_read_async"); End = Get<Finish>(_gtk, "gdk_clipboard_read_finish");
            ReadDrop = Get<Start>(_gtk, "gdk_drop_read_async"); EndDrop = Get<Finish>(_gtk, "gdk_drop_read_finish");
            Watch = Get<Connect>(_objects, "g_signal_connect_data"); Unwatch = Get<Disconnect>(_objects, "g_signal_handler_disconnect"); ClipboardFormats = Get<Ref>(_gtk, "gdk_clipboard_get_formats"); DropFormats = Get<Ref>(_gtk, "gdk_drop_get_formats"); HasFormat = Get<Contains>(_gtk, "gdk_content_formats_contain_mime_type");
            NewCancellation = Get<New>(_gio, "g_cancellable_new"); Cancel = Get<Release>(_gio, "g_cancellable_cancel"); ReadChunk = Get<Chunk>(_gio, "g_input_stream_read_bytes_async"); EndChunk = Get<ChunkFinish>(_gio, "g_input_stream_read_bytes_finish"); GetBytes = Get<BytesData>(_glib, "g_bytes_get_data");
        }
    }
    private static readonly Lazy<Api> Native = new(() => new());
    internal static nint Content(nint clipboard) => Native.Value.Content(clipboard);
    internal static bool Publish(nint clipboard, nint content) => Native.Value.Publish(clipboard, content) != 0;
    internal static bool Write(nint clipboard, DataTransferPackage data)
    {
        using var provider = CreateProvider(data);
        return provider is not null && Native.Value.Publish(clipboard, provider.Handle.DangerousGetHandle()) != 0;
    }
    internal static Gdk.ContentProvider? CreateProvider(DataTransferPackage data)
    {
        if (data.Formats.Count == 0) return null;
        var providers = new List<Gdk.ContentProvider>(); nint union = 0;
        try
        {
            foreach (var format in data.Formats)
            {
                using var bytes = GLib.Bytes.New(data.GetBytes(format)!);
                providers.Add(Gdk.ContentProvider.NewForBytes(format == DataTransferPackage.Text ? "text/plain;charset=utf-8" : format, bytes));
            }
            // new_union consumes a reference to each child.
            var handles = providers.Select(provider => Native.Value.Retain(provider.Handle.DangerousGetHandle())).ToArray();
            union = Native.Value.Combine(handles, (nuint)handles.Length);
            if (union == 0) return null;
            var provider = Gdk.ContentProvider.NewFromPointer(union, ownsHandle: true); union = 0; return provider;
        }
        finally { if (union != 0) Native.Value.Unref(union); foreach (var provider in providers) provider.Dispose(); }
    }
    private static readonly Ready Opened = (source, result, data) => ((ReadOperation)GCHandle.FromIntPtr(data).Target!).Opened(source, result);
    private static readonly Ready Chunked = (source, result, data) => ((ReadOperation)GCHandle.FromIntPtr(data).Target!).Chunked(source, result);
    private static readonly Changed OwnerChanged = (_, data) => ((ReadOperation)GCHandle.FromIntPtr(data).Target!).Changed();
    internal static Task<DataTransferPackage?> ReadAsync(nint clipboard, IReadOnlyList<string> formats, CancellationToken token, bool drop = false, Action? ownerLost = null)
        => new ReadOperation(clipboard, formats, token, drop, ownerLost).Run();
    private sealed class ReadOperation
    {
        private readonly nint _clipboard, _cancel;
        private readonly string[] _formats;
        private nint _mimeString, _mimeVector;
        private readonly CancellationToken _token;
        private readonly bool _drop;
        private readonly Action? _ownerLost;
        private readonly CancellationTokenRegistration _registration;
        private readonly TaskCompletionSource<DataTransferPackage?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly MemoryStream _buffer = new(); private GCHandle _handle; private nint _stream; private int _index; private bool _done;
        private DataTransferPackage _package = DataTransferPackage.Empty; private bool _changed; private nuint _watch;
        internal ReadOperation(nint clipboard, IReadOnlyList<string> formats, CancellationToken token, bool drop, Action? ownerLost)
        {
            _drop = drop; _ownerLost = ownerLost;
            _formats = formats.Take(DataTransferPackage.MaximumFormats).Select(DataTransferPackage.NormalizeFormat).Distinct().ToArray();
            _token = token; _clipboard = Native.Value.Retain(clipboard); _cancel = Native.Value.NewCancellation();
            _registration = token.Register(() => Native.Value.Cancel(_cancel)); _handle = GCHandle.Alloc(this);
            if (!drop) _watch = Native.Value.Watch(_clipboard, "changed", OwnerChanged, GCHandle.ToIntPtr(_handle), 0, 0);
        }
        internal Task<DataTransferPackage?> Run() { Next(); return _completion.Task; }
        internal void Changed() { _changed = true; Native.Value.Cancel(_cancel); }
        private void Next()
        {
            if (_token.IsCancellationRequested || _changed || _index == _formats.Length) { Complete(_changed ? null : _package); return; }
            try
            {
                var format = _formats[_index++]; var offered = (_drop ? Native.Value.DropFormats : Native.Value.ClipboardFormats)(_clipboard);
                var native = format == DataTransferPackage.Text && Native.Value.HasFormat(offered, "text/plain;charset=utf-8") != 0 ? "text/plain;charset=utf-8" : format;
                if (Native.Value.HasFormat(offered, native) == 0) { Next(); return; }
                // char** is a NULL-terminated UTF-8 vector. LPArray/LPUTF8Str is not a
                // supported string-array marshalling pair (even when binding the delegate).
                // Keep both allocations until the native async opening callback returns ownership.
                _mimeString = Marshal.StringToCoTaskMemUTF8(native);
                _mimeVector = Marshal.AllocCoTaskMem(2 * IntPtr.Size);
                Marshal.WriteIntPtr(_mimeVector, 0, _mimeString);
                Marshal.WriteIntPtr(_mimeVector, IntPtr.Size, 0);
                (_drop ? Native.Value.ReadDrop : Native.Value.Read)(_clipboard, _mimeVector, 0, _cancel, Gtk4ClipboardData.Opened, GCHandle.ToIntPtr(_handle));
            }
            catch { Complete(null); }
        }
        private void FreeMime()
        {
            Marshal.FreeCoTaskMem(_mimeVector); Marshal.FreeCoTaskMem(_mimeString);
            _mimeVector = _mimeString = 0;
        }
        internal void Opened(nint source, nint result)
        {
            var mimeString=_mimeString; var mimeVector=_mimeVector; _mimeString=_mimeVector=0;
            nint error = 0;
            try { _stream = (_drop ? Native.Value.EndDrop : Native.Value.End)(source, result, out _, out error); if (_stream == 0) { Next(); return; } ReadChunk(); }
            catch { Complete(null); }
            finally { Marshal.FreeCoTaskMem(mimeVector); Marshal.FreeCoTaskMem(mimeString); if (error != 0) Native.Value.ErrorFree(error); }
        }
        private void ReadChunk() => Native.Value.ReadChunk(_stream, 65536, 0, _cancel, Gtk4ClipboardData.Chunked, GCHandle.ToIntPtr(_handle));
        internal void Chunked(nint source, nint result)
        {
            nint error = 0, bytes = 0;
            try
            {
                bytes = Native.Value.EndChunk(source, result, out error);
                if (error != 0 || bytes == 0) { Complete(null); return; }
                var pointer = Native.Value.GetBytes(bytes, out var size);
                if (size == 0)
                {
                    var format = _formats[_index - 1];
                    var content = _buffer.ToArray();
                    _package = _package.WithBytes(format, PlatformState.GtkClipboardTransfer.Read(format, content, content.Length)); _buffer.SetLength(0);
                    Native.Value.Unref(_stream); _stream = 0; Next();
                }
                else
                {
                    if ((ulong)size > (ulong)(DataTransferPackage.MaximumBytes - _package.ByteCount - _buffer.Length)) { Complete(null); return; }
                    var chunk = new byte[(int)size]; Marshal.Copy(pointer, chunk, 0, chunk.Length); _buffer.Write(chunk); ReadChunk();
                }
            }
            catch { Complete(null); }
            finally { if (bytes != 0) Native.Value.BytesUnref(bytes); if (error != 0) Native.Value.ErrorFree(error); }
        }
        private void Complete(DataTransferPackage? package)
        {
            if (_done) return; _done = true; FreeMime();
            if (_watch != 0) Native.Value.Unwatch(_clipboard, _watch);
            _registration.Dispose(); if (_stream != 0) Native.Value.Unref(_stream); Native.Value.Unref(_clipboard); Native.Value.Unref(_cancel); _buffer.Dispose(); _handle.Free();
            if (_changed) { _ownerLost?.Invoke(); package = null; }
            if (_token.IsCancellationRequested) _completion.TrySetCanceled(_token); else _completion.TrySetResult(package);
        }
    }
}
