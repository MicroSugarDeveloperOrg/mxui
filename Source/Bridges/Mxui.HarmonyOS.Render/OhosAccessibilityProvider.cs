using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using static MicroSugar.Mxui.HarmonyOS.Native.Abi;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

internal sealed unsafe partial class OhosAccessibilityProvider : IDisposable
{
    private static readonly ConcurrentDictionary<string, OhosAccessibilityProvider> Providers = new();
    private static long _sequence;
    private readonly string _key;
    private readonly nint _provider;
    private readonly MxuiDispatcher _dispatcher;
    private readonly OhosAccessibilityTree _tree;
    private readonly OhosRenderSurfaceHost _host;
    private bool _disposed;
    private bool _queried;

    // ArkUI's XComponent child-tree protocol uses different sentinels for
    // the incoming root query and the outgoing root parent (ndk-accessibility-xcomponent).
    private const int RootParent = -2100000;
    internal static int LocalId(int id) => id == -1 ? 0 : id;

    // Record the first native request and callback failures without logging user data.
    private static void Log(string message)
    {
        if (!HarmonyOSContext.HasHostApi || HarmonyOSContext.HostApi.LogMessage is null) return;
        fixed (byte* tag = "MxuiAccessibility"u8)
        fixed (byte* data = Encoding.UTF8.GetBytes(message + "\0"))
            HarmonyOSContext.HostApi.LogMessage(1, tag, data);
    }

    private OhosAccessibilityProvider(string key, nint provider, MxuiDispatcher dispatcher,
        OhosAccessibilityTree tree, OhosRenderSurfaceHost host)
    {
        _key = key;
        _provider = provider;
        _dispatcher = dispatcher;
        _tree = tree;
        _host = host;
    }

