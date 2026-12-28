using System.Text.Json;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// <see cref="IClipboardProvider"/> 的 Wasm 落地：<c>navigator.clipboard</c> 的文本 / 位图读写。
///
/// <para>
/// <b>能力位如实反映浏览器的现实</b>：文本读写全支持；图片<b>写</b>全支持（需要用户手势触发的
/// 场景浏览器会拒绝，一律降级为 <c>false</c>）；变化通知为 <c>false</c> —— 浏览器没有
/// "剪切板内容变了"的全局事件（<c>paste</c> 事件只覆盖粘贴动作本身）。
/// </para>
///
/// <para>
/// 异步 Clipboard API 经 <see cref="DomClipboardInterop"/> 的 Promise → Task 封送。
/// Windows WebKit 的标准文本命令在发起剪贴板操作的同一次浏览器交互中完成。
/// </para>
///
/// <para>
/// <b>与 handler 的关系</b>：虚拟对象那条旧入口（Clipboard.Shared + Handler）
/// 已于 2026-09-29 整体移除，
/// 两者共用 <see cref="DomClipboardInterop"/> 与 <see cref="DecodeImagePayload"/>，
/// 只有一处解码逻辑，避免漂移。
/// </para>
/// </summary>
public sealed partial class ClipboardPlatform : IClipboardProvider, IClipboardCapabilitiesProvider, IClipboardDataProvider, IClipboardFileImportProvider, IClipboardFileExportProvider
{
    public ClipboardCapabilities Capabilities => ClipboardCapabilities.ReadText | ClipboardCapabilities.WriteText |
        ClipboardCapabilities.ReadImage | ClipboardCapabilities.WriteImage | ClipboardCapabilities.ReadFiles |
        ClipboardCapabilities.ReadData | ClipboardCapabilities.WriteData |
        (DomClipboardInterop.UsesNativeTextClipboard() ? ClipboardCapabilities.WriteRichTextAsHtml : ClipboardCapabilities.None);

    // ClipboardItem publishes MIME blobs, not interoperable file-list grants.
    public bool CanPublishFiles => false;
    public Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default)
    { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(false); }
    public async Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var files = await WasmFileImports.ReadClipboard(); cancellationToken.ThrowIfCancellationRequested();
            return files is null ? null : WasmFileImports.Create(files);
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }
    public async Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var formats = data.Formats.ToArray();
        var values = formats.Select(format => Convert.ToBase64String(data.GetBytes(format)!)).ToArray();
        return DomClipboardInterop.UsesNativeTextClipboard() && formats.All(IsStandardTextFormat)
            ? DomClipboardInterop.ClipboardWriteNativeData(formats, values)
            : await DomClipboardInterop.ClipboardWriteData(formats, values);
    }
    public async Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var requested = formats.Select(DataTransferPackage.NormalizeFormat).Take(DataTransferPackage.MaximumFormats).ToArray();
        var json = DomClipboardInterop.UsesNativeTextClipboard() && requested.Any(IsStandardTextFormat)
            ? DomClipboardInterop.ClipboardReadNativeData(requested)
            : await DomClipboardInterop.ClipboardReadData(requested);
        cancellationToken.ThrowIfCancellationRequested();
        return DecodeTransferData(json);
    }
    private static bool IsStandardTextFormat(string format) => format is DataTransferPackage.Text or DataTransferPackage.Html;

    internal static DataTransferPackage? DecodeTransferData(string? json)
    {
        if (json is null || json.Length > 24 * 1024 * 1024) return null;
        try
        {
            using var document = JsonDocument.Parse(json); var result = DataTransferPackage.Empty;
            foreach (var entry in document.RootElement.EnumerateObject()) result = result.WithBytes(entry.Name, Convert.FromBase64String(entry.Value.GetString()!));
            return result;
        }
        catch { return null; }
    }
    public bool IsSupported => true;
    public bool IsTextSupported => true;
    public bool IsImageSupported => true;

    /// <summary>恒为 <c>false</c>：浏览器没有全局剪切板变化事件（见类型注释）。</summary>
    public bool IsChangedNotificationSupported => false;

    /// <summary>无平台监听可接（<see cref="IsChangedNotificationSupported"/> 为 <c>false</c>）——
    /// 实现成空方法并保持 <see cref="Changed"/> 永不触发，这正是契约要求的"如实回答做不到"。</summary>
    public void StartWatching() { }

    /// <inheritdoc cref="StartWatching"/>
    public void StopWatching() { }

    /// <summary>按接口要求存在，但本平台永不触发（见 <see cref="IsChangedNotificationSupported"/>）。</summary>
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public async Task<bool> SetTextAsync(string? text)
    {
        if (text is null) return false;
        return await DomClipboardInterop.ClipboardWriteText(text);
    }

    public async Task<string?> GetTextAsync() => await DomClipboardInterop.ClipboardReadText();

    public async Task<bool> SetImageAsync(ClipboardImage image)
        => await DomClipboardInterop.ClipboardWriteImage(image.PixelWidth, image.PixelHeight, image.Rgba32);

    public async Task<ClipboardImage?> GetImageAsync()
        => DecodeImagePayload(await DomClipboardInterop.ClipboardReadImage());

    /// <summary>
    /// 解开 JS 侧的 JSON 载荷（<c>{"w","h","base64"}</c>，像素为 base64 的 straight RGBA）。
    /// JSON 破损 / 尺寸与字节不符一律降级为 <c>null</c> —— 契约"绝不抛"。
    ///
    /// <para>
    /// <b>解码只此一份</b>：任何入口读的都是同一段 JS，
    /// 解码逻辑只留一处，免得改了这边忘了那边。
    /// </para>
    /// </summary>
    internal static ClipboardImage? DecodeImagePayload(string? json)
    {
        if (json is null) return null;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var width = root.GetProperty("w").GetInt32();
            var height = root.GetProperty("h").GetInt32();
            var rgba = Convert.FromBase64String(root.GetProperty("base64").GetString()!);
            return new ClipboardImage(width, height, rgba);
        }
        catch (Exception) { return null; }
    }
}
