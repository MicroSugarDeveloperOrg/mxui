namespace MicroSugar.Mxui.HarmonyOS;

public interface IOhosClipboardBackend
{
    bool IsTextSupported { get; }
    bool IsImageSupported => false;
    int SendImageRequest(bool write, long requestId, string payload) => -1;
    /// <summary>Several formats at once, custom formats and file URIs. See <see cref="SendDataRequest"/>.</summary>
    bool IsDataSupported => false;
    /// <summary>A write sends one "format:base64" line for each format, the preferred one first. A read sends one format
    /// on each line and gets the same lines as a write back, for the formats that exist.</summary>
    int SendDataRequest(bool write, long requestId, string payload) => -1;
    bool IsChangedNotificationSupported { get; }
    bool SetText(string? text);
    string? GetText();
    void StartWatching(Action changed);
    void StopWatching();
}

/// <summary>
/// Process-level optional pasteboard backend hook for HarmonyOS hosts (<c>@ohos.pasteboard</c>).
/// </summary>
public static class HarmonyOSClipboard
{
    public static IOhosClipboardBackend? Backend { get; set; }

    /// <summary>HarmonyOS lets an application without <c>ohos.permission.READ_PASTEBOARD</c> read the clipboard only after
    /// the user taps the system paste button. When a read right after user input is refused, that button appears where the
    /// input was, and the read goes on once it is tapped. Set false to have such reads fail at once.</summary>
    public static bool AllowPastePrompt { get; set; } = true;

    /// <summary>For the application host. "window,x,y" in vp where a refused read may offer the paste button. Null when it may not.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static string? PastePromptPosition => HarmonyOSPastePrompt.Position;
}

/// <summary>
/// HarmonyOS clipboard provider implementing IClipboardProvider without throwing.
/// Uses an injectable backend so ArkTS <c>@ohos.pasteboard</c> / native host integration
/// can plug straight in without changing Core registration or tests.
/// </summary>
public sealed partial class HarmonyOSClipboardPlatform : IClipboardProvider, IDisposable
{
    private readonly IOhosClipboardBackend? _backendOverride;
    private IOhosClipboardBackend? ActiveBackend => _backendOverride ?? HarmonyOSClipboard.Backend;
    private EventHandler? _changed;
    private bool _watching;

    public HarmonyOSClipboardPlatform()
        : this(null)
    {
    }

    public HarmonyOSClipboardPlatform(IOhosClipboardBackend? backend)
    {
        _backendOverride = backend;
    }

    public bool IsSupported => true;
    public bool IsTextSupported => ActiveBackend?.IsTextSupported ?? false;
    public bool IsImageSupported => ActiveBackend?.IsImageSupported == true;
    public bool IsChangedNotificationSupported => ActiveBackend?.IsChangedNotificationSupported ?? false;

    public event EventHandler? Changed
    {
        add { StartWatching(); _changed += value; }
        remove => _changed -= value;
    }

    public Task<bool> SetTextAsync(string? text)
    {
        var backend = ActiveBackend;
        if (text is null || backend is null || !backend.IsTextSupported)
            return Task.FromResult(false);
        try { return Task.FromResult(backend.SetText(text)); }
        catch (Exception error) { HarmonyOSErrors.Log(error); return Task.FromResult(false); }
    }

    public Task<string?> GetTextAsync()
    {
        var backend = ActiveBackend;
        if (backend is { IsDataSupported: true }) return GetDataTextAsync();
        if (backend is null || !backend.IsTextSupported)
            return Task.FromResult<string?>(null);
        try
        {
            var value = backend.GetText();
            return Task.FromResult(string.IsNullOrEmpty(value) ? null : value);
        }
        catch (Exception error)
        {
            HarmonyOSErrors.Log(error);
            return Task.FromResult<string?>(null);
        }
    }

    public async Task<bool> SetImageAsync(ClipboardImage image)
    {
        if (image is null || !IsImageSupported) return false;
        var payload = FormattableString.Invariant($"{image.PixelWidth},{image.PixelHeight},{Convert.ToBase64String(image.Rgba32)}");
        return await Request((backend, id) => backend.SendImageRequest(true, id, payload)).ConfigureAwait(false) is not null;
    }

    public async Task<ClipboardImage?> GetImageAsync()
    {
        if (!IsImageSupported) return null;
        string? result = await Request(static (backend, id) => backend.SendImageRequest(false, id, string.Empty)).ConfigureAwait(false);
        if (result is null) return null;
        var parts = result.Split(',', 4);
        if (parts.Length != 4 || !int.TryParse(parts[0], out int w) || !int.TryParse(parts[1], out int h) ||
            w <= 0 || h <= 0 || (long)w * h > int.MaxValue / 4 || parts[2] is not ("rgba" or "bgra" or "rgba-pre" or "bgra-pre"))
            return null;
        byte[] pixels;
        try { pixels = Convert.FromBase64String(parts[3]); }
        catch (FormatException) { return null; }
        if (pixels.Length != w * h * 4) return null;
        bool swap = parts[2].StartsWith("bgra", StringComparison.Ordinal);
        bool premultiplied = parts[2].EndsWith("-pre", StringComparison.Ordinal);
        for (int i = 0; i < pixels.Length && (swap || premultiplied); i += 4)
        {
            if (swap) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            int alpha = pixels[i + 3];
            if (premultiplied && alpha is > 0 and < 255)
                for (int channel = i; channel < i + 3; channel++)
                    pixels[channel] = (byte)Math.Min(255, (pixels[channel] * 255 + alpha / 2) / alpha);
        }
        return new ClipboardImage(w, h, pixels);
    }

    private async Task<string?> Request(Func<IOhosClipboardBackend, long, int> send)
    {
        if (ActiveBackend is not { } backend) return null;
        var (id, task) = HarmonyOSAsyncRequests.Create();
        HarmonyOSPastePrompt.Track(1);
        try
        {
            int Send() => send(backend, id);
            var dispatcher = HarmonyOSContext.HasHostApi ? MxuiApplication.SharedApplication?.Dispatcher : null;
            int status = dispatcher?.IsInvokeRequired == true
                ? await dispatcher.InvokeAsync(Send).ConfigureAwait(false) : Send();
            if (status != 0) return null;
            var result = await task.ConfigureAwait(false);
            return result.StatusCode == 0 ? result.PayloadJson ?? string.Empty : null;
        }
        catch (Exception error) { HarmonyOSErrors.Log(error); return null; }
        finally { HarmonyOSPastePrompt.Track(-1); HarmonyOSAsyncRequests.Cancel(id); }
    }

    public void StartWatching()
    {
        var backend = ActiveBackend;
        if (_watching || backend is null || !backend.IsChangedNotificationSupported) return;
        _watching = true;
        backend.StartWatching(() => _changed?.Invoke(this, EventArgs.Empty));
    }

    public void StopWatching()
    {
        if (!_watching) return;
        _watching = false;
        ActiveBackend?.StopWatching();
    }

    public void Dispose()
    {
        StopWatching();
        _changed = null;
    }
}
