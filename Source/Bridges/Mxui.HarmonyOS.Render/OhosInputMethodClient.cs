using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>
/// Abstraction over <c>libohinputmethod.so</c> (API 12+) so the full IME
/// attach/detach/cursor/preview/commit lifecycle can be contract-tested offline.
/// </summary>
public interface IOhosInputMethodOps
{
    bool Attach(nint editorProxy, bool showKeyboard, out nint inputMethodProxy);
    void Detach(nint inputMethodProxy);
    bool ShowKeyboard(nint inputMethodProxy);
    void HideKeyboard(nint inputMethodProxy);
    void NotifyCursorUpdate(nint inputMethodProxy, double leftPx, double topPx, double widthPx, double heightPx);
    void NotifySelectionChange(nint inputMethodProxy, string text, int start, int end) { }
    nint CreateEditorProxy();
    void DestroyEditorProxy(nint editorProxy);
}

internal sealed unsafe class NativeOhosInputMethodOps : IOhosInputMethodOps
{
    public static readonly NativeOhosInputMethodOps Instance = new();

    public void NotifySelectionChange(nint inputMethodProxy, string text, int start, int end)
    {
        fixed (char* ptr = text)
            _ = Abi.OH_InputMethodProxy_NotifySelectionChange(inputMethodProxy, (nint)ptr, (ulong)text.Length, start, end);
    }

    public nint CreateEditorProxy()
    {
        try
        {
            nint proxy = Abi.OH_TextEditorProxy_Create();
            if (proxy == 0) return 0;

            // HarmonyOS API 12+ requires core callbacks to be registered before Attach().
            _ = Abi.OH_TextEditorProxy_SetGetTextConfigFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&OhosInputMethodClient.OnGetTextConfig);
            _ = Abi.OH_TextEditorProxy_SetInsertTextFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, nint, ulong, void>)&OhosInputMethodClient.OnInsertText);
            _ = Abi.OH_TextEditorProxy_SetDeleteForwardFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, int, void>)&OhosInputMethodClient.OnDeleteForward);
            _ = Abi.OH_TextEditorProxy_SetDeleteBackwardFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, int, void>)&OhosInputMethodClient.OnDeleteBackward);
            _ = Abi.OH_TextEditorProxy_SetSendKeyboardStatusFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, int, void>)&OhosInputMethodClient.OnSendKeyboardStatus);
            _ = Abi.OH_TextEditorProxy_SetSendEnterKeyFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, int, void>)&OhosInputMethodClient.OnSendEnterKey);
            _ = Abi.OH_TextEditorProxy_SetMoveCursorFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, int, void>)&OhosInputMethodClient.OnMoveCursor);
            _ = Abi.OH_TextEditorProxy_SetHandleSetSelectionFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, int, int, void>)&OhosInputMethodClient.OnHandleSetSelection);
            _ = Abi.OH_TextEditorProxy_SetHandleExtendActionFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, int, void>)&OhosInputMethodClient.OnHandleExtendAction);
            _ = Abi.OH_TextEditorProxy_SetGetLeftTextOfCursorFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, int, nint, nint, void>)&OhosInputMethodClient.OnGetLeftTextOfCursor);
            _ = Abi.OH_TextEditorProxy_SetGetRightTextOfCursorFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, int, nint, nint, void>)&OhosInputMethodClient.OnGetRightTextOfCursor);
            _ = Abi.OH_TextEditorProxy_SetGetTextIndexAtCursorFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, int>)&OhosInputMethodClient.OnGetTextIndexAtCursor);
            _ = Abi.OH_TextEditorProxy_SetReceivePrivateCommandFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, nint, ulong, int>)&OhosInputMethodClient.OnReceivePrivateCommand);
            _ = Abi.OH_TextEditorProxy_SetSetPreviewTextFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, nint, ulong, int, int, int>)&OhosInputMethodClient.OnSetPreviewText);
            _ = Abi.OH_TextEditorProxy_SetFinishTextPreviewFunc(proxy, (nint)(delegate* unmanaged[Cdecl]<nint, void>)&OhosInputMethodClient.OnFinishTextPreview);
            return proxy;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return 0;
        }
    }

    public void DestroyEditorProxy(nint editorProxy)
    {
        if (editorProxy == 0) return;
        try { Abi.OH_TextEditorProxy_Destroy(editorProxy); }
        catch (Exception error) { HarmonyOSErrors.Log(error); }
    }

    public bool Attach(nint editorProxy, bool showKeyboard, out nint inputMethodProxy)
    {
        inputMethodProxy = 0;
        if (editorProxy == 0) return false;
        nint options = 0;
        try
        {
            options = Abi.OH_AttachOptions_Create(showKeyboard ? (byte)1 : (byte)0);
            if (options == 0) return false;
            nint imeProxy = 0;
            int rc = Abi.OH_InputMethodController_Attach(editorProxy, options, (nint)(&imeProxy));
            if (rc == 0 && imeProxy != 0)
            {
                inputMethodProxy = imeProxy;
                return true;
            }
            return false;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
        finally
        {
            if (options != 0)
            {
                try { Abi.OH_AttachOptions_Destroy(options); } catch (Exception error) { HarmonyOSErrors.Log(error); }
            }
        }
    }

    public void Detach(nint inputMethodProxy)
    {
        if (inputMethodProxy == 0) return;
        try { _ = Abi.OH_InputMethodController_Detach(inputMethodProxy); }
        catch (Exception error) { HarmonyOSErrors.Log(error); }
    }

    public bool ShowKeyboard(nint inputMethodProxy)
    {
        if (inputMethodProxy == 0) return false;
        try { return Abi.OH_InputMethodProxy_ShowKeyboard(inputMethodProxy) == 0; }
        catch (Exception error) { HarmonyOSErrors.Log(error); return false; }
    }

    public void HideKeyboard(nint inputMethodProxy)
    {
        if (inputMethodProxy == 0) return;
        try { _ = Abi.OH_InputMethodProxy_HideKeyboard(inputMethodProxy); }
        catch (Exception error) { HarmonyOSErrors.Log(error); }
    }

    public void NotifyCursorUpdate(nint inputMethodProxy, double leftPx, double topPx, double widthPx, double heightPx)
    {
        if (inputMethodProxy == 0) return;
        nint cursor = 0;
        try
        {
            cursor = Abi.OH_CursorInfo_Create(leftPx, topPx, widthPx, heightPx);
            if (cursor != 0)
                _ = Abi.OH_InputMethodProxy_NotifyCursorUpdate(inputMethodProxy, cursor);
        }
        catch (Exception error) { HarmonyOSErrors.Log(error); }
        finally
        {
            if (cursor != 0)
            {
                try { Abi.OH_CursorInfo_Destroy(cursor); } catch (Exception error) { HarmonyOSErrors.Log(error); }
            }
        }
    }
}

