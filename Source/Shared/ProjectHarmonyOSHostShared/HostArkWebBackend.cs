using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.HarmonyOS;

internal static unsafe partial class HostExtensionBridge
{
    private static readonly Dictionary<string, HostArkWebBackend> WebBackends = new(StringComparer.Ordinal);

    static partial void ResetWebView()
    {
        foreach (var backend in WebBackends.Values.ToArray()) backend.Detach();
        HarmonyOSWebView.BackendFactory = null;
    }

    static partial void RegisterWebView()
        => HarmonyOSWebView.BackendFactory = static _ => new HostArkWebBackend();

    [UnmanagedCallersOnly(EntryPoint = "mxui_ohos_web_event", CallConvs = [typeof(CallConvCdecl)])]
    public static void OnWebEvent(byte* webTagUtf8, byte* kindUtf8, byte* urlUtf8)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            string? kind = kindUtf8 is null ? null : Marshal.PtrToStringUTF8((nint)kindUtf8);
            string? url = urlUtf8 is null ? null : Marshal.PtrToStringUTF8((nint)urlUtf8);
            if (webTagUtf8 != null && Marshal.PtrToStringUTF8((nint)webTagUtf8) is { } tag &&
                WebBackends.TryGetValue(tag, out var backend))
                backend.HandleHostEvent(kind, url);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    internal static void RegisterWebBackend(string tag, HostArkWebBackend backend) => WebBackends.Add(tag, backend);
    internal static void UnregisterWebBackend(string tag) => WebBackends.Remove(tag);
}

internal sealed class HostArkWebBackend : IOhosWebViewBackend
{
    private IOhosWebViewCallbacks? _callbacks;

    public bool IsInitiallyReady => false;
    public string? CurrentUri { get; private set; }
    public string? CurrentTitle { get; private set; }
    public bool? CanGoBack { get; private set; }
    public bool? CanGoForward { get; private set; }

    public void Attach(string webTag, nint hostNodeHandle, IOhosWebViewCallbacks callbacks)
    {
        HostExtensionBridge.RegisterWebBackend(webTag, this);
        _tag = webTag;
        _callbacks = callbacks;
        if (Send("webAttach", 0, _window) != 0)
        {
            Detach();
            throw new InvalidOperationException("ArkWeb host unavailable.");
        }
    }

    private string? _tag;
    private string _window = "0";

    public void SetHostWindow(long windowId)
    {
        _window = windowId.ToString(CultureInfo.InvariantCulture);
        Send("webWindow", 0, _window);
    }

    private readonly HashSet<long> _requests = new();

    private int Send(string kind, long requestId, string payload)
        => _tag is { } tag ? HostExtensionBridge.SendCommand(kind + ":" + tag, requestId, payload) : -1;

    public void Detach()
    {
        if (_tag is not { } tag) return;
        HostExtensionBridge.UnregisterWebBackend(tag);
        _callbacks = null;
        _tag = null;
        lock (_requests)
        {
            foreach (var id in _requests) HarmonyOSAsyncRequests.Cancel(id);
            _requests.Clear();
        }
        HostExtensionBridge.SendCommand("webDetach:" + tag, 0, "");
    }

    public void Dispose() => Detach();

    public void LoadUrl(string url)
    {
        CurrentUri = url;
        if (Send("webLoadUrl", 0, url) != 0) throw new InvalidOperationException("ArkWeb rejected the URL.");
    }

    public void LoadHtml(string html, string? baseUrl)
    {
        CurrentUri = baseUrl;
        string json = $"{{\"html\":\"{EscapeJson(html)}\",\"baseUrl\":\"{EscapeJson(baseUrl ?? "https://mxui.local/")}\"}}";
        if (Send("webLoadHtml", 0, json) != 0) throw new InvalidOperationException("ArkWeb rejected the document.");
    }