    internal static OhosAccessibilityProvider? Register(int sdk, nint component,
        MxuiDispatcher dispatcher, OhosAccessibilityTree tree, OhosRenderSurfaceHost host)
    {
        nint provider = 0;
        if (sdk < 13 || OH_NativeXComponent_GetNativeAccessibilityProvider(component, (nint)(&provider)) != 0 ||
            provider == 0) return null;
        // API 13/14 callbacks lack a sender. Never silently redirect a second surface.
        var key = sdk >= 15 ? $"mxui-{Interlocked.Increment(ref _sequence)}" : string.Empty;
        var adapter = new OhosAccessibilityProvider(key, provider, dispatcher, tree, host);
        if (!Providers.TryAdd(key, adapter)) return null;
        var registered = false;
        try
        {
            var status = sdk >= 15
                ? WithString(key, p => OH_ArkUI_AccessibilityProviderRegisterCallbackWithInstance(p, adapter._provider, InstanceCallbacks))
                : OH_ArkUI_AccessibilityProviderRegisterCallback(provider, LegacyCallbacks);
            if (status != 0) return null;
            tree.Notify += adapter.Send;
            registered = true;
            return adapter;
        }
        finally
        {
            if (!registered) adapter.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Providers.TryRemove(_key, out _);
        _tree.Notify -= Send;
    }

    private enum Query { ById, ByText, Focused, Next, Execute, Clear, Cursor }

    // Output pointers belong to the caller. A queued request can time out only
    // before it starts. Once claimed, the native callback must wait for completion.
    private static int Dispatch(nint instance, Query query, long id = 0, int argument = 0, nint output = 0, nint text = 0)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (!Providers.TryGetValue(instance == 0 ? string.Empty : Marshal.PtrToStringUTF8(instance)!, out var adapter)) return -1;
            if (id is < -1 or > int.MaxValue) return -2;
            int Run()
            {
                var result = adapter.Handle(query, LocalId((int)id), argument, output, text, out var count);
                if (!adapter._queried && query == Query.ById)
                {
                    Log($"First node query id={id} mode={argument} status={result} nodes={count}");
                    adapter._queried = result == 0;
                }
                return result;
            }
            if (!adapter._dispatcher.IsInvokeRequired) return Run();
            int claimed = 0;
            var task = adapter._dispatcher.InvokeAsync<int>(() => Interlocked.Exchange(ref claimed, 1) == 0 ? Run() : -1);
            if (!task.Wait(1000) && Interlocked.Exchange(ref claimed, 1) == 0) return -1;
            return task.GetAwaiter().GetResult();
        }
        catch (Exception error)
        {
            // No exception (including a diagnostic failure) may cross reverse P/Invoke.
            try { Log($"{query} failed: {error.GetType().Name}"); } catch (Exception failure) { HarmonyOSErrors.Log(failure); }
            return -1;
        }
    }

    private int Handle(Query query, int id, int argument, nint output, nint text, out int count)
    {
        count = 0;
        if (_disposed || !_host.IsVisible || !_host.IsAvailable || !_tree.Exists(id)) return -1;
        if (query == Query.Clear) { _tree.ClearFocus(); return 0; }
        if (query == Query.Execute) return Execute(id, (AccessibilityAction)argument, output) ? 0 : -1;
        if (output == 0) return -2;
        if (query == Query.Cursor)
        {
            if (!_tree.Bridge.TryGetTextState(id, out var state)) return -1;
            *(int*)output = state.Caret;
            return 0;
        }
        if (query is Query.Next or Query.Focused)
        {
            var found = query == Query.Next ? _tree.Next(id, argument) : _tree.Focused(id, argument);
            return found > 0 && Fill(output, found) ? 0 : -1;
        }
        if (query == Query.ByText && text == 0) return -2;
        var nodes = query == Query.ById ? _tree.FindById(id, argument) :
            _tree.Bridge.FindByText(id, Marshal.PtrToStringUTF8(text)!);
        foreach (var child in nodes)
        {
            if (!Fill(OH_ArkUI_AddAndGetAccessibilityElementInfo(output), child)) return -1;
            count++;
        }
        return 0;
    }

    private bool Execute(int id, AccessibilityAction action, nint args)
    {
        string? Read(string key)
        {
            if (args == 0) return null;
            var name = Marshal.StringToCoTaskMemUTF8(key);
            try
            {
                nint result = 0;
                return OH_ArkUI_FindAccessibilityActionArgumentByKey(args, name, (nint)(&result)) == 0
                    ? Marshal.PtrToStringUTF8(result) : null;
            }
            finally { Marshal.FreeCoTaskMem(name); }
        }
        switch (action)
        {
            case AccessibilityAction.SetText:
                return _tree.Execute(id, action, Read("setText") ?? Read("text"));
            case AccessibilityAction.SetCursor:
                return int.TryParse(Read("offset") ?? Read("cursorPosition"), out var offset) &&
                    _tree.Execute(id, action, start: offset);
            case AccessibilityAction.SelectText:
                if (!int.TryParse(Read("selectTextBegin"), out var start) ||
                    !int.TryParse(Read("selectTextEnd"), out var end)) return false;
                if ((Read("selectTextInForWard") ?? Read("selectTextInForward")) is "false" or "0") (start, end) = (end, start);
                return _tree.Execute(id, action, start: start, end: end);
            default: return _tree.Execute(id, action);
        }
    }

    private static int WithString(string value, Func<nint, int> call)
    {
        var ptr = Marshal.StringToCoTaskMemUTF8(value);
        try { return call(ptr); }
        finally { Marshal.FreeCoTaskMem(ptr); }
    }

    private void Send(AccessibilityEvent kind, int id, string? announcement)
    {
        if (_disposed || !_host.IsAvailable || !_host.IsVisible || HarmonyOSContext.IsAccessibilityEnabled == false) return;
        // There is no consumer of page invalidations before the first tree query.
        if (kind == AccessibilityEvent.ContentUpdate && !_queried) return;
        var ev = OH_ArkUI_CreateAccessibilityEventInfo();
        if (ev == 0) return;
        var element = OH_ArkUI_CreateAccessibilityElementInfo();
        try
        {
            if (element == 0) return;
            if (id > 0 && _tree.Exists(id))
            {
                if (!Fill(element, id)) return;
            }
            // Content changes and focus loss can refer to a tree already detached.
            else if (OH_ArkUI_AccessibilityElementInfoSetElementId(element, id) != 0) return;
            if (OH_ArkUI_AccessibilityEventSetEventType(ev, (int)kind) != 0 ||
                OH_ArkUI_AccessibilityEventSetElementInfo(ev, element) != 0) return;
            if (announcement != null)
                WithString(announcement, p => OH_ArkUI_AccessibilityEventSetTextAnnouncedForAccessibility(ev, p));
            OH_ArkUI_SendAccessibilityAsyncEvent(_provider, ev, (nint)(delegate* unmanaged[Cdecl]<int, void>)&Completed);
        }
        finally
        {
            OH_ArkUI_DestoryAccessibilityEventInfo(ev);
            if (element != 0) OH_ArkUI_DestoryAccessibilityElementInfo(element);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Completed(int status) { }

    // ArkUI retains the function table for the XComponent lifetime.
    private static readonly nint InstanceCallbacks = MakeCallbacks(true);
    private static readonly nint LegacyCallbacks = MakeCallbacks(false);

    private static nint MakeCallbacks(bool instance)
    {
        var table = (nint*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(OhosAccessibilityProvider), 7 * sizeof(nint));
        if (instance)
        {
            table[0] = (nint)(delegate* unmanaged[Cdecl]<nint, long, int, int, nint, int>)&InstanceById;
            table[1] = (nint)(delegate* unmanaged[Cdecl]<nint, long, nint, int, nint, int>)&InstanceByText;
            table[2] = (nint)(delegate* unmanaged[Cdecl]<nint, long, int, int, nint, int>)&InstanceFocused;
            table[3] = (nint)(delegate* unmanaged[Cdecl]<nint, long, int, int, nint, int>)&InstanceNext;
            table[4] = (nint)(delegate* unmanaged[Cdecl]<nint, long, int, nint, int, int>)&InstanceExecute;
            table[5] = (nint)(delegate* unmanaged[Cdecl]<nint, int>)&InstanceClear;
            table[6] = (nint)(delegate* unmanaged[Cdecl]<nint, long, int, nint, int>)&InstanceCursor;
        }
        else
        {
            table[0] = (nint)(delegate* unmanaged[Cdecl]<long, int, int, nint, int>)&LegacyById;
            table[1] = (nint)(delegate* unmanaged[Cdecl]<long, nint, int, nint, int>)&LegacyByText;
            table[2] = (nint)(delegate* unmanaged[Cdecl]<long, int, int, nint, int>)&LegacyFocused;
            table[3] = (nint)(delegate* unmanaged[Cdecl]<long, int, int, nint, int>)&LegacyNext;
            table[4] = (nint)(delegate* unmanaged[Cdecl]<long, int, nint, int, int>)&LegacyExecute;
            table[5] = (nint)(delegate* unmanaged[Cdecl]<int>)&LegacyClear;
            table[6] = (nint)(delegate* unmanaged[Cdecl]<long, int, nint, int>)&LegacyCursor;
        }
        return (nint)table;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int InstanceById(nint instance, long id, int mode, int request, nint list) =>
        Dispatch(instance, Query.ById, id, mode, list);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int InstanceByText(nint instance, long id, nint text, int request, nint list) =>
        Dispatch(instance, Query.ByText, id, 0, list, text);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int InstanceFocused(nint instance, long id, int type, int request, nint info) =>
        Dispatch(instance, Query.Focused, id, type, info);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int InstanceNext(nint instance, long id, int direction, int request, nint info) =>
        Dispatch(instance, Query.Next, id, direction, info);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int InstanceExecute(nint instance, long id, int action, nint args, int request) =>
        Dispatch(instance, Query.Execute, id, action, args);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int InstanceClear(nint instance) =>
        Dispatch(instance, Query.Clear);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int InstanceCursor(nint instance, long id, int request, nint index) =>
        Dispatch(instance, Query.Cursor, id, 0, index);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int LegacyById(long id, int mode, int request, nint list) =>
        Dispatch(0, Query.ById, id, mode, list);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int LegacyByText(long id, nint text, int request, nint list) =>
        Dispatch(0, Query.ByText, id, 0, list, text);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int LegacyFocused(long id, int type, int request, nint info) =>
        Dispatch(0, Query.Focused, id, type, info);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int LegacyNext(long id, int direction, int request, nint info) =>
        Dispatch(0, Query.Next, id, direction, info);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int LegacyExecute(long id, int action, nint args, int request) =>
        Dispatch(0, Query.Execute, id, action, args);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int LegacyClear() =>
        Dispatch(0, Query.Clear);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int LegacyCursor(long id, int request, nint index) =>
        Dispatch(0, Query.Cursor, id, 0, index);
}