/// <summary>
/// HarmonyOS 5.0 (API 12+) <c>libohinputmethod.so</c> IME client bridging native
/// C callbacks into <see cref="OhosSurfaceInput"/> (preview/composing, commit,
/// delete, enter key, keyboard visibility, and cursor follow).
/// </summary>
public sealed unsafe class OhosInputMethodClient : IDisposable
{
    private const int ImeKeyboardStatusShow = 2;
    private const int ImeTextInputTypeText = 0;
    private const int ImeEnterKeyUnspecified = 0;
    private const int ImeEnterKeyGo = 2;
    private const int ImeEnterKeySearch = 3;
    private const int ImeEnterKeySend = 4;
    private const int ImeEnterKeyNext = 5;
    private const int ImeEnterKeyDone = 6;
    private const int ImeEnterKeyNewline = 8;

    private static readonly ConcurrentDictionary<nint, OhosInputMethodClient> ActiveProxies = new();

    private readonly OhosSurfaceInput _input;
    private readonly IOhosInputMethodOps _ops;
    private readonly Action<Action> _dispatch;
    private readonly Func<double> _getDensity;
    private nint _editorProxy;
    private nint _inputMethodProxy;
    private Rect? _lastCursorPixels;
    private volatile bool _disposed;
    private int _generation;
    internal Func<Rect>? SurfaceFrame { get; set; }
    internal Func<long>? HostWindowId { get; set; }
    internal Func<bool>? DeferEditorSwitch { get; set; }

