using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace MicroSugar.Mxui.HarmonyOS;

public readonly record struct HarmonyOSAsyncResponse(int StatusCode, string? PayloadJson);

/// <summary>
/// Thread-safe correlation registry for asynchronous HarmonyOS host-bridge requests
/// (file pickers, message dialogs, etc.) completed via
/// <see cref="MxuiOhosManagedCallbacksV1.OnAsyncResult"/>.
/// </summary>
public static unsafe class HarmonyOSAsyncRequests
{
    private static long _nextId;
    private static readonly ConcurrentDictionary<long, TaskCompletionSource<HarmonyOSAsyncResponse>> Pending = new();

    public static (long RequestId, Task<HarmonyOSAsyncResponse> Task) Create()
    {
        long id = Interlocked.Increment(ref _nextId);
        var tcs = new TaskCompletionSource<HarmonyOSAsyncResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        Pending[id] = tcs;
        return (id, tcs.Task);
    }

    public static bool Complete(long requestId, int statusCode, string? payloadJson)
    {
        if (requestId == FoldReport) return ReceiveFold(statusCode, payloadJson);
        if (!Pending.TryRemove(requestId, out var tcs))
            return false;
        return tcs.TrySetResult(new HarmonyOSAsyncResponse(statusCode, payloadJson));
    }

    public static bool CompleteFromUtf8(long requestId, int statusCode, byte* payloadJsonUtf8)
    {
        string? payload = payloadJsonUtf8 is null ? null : Marshal.PtrToStringUTF8((nint)payloadJsonUtf8);
        return Complete(requestId, statusCode, payload);
    }

    // Requests count up from one. The host sends what nobody asked for with a negative number.
    internal const long FoldReport = -1;

    // The status is the window. MxuiFold.ets writes the report.
    private static bool ReceiveFold(int windowId, string? report)
    {
        if (!HarmonyOSContext.Windows.TryGet(windowId, out var window) || window is null) return false;
        window.UpdateFold(report);
        return true;
    }

    public static bool Cancel(long requestId)
    {
        if (!Pending.TryRemove(requestId, out var tcs))
            return false;
        return tcs.TrySetResult(new HarmonyOSAsyncResponse(-1, null));
    }

    public static void CancelAll()
    {
        foreach (var pair in Pending)
        {
            if (Pending.TryRemove(pair.Key, out var tcs))
                tcs.TrySetResult(new HarmonyOSAsyncResponse(-1, null));
        }
    }
}

/// <summary>
/// Tiny AOT/trim-safe JSON helper for HarmonyOS host-bridge dialog payloads.
/// Avoids reflection-based System.Text.Json serialization completely.
/// </summary>
internal static class HarmonyOSDialogJson
{
    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var sb = new StringBuilder(value.Length + 8);
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20)
                        sb.Append($"\\u{(int)c:x4}");
                    else
                        sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    public static string EncodeFileDialogRequest(IFileDialog dialog)
    {
        var sb = new StringBuilder(128);
        sb.Append("{\"mode\":");
        sb.Append((int)dialog.Mode);
        sb.Append(",\"allowMultiple\":");
        sb.Append(dialog.AllowMultiple ? "true" : "false");
        if (!string.IsNullOrEmpty(dialog.Title))
        {
            sb.Append(",\"title\":\"");
            sb.Append(Escape(dialog.Title));
            sb.Append('"');
        }
        if (!string.IsNullOrEmpty(dialog.SuggestedFileName))
        {
            sb.Append(",\"suggestedFileName\":\"");
            sb.Append(Escape(dialog.SuggestedFileName));
            sb.Append('"');
        }
        if (!string.IsNullOrEmpty(dialog.InitialDirectory))
        {
            sb.Append(",\"initialDirectory\":\"");
            sb.Append(Escape(dialog.InitialDirectory));
            sb.Append('"');
        }
        sb.Append('}');
        return sb.ToString();
    }

    public static string EncodeMessageBoxRequest(IMessageBox box)
    {
        string body = string.IsNullOrEmpty(box.Detail)
            ? box.Message ?? string.Empty
            : string.IsNullOrEmpty(box.Message)
                ? box.Detail
                : $"{box.Message}\n\n{box.Detail}";

        var sb = new StringBuilder(192);
        sb.Append("{\"buttons\":");
        sb.Append((int)box.Buttons);
        sb.Append(",\"icon\":");
        sb.Append((int)box.Icon);
        sb.Append(",\"title\":\"");
        sb.Append(Escape(box.Title));
        sb.Append("\",\"message\":\"");
        sb.Append(Escape(body));
        sb.Append('"');
        // Keep native button indices and their results together, including three-button dialogs.
        sb.Append(",\"actions\":[");
        void Add(MessageBoxResult result, string? label, string fallback)
        {
            if (sb[^1] != '[') sb.Append(',');
            sb.Append("{\"result\":").Append((int)result).Append(",\"text\":\"")
                .Append(Escape(string.IsNullOrEmpty(label) ? fallback : label)).Append("\"}");
        }
        if (box.Buttons is MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel)
        {
            Add(MessageBoxResult.Yes, box.YesText, "Yes");
            Add(MessageBoxResult.No, box.NoText, "No");
        }
        else
        {
            Add(MessageBoxResult.Ok, box.OkText, "OK");
        }
        if (box.Buttons is MessageBoxButtons.OkCancel or MessageBoxButtons.YesNoCancel)
            Add(MessageBoxResult.Cancel, box.CancelText, "Cancel");
        sb.Append(']');
        sb.Append('}');
        return sb.ToString();
    }

    /// <summary>
    /// Decodes a JSON string array of picked file URIs/paths (e.g. ["file:///a/b.txt"])
    /// without reflection. Empty or whitespace payloads yield an empty list (user canceled).
    /// </summary>
    public static List<string> DecodeStringArray(string? json)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(json)) return result;

        int i = 0;
        while (i < json.Length && json[i] != '[') i++;
        if (i >= json.Length) return result;
        i++;

        while (i < json.Length)
        {
            while (i < json.Length && (json[i] == ' ' || json[i] == '\t' || json[i] == '\r' || json[i] == '\n' || json[i] == ','))
                i++;
            if (i >= json.Length || json[i] == ']')
                break;
            if (json[i] != '"')
                break;
            i++;
            var sb = new StringBuilder();
            while (i < json.Length)
            {
                char c = json[i++];
                if (c == '\\' && i < json.Length)
                {
                    char esc = json[i++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u' when i + 4 <= json.Length &&
                            int.TryParse(json.AsSpan(i, 4), System.Globalization.NumberStyles.HexNumber, null, out int code):
                            sb.Append((char)code);
                            i += 4;
                            break;
                        default: sb.Append(esc); break;
                    }
                }
                else if (c == '"')
                {
                    break;
                }
                else
                {
                    sb.Append(c);
                }
            }
            if (sb.Length > 0)
                result.Add(sb.ToString());
        }

        return result;
    }

    public static MessageBoxResult DecodeMessageBoxResult(int statusCode, string? payloadJson)
    {
        if (statusCode < 0)
            return MessageBoxResult.None;
        if (!string.IsNullOrWhiteSpace(payloadJson) && int.TryParse(payloadJson.Trim(), out int parsed) &&
            Enum.IsDefined(typeof(MessageBoxResult), parsed))
            return (MessageBoxResult)parsed;
        return Enum.IsDefined(typeof(MessageBoxResult), statusCode)
            ? (MessageBoxResult)statusCode
            : MessageBoxResult.None;
    }
}
