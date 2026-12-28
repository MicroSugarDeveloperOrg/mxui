using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>System drags through <c>arkui/drag_and_drop.h</c>. Text and HTML share one record, each file is its own.</summary>
internal sealed unsafe class NativeOhosDragBackend : IOhosDragBackend
{
    private static readonly ConcurrentDictionary<nint, Operation> Active = new();
    private static long _next;

    /// <summary>Other formats have no system type, and a drag without data would only confuse the target.</summary>
    internal static bool CanCarry(SystemDragRequest request) => request.Files is not null ||
        !string.IsNullOrEmpty(request.Data.GetText()) || !string.IsNullOrEmpty(request.Data.GetText(DataTransferPackage.Html));

    public bool Start(nint node, int pointerId, SystemDragRequest request, ClipboardImage preview, Action<bool> completed)
    {
        if (node == 0) return false;
        var operation = new Operation(completed);
        nint key = (nint)Interlocked.Increment(ref _next);
        bool started = false;
        try
        {
            if (!operation.Prepare(node, pointerId, request, preview)) return false;
            Active[key] = operation;
            delegate* unmanaged[Cdecl]<nint, nint, void> listener = &OnStatus;
            started = Abi.OH_ArkUI_DragAction_RegisterStatusListener(operation.Action, key, (nint)listener) == 0 &&
                Abi.OH_ArkUI_StartDrag(operation.Action) == 0;
            return started;
        }
        finally
        {
            if (!started)
            {
                Active.TryRemove(key, out _);
                operation.Free();
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnStatus(nint info, nint key)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            // ArkUI_DragStatus: unknown -1, started 0, ended 1. ArkUI_DragResult: successful 0, failed 1, canceled 2.
            if (Abi.OH_ArkUI_DragAndDropInfo_GetDragStatus(info) != 1 || !Active.TryRemove(key, out var operation)) return;
            int result = 2;
            nint drag = Abi.OH_ArkUI_DragAndDropInfo_GetDragEvent(info);
            if (drag == 0 || Abi.OH_ArkUI_DragEvent_GetDragResult(drag, (nint)(&result)) != 0) result = 2;
            operation.Complete(result == 0);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    private sealed class Operation(Action<bool> completed)
    {
        private nint _data, _pixels;
        private nint* _previews;
        internal nint Action { get; private set; }

        internal bool Prepare(nint node, int pointerId, SystemDragRequest request, ClipboardImage preview)
        {
            Action = Abi.OH_ArkUI_CreateDragActionWithNode(node);
            _data = CreateData(request);
            _pixels = CreatePixelmap(preview);
            if (Action == 0 || _data == 0 || _pixels == 0) return false;
            // The system reads the array later, so it cannot live on the stack.
            _previews = (nint*)NativeMemory.Alloc((nuint)sizeof(nint));
            _previews[0] = _pixels;
            return Abi.OH_ArkUI_DragAction_SetPointerId(Action, pointerId is >= 0 and <= 9 ? pointerId : 0) == 0 &&
                Abi.OH_ArkUI_DragAction_SetPixelMaps(Action, (nint)_previews, 1) == 0 &&
                Abi.OH_ArkUI_DragAction_SetTouchPointX(Action, 0) == 0 &&
                Abi.OH_ArkUI_DragAction_SetTouchPointY(Action, 0) == 0 &&
                Abi.OH_ArkUI_DragAction_SetData(Action, _data) == 0;
        }

        internal void Complete(bool accepted)
        {
            var dispatcher = MxuiApplication.SharedApplication.Dispatcher;
            // The action that is reporting must outlive its own callback.
            _ = Task.Run(() => dispatcher.Invoke(() =>
            {
                try { completed(accepted); }
                finally { Free(); }
            }));
        }

        internal void Free()
        {
            if (Action != 0)
            {
                Abi.OH_ArkUI_DragAction_UnregisterStatusListener(Action);
                Abi.OH_ArkUI_DragAction_Dispose(Action);
            }
            if (_data != 0) Abi.OH_UdmfData_Destroy(_data);
            if (_pixels != 0) _ = Abi.OH_PixelmapNative_Release(_pixels);
            NativeMemory.Free(_previews);
            Action = _data = _pixels = 0;
            _previews = null;
        }
    }

    private static nint CreateData(SystemDragRequest request)
    {
        nint data = Abi.OH_UdmfData_Create();
        if (data == 0) return 0;
        bool added = false;
        string? text = request.Data.GetText(), html = request.Data.GetText(DataTransferPackage.Html);
        if (!string.IsNullOrEmpty(text) || !string.IsNullOrEmpty(html))
            added |= AddRecord(data, record => AddText(record, text, html));
        foreach (var file in request.Files?.Files ?? [])
            added |= AddRecord(data, record => AddFile(record, file));
        if (added) return data;
        Abi.OH_UdmfData_Destroy(data);
        return 0;
    }

    private static bool AddRecord(nint data, Func<nint, bool> fill)
    {
        nint record = Abi.OH_UdmfRecord_Create();
        if (record == 0) return false;
        // AddRecord copies the record.
        try { return fill(record) && Abi.OH_UdmfData_AddRecord(data, record) == 0; }
        finally { Abi.OH_UdmfRecord_Destroy(record); }
    }

    private static bool AddText(nint record, string? text, string? html)
    {
        bool added = false;
        if (!string.IsNullOrEmpty(html))
        {
            nint item = Abi.OH_UdsHtml_Create();
            if (item != 0)
                try
                {
                    fixed (byte* content = Utf8(html))
                    fixed (byte* plain = Utf8(text ?? string.Empty))
                        added = Abi.OH_UdsHtml_SetContent(item, (nint)content) == 0 &&
                            Abi.OH_UdsHtml_SetPlainContent(item, (nint)plain) == 0 && Abi.OH_UdmfRecord_AddHtml(record, item) == 0;
                }
                finally { Abi.OH_UdsHtml_Destroy(item); }
        }
        if (!string.IsNullOrEmpty(text))
        {
            nint item = Abi.OH_UdsPlainText_Create();
            if (item != 0)
                try
                {
                    fixed (byte* content = Utf8(text))
                        added |= Abi.OH_UdsPlainText_SetContent(item, (nint)content) == 0 && Abi.OH_UdmfRecord_AddPlainText(record, item) == 0;
                }
                finally { Abi.OH_UdsPlainText_Destroy(item); }
        }
        return added;
    }

    private static bool AddFile(nint record, ExportedFile file)
    {
        var path = Utf8(file.Path);
        nint uri = 0, item = 0;
        try
        {
            fixed (byte* text = path)
                if (Abi.OH_FileUri_GetUriFromPath((nint)text, (uint)path.Length - 1, (nint)(&uri)) != 0 || uri == 0) return false;
            item = Abi.OH_UdsFileUri_Create();
            if (item == 0) return false;
            fixed (byte* type = Utf8(file.IsDirectory ? "general.folder" : "general.file"))
                return Abi.OH_UdsFileUri_SetFileUri(item, uri) == 0 && Abi.OH_UdsFileUri_SetFileType(item, (nint)type) == 0 &&
                    Abi.OH_UdmfRecord_AddFileUri(record, item) == 0;
        }
        finally
        {
            if (item != 0) Abi.OH_UdsFileUri_Destroy(item);
            NativeMemory.Free((void*)uri);
        }
    }

    private static nint CreatePixelmap(ClipboardImage image)
    {
        const int Rgba8888 = 3, Premultiplied = 2;
        var pixels = Premultiply(image.Rgba32);
        nint options = 0, result = 0;
        if (Abi.OH_PixelmapInitializationOptions_Create((nint)(&options)) != 0 || options == 0) return 0;
        try
        {
            fixed (byte* data = pixels)
                return Abi.OH_PixelmapInitializationOptions_SetWidth(options, (uint)image.PixelWidth) == 0 &&
                    Abi.OH_PixelmapInitializationOptions_SetHeight(options, (uint)image.PixelHeight) == 0 &&
                    Abi.OH_PixelmapInitializationOptions_SetSrcPixelFormat(options, Rgba8888) == 0 &&
                    Abi.OH_PixelmapInitializationOptions_SetPixelFormat(options, Rgba8888) == 0 &&
                    Abi.OH_PixelmapInitializationOptions_SetAlphaType(options, Premultiplied) == 0 &&
                    Abi.OH_PixelmapNative_CreatePixelmap((nint)data, (ulong)pixels.Length, options, (nint)(&result)) == 0 ? result : 0;
        }
        finally { _ = Abi.OH_PixelmapInitializationOptions_Release(options); }
    }

    internal static byte[] Premultiply(byte[] rgba)
    {
        var output = (byte[])rgba.Clone();
        for (int i = 0; i + 3 < output.Length; i += 4)
        {
            int alpha = output[i + 3];
            if (alpha == 255) continue;
            for (int c = i; c < i + 3; c++) output[c] = (byte)((output[c] * alpha + 127) / 255);
        }
        return output;
    }

    private static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value + "\0");
}