    public OhosInputMethodClient(
        OhosSurfaceInput input,
        Func<double>? getDensity = null,
        Action<Action>? dispatch = null,
        IOhosInputMethodOps? ops = null)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _getDensity = getDensity ?? (() => HarmonyOSContext.Windows.Primary?.Density is > 0 and var d ? d : 1.0);
        _dispatch = dispatch ?? (static action => action());
        _ops = ops ?? NativeOhosInputMethodOps.Instance;
        _input.EditingChanged += OnEditingChanged;
    }

    public bool IsAttached => !_disposed && _inputMethodProxy != 0;
    public bool IsKeyboardVisible { get; private set; }

    private void OnEditingChanged(TextEditingState? previous, TextEditingState? state)
    {
        if (!IsAttached) return;
        if (state is null || !state.UseSystemSoftKeyboard) { Detach(); return; }
        bool switched = !ReferenceEquals(previous?.EditorToken, state.EditorToken);
        if (switched ||
            previous?.ReturnKey != state.ReturnKey || MapInputType(previous) != MapInputType(state) ||
            previous?.IsInputMethodEnabled != state.IsInputMethodEnabled || previous?.IsPassword != state.IsPassword)
        {
            bool show = IsKeyboardVisible || switched;
            Detach();
            // Invalidate the old proxy immediately, but wait for the new editor's final caret.
            if (switched && DeferEditorSwitch?.Invoke() == true) return;
            Attach(show);
            return;
        }
        if (previous == null || previous.Selection.Start != state.Selection.Start || previous.Selection.End != state.Selection.End ||
            !string.Equals(previous.Text, state.Text, StringComparison.Ordinal))
            NotifySelection(state);
    }

    private void NotifySelection(TextEditingState? state)
    {
        if (state is null || !IsAttached) return;
        string text = IsSensitive(state) ? new string('•', state.Text.Length) : state.Text;
        _ops.NotifySelectionChange(_inputMethodProxy, text, state.Selection.Start, state.Selection.End);
    }

    private static bool IsSensitive(TextEditingState state) =>
        state.IsPassword || state.ContentType is TextInputContentType.Password or TextInputContentType.Pin;

    internal static int MapInputType(TextEditingState? state)
    {
        if (state is null) return ImeTextInputTypeText;
        if (IsSensitive(state)) return state.ContentType is TextInputContentType.Digits or TextInputContentType.Pin ? 8 : 7;
        return state.ContentType switch
        {
            TextInputContentType.Digits => 2,
            TextInputContentType.Number => 12,
            TextInputContentType.Email => 5,
            TextInputContentType.Url => 6,
            _ => state.AcceptsReturn ? 1 : ImeTextInputTypeText
        };
    }

    public bool Attach(bool showKeyboard = true)
    {
        if (_disposed || _input.Editing is { UseSystemSoftKeyboard: false }) return false;
        if (_editorProxy == 0)
        {
            _editorProxy = _ops.CreateEditorProxy();
            if (_editorProxy == 0) return false;
            ActiveProxies[_editorProxy] = this;
        }

        if (_inputMethodProxy != 0)
        {
            if (showKeyboard)
                EnsureKeyboardShown();
            return true;
        }

        if (_ops.Attach(_editorProxy, showKeyboard, out nint imeProxy) && imeProxy != 0)
        {
            _inputMethodProxy = imeProxy;
            if (showKeyboard) IsKeyboardVisible = true;
            NotifySelection(_input.Editing);
            if (_input.CaretBounds is { } caret)
                NotifyCursorUpdate(caret);
            return true;
        }

        Detach();
        return false;
    }

    public void Detach()
    {
        _lastCursorPixels = null;
        Interlocked.Increment(ref _generation);
        nint editor = Interlocked.Exchange(ref _editorProxy, 0);
        if (editor != 0) ActiveProxies.TryRemove(editor, out _);
        nint imeProxy = Interlocked.Exchange(ref _inputMethodProxy, 0);
        if (imeProxy != 0)
        {
            _ops.Detach(imeProxy);
            IsKeyboardVisible = false;
        }
        if (editor != 0) _ops.DestroyEditorProxy(editor);
    }

    public void ShowKeyboard()
    {
        if (_disposed) return;
        if (_inputMethodProxy == 0)
            _ = Attach(showKeyboard: true);
        else
            EnsureKeyboardShown();
    }

    private void EnsureKeyboardShown()
    {
        if (_inputMethodProxy == 0) return;
        if (_ops.ShowKeyboard(_inputMethodProxy))
        {
            IsKeyboardVisible = true;
            return;
        }

        // If the IME proxy became detached (e.g., keyboard killed/restarted or dismissed cleanly by system),
        // drop the stale handle and perform a fresh Attach(showKeyboard: true).
        Detach();
        Attach(showKeyboard: true);
    }

    public void HideKeyboard()
    {
        if (_inputMethodProxy != 0)
        {
            _ops.HideKeyboard(_inputMethodProxy);
            IsKeyboardVisible = false;
        }
    }

    /// <summary>Hides a visible keyboard and keeps the editor attached and focused.</summary>
    internal bool DismissKeyboard()
    {
        if (!IsAttached || !IsKeyboardVisible) return false;
        HideKeyboard();
        return true;
    }

    internal void NotifySystemKeyboardVisibility(bool visible)
    {
        IsKeyboardVisible = visible;
    }

    public void NotifyCursorUpdate(Rect? caretBoundsLogical)
    {
        if (_disposed || _inputMethodProxy == 0 || caretBoundsLogical is not { } r)
            return;
        var frame = SurfaceFrame?.Invoke() ?? default;
        double density = _getDensity();
        if (density <= 0) density = 1.0;
        var pixels = new Rect((r.X + frame.X) * density, (r.Y + frame.Y) * density,
            Math.Max(1.0, r.Width * density), Math.Max(1.0, r.Height * density));
        if (_lastCursorPixels == pixels) return;
        _ops.NotifyCursorUpdate(_inputMethodProxy, pixels.X, pixels.Y, pixels.Width, pixels.Height);
        _lastCursorPixels = pixels;
    }

    public static int MapEnterKeyType(TextInputReturnKey returnKey) => returnKey switch
    {
        TextInputReturnKey.Go => ImeEnterKeyGo,
        TextInputReturnKey.Search => ImeEnterKeySearch,
        TextInputReturnKey.Send => ImeEnterKeySend,
        TextInputReturnKey.Next => ImeEnterKeyNext,
        TextInputReturnKey.Previous => 7,
        TextInputReturnKey.Done => ImeEnterKeyDone,
        TextInputReturnKey.Return => ImeEnterKeyNewline,
        _ => ImeEnterKeyUnspecified,
    };

    private static string DecodeUtf16(nint ptr, ulong length)
    {
        if (ptr == 0 || length == 0) return string.Empty;
        int len = length > int.MaxValue ? int.MaxValue : (int)length;
        return new string((char*)ptr, 0, len);
    }

    // ─── Unmanaged C-ABI callbacks (exceptions MUST never escape) ────────────

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnGetTextConfig(nint editorProxy, nint config)
    {
        try
        {
            if (config == 0 || !ActiveProxies.TryGetValue(editorProxy, out var client) || client._disposed)
                return;
            var state = client._input.Editing;
            _ = Abi.OH_TextConfig_SetInputType(config, MapInputType(state));
            _ = Abi.OH_TextConfig_SetEnterKeyType(config, MapEnterKeyType(state?.ReturnKey ?? client._input.ReturnKey));
            _ = Abi.OH_TextConfig_SetPreviewTextSupport(config, state?.IsInputMethodEnabled == false ? (byte)0 : (byte)1);
            _ = Abi.OH_TextConfig_SetSelection(config, state?.Selection.Start ?? 0, state?.Selection.End ?? 0);
            int windowId = (int)(client.HostWindowId?.Invoke() ?? HarmonyOSContext.Windows.Primary?.WindowId ?? 1);
            _ = Abi.OH_TextConfig_SetWindowId(config, windowId);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnInsertText(nint editorProxy, nint textPtr, ulong length)
    {
        try
        {
            if (!ActiveProxies.TryGetValue(editorProxy, out var client) || client._disposed)
                return;
            string text = DecodeUtf16(textPtr, length);
            client.Dispatch(editorProxy, () => client._input.ImeInsertText(text));
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnDeleteForward(nint editorProxy, int length)
    {
        try
        {
            if (!ActiveProxies.TryGetValue(editorProxy, out var client) || client._disposed)
                return;
            int count = Math.Max(0, length);
            client.Dispatch(editorProxy, () =>
            {
                for (int i = 0; i < count; i++)
                    client._input.ImeDeleteForward();
            });
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnDeleteBackward(nint editorProxy, int length)
    {
        try
        {
            if (!ActiveProxies.TryGetValue(editorProxy, out var client) || client._disposed)
                return;
            int count = Math.Max(0, length);
            client.Dispatch(editorProxy, () =>
            {
                for (int i = 0; i < count; i++)
                    client._input.ImeDeleteBackward();
            });
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnSendKeyboardStatus(nint editorProxy, int status)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (ActiveProxies.TryGetValue(editorProxy, out var client) && !client._disposed)
                client.IsKeyboardVisible = status == ImeKeyboardStatusShow;
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnSendEnterKey(nint editorProxy, int enterKeyType)
    {
        try
        {
            if (!ActiveProxies.TryGetValue(editorProxy, out var client) || client._disposed)
                return;
            client.Dispatch(editorProxy, () =>
            {
                if (!client._input.InvokeReturnKeyAction()) client._input.SendKey(Key.Enter);
            });
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    private void Dispatch(nint proxy, Action action)
    {
        // The input method usually calls on the UI thread, where the action runs inline.
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        int generation = Volatile.Read(ref _generation);
        _dispatch(() =>
        {
            if (!_disposed && _editorProxy == proxy && proxy != 0 && generation == _generation) action();
        });
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnMoveCursor(nint editorProxy, int direction)
    {
        try
        {
            if (ActiveProxies.TryGetValue(editorProxy, out var client))
                client.Dispatch(editorProxy, () => client._input.SendKey(direction switch
                {
                    1 => Key.Up, 2 => Key.Down, 3 => Key.Left, 4 => Key.Right, _ => Key.None
                }, client._input.Modifiers));
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnHandleSetSelection(nint editorProxy, int start, int end)
    {
        try
        {
            if (ActiveProxies.TryGetValue(editorProxy, out var client))
                client.Dispatch(editorProxy, () => client._input.Select(start, end));
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnHandleExtendAction(nint editorProxy, int action)
    {
        try
        {
            if (!ActiveProxies.TryGetValue(editorProxy, out var client)) return;
            client.Dispatch(editorProxy, () => client._input.SendKey(action switch
            {
                0 => Key.A, 3 => Key.X, 4 => Key.C, 5 => Key.V, _ => Key.None
            }, ModifierKeys.Ctrl));
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    // Synchronous IME queries may arrive during Attach. Only read the immutable
    // snapshot, never dispatch back to the thread waiting for the native call.
    private static void CopyContext(nint proxy, int number, nint buffer, nint length, bool left)
    {
        if (length == 0) return;
        *(nuint*)length = 0;
        try
        {
            if (number <= 0 || buffer == 0 || !ActiveProxies.TryGetValue(proxy, out var client) ||
                client._input.Editing is not { } state || IsSensitive(state)) return;
            int start = left ? Math.Max(0, state.Selection.Start - number) : state.Selection.End;
            int end = left ? state.Selection.Start : start + Math.Min(number, state.Text.Length - start);
            if (!OhosSurfaceInput.IsBoundary(state.Text, start)) start++;
            if (!OhosSurfaceInput.IsBoundary(state.Text, end)) end--;
            if (end <= start) return;
            state.Text.AsSpan(start, end - start).CopyTo(new Span<char>((void*)buffer, end - start));
            *(nuint*)length = (nuint)(end - start);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnGetLeftTextOfCursor(nint editorProxy, int number, nint textBuf, nint outLength)
        => CopyContext(editorProxy, number, textBuf, outLength, true);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnGetRightTextOfCursor(nint editorProxy, int number, nint textBuf, nint outLength)
        => CopyContext(editorProxy, number, textBuf, outLength, false);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int OnGetTextIndexAtCursor(nint editorProxy)
    {
        try { return ActiveProxies.TryGetValue(editorProxy, out var client) ? client._input.Editing?.Caret ?? 0 : 0; }
        catch (Exception error) { HarmonyOSErrors.Report(error); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int OnReceivePrivateCommand(nint editorProxy, nint commands, ulong size) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int OnSetPreviewText(nint editorProxy, nint textPtr, ulong length, int start, int end)
    {
        try
        {
            if (!ActiveProxies.TryGetValue(editorProxy, out var client) || client._disposed)
                return -1;
            string text = DecodeUtf16(textPtr, length);
            bool accepted = false;
            client.Dispatch(editorProxy, () => accepted = client._input.ReplacePreview(text, start, end));
            return accepted ? 0 : -1;
        }
        catch (Exception error)
        {
            HarmonyOSErrors.Report(error);
            return -1;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnFinishTextPreview(nint editorProxy)
    {
        try
        {
            if (!ActiveProxies.TryGetValue(editorProxy, out var client) || client._disposed)
                return;
            client.Dispatch(editorProxy, () => client._input.ImeFinishTextPreview());
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _input.EditingChanged -= OnEditingChanged;
        Detach();
    }
}