    public void GoBack() => _ = Send("webGoBack", 0, string.Empty);
    public void GoForward() => _ = Send("webGoForward", 0, string.Empty);
    public void Reload() => _ = Send("webReload", 0, string.Empty);
    public void Stop() => _ = Send("webStop", 0, string.Empty);
    public void SetBackgroundColor(Color? color)
        => Send("webBackground", 0, color is { } c ? $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}" : "#FFFFFFFF");

    public void OnHostBoundsChanged(double x, double y, double width, double height)
    {
        string payload = string.Format(
            CultureInfo.InvariantCulture,
            "{0:F2},{1:F2},{2:F2},{3:F2}",
            x, y, Math.Max(0, width), Math.Max(0, height));
        _ = Send("webSetBounds", 0, payload);
    }

    /// <summary>The part of the bounds that shows, in the same coordinates. Empty hides the page and keeps it loaded.</summary>
    public void OnHostClipChanged(double x, double y, double width, double height)
        => _ = Send("webSetClip", 0, string.Create(CultureInfo.InvariantCulture, $"{x:F2},{y:F2},{Math.Max(0, width):F2},{Math.Max(0, height):F2}"));

    public Task<string?> EvaluateScriptAsync(string script) => RequestAsync("webEvalJs", script);

    private async Task<string?> RequestAsync(string kind, string payload)
    {
        var (id, task) = HarmonyOSAsyncRequests.Create();
        lock (_requests) _requests.Add(id);
        try
        {
            if (Send(kind, id, payload) != 0) return null;
            var response = await task.ConfigureAwait(false);
            return response.StatusCode == 0 ? response.PayloadJson : null;
        }
        catch (Exception error) { HarmonyOSErrors.Log(error); return null; }
        finally
        {
            lock (_requests) _requests.Remove(id);
            HarmonyOSAsyncRequests.Cancel(id);
        }
    }

    public async Task<byte[]?> CapturePreviewAsync()
    {
        string? data = await RequestAsync("webSnapshot", "").ConfigureAwait(false);
        if (string.IsNullOrEmpty(data)) return null;
        try { return Convert.FromBase64String(data); }
        catch (FormatException) { return null; }
    }

    internal void HandleHostEvent(string? kind, string? payload)
    {
        if (string.Equals(kind, "initialized", StringComparison.Ordinal))
        {
            _callbacks?.OnInitialized();
        }
        else if (string.Equals(kind, "started", StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(payload)) CurrentUri = payload;
            _callbacks?.OnNavigationStarted(payload ?? CurrentUri);
        }
        else if (string.Equals(kind, "finished", StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(payload)) CurrentUri = payload;
            _callbacks?.OnNavigationFinished(payload ?? CurrentUri);
        }
        else if (string.Equals(kind, "title", StringComparison.Ordinal))
        {
            CurrentTitle = payload;
            _callbacks?.OnStateChanged(new OhosWebViewState(Title: payload));
        }
        else if (string.Equals(kind, "progress", StringComparison.Ordinal))
        {
            if (double.TryParse(payload, NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
            {
                _callbacks?.OnStateChanged(new OhosWebViewState(LoadProgress: Math.Clamp(pct / 100.0, 0.0, 1.0)));
            }
        }
        else if (string.Equals(kind, "history", StringComparison.Ordinal))
        {
            if (payload is not null)
            {
                var parts = payload.Split('|');
                if (parts.Length >= 2)
                {
                    bool back = parts[0] == "1";
                    bool fwd = parts[1] == "1";
                    CanGoBack = back;
                    CanGoForward = fwd;
                    _callbacks?.OnStateChanged(new OhosWebViewState(CanGoBack: back, CanGoForward: fwd));
                }
            }
        }
        else if (string.Equals(kind, "error", StringComparison.Ordinal))
        {
            _callbacks?.OnNavigationFailed(CurrentUri, WebNavigationErrorKind.Network, payload);
        }
    }

    private static string EscapeJson(string s)
    {
        var sb = new StringBuilder(s.Length + 16);
        foreach (char c in s)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }
}
