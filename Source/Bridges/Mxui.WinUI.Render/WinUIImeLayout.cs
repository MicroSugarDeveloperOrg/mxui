using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinUI.Rendering;

// A margin change moves the XAML proxy without editing its text. Tell the focused
// TSF context to query its bounds again, without activating a new thread manager.
internal static unsafe class WinUIImeLayout
{
    private const int ThreadManagerGetFocus = 7;
    private const int DocumentManagerGetTop = 6;
    private const int OwnerServicesOnLayoutChange = 3;
    private static readonly Guid ContextOwnerServices = new("b23eb630-3e1c-11d3-a745-0050040ab407");

    [DllImport("msctf.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int TF_GetThreadMgr(out nint manager);

    // Both TSF getters have the ABI HRESULT (IUnknown*, interface**).
    private static bool TryGet(nint instance, int slot, out nint value)
    {
        nint result = 0;
        var get = (delegate* unmanaged[Stdcall]<nint, nint*, int>)(*(void***)instance)[slot];
        int hr = get(instance, &result);
        value = result;
        return hr >= 0 && result != 0;
    }

    internal static void NotifyLayoutChanged()
    {
        nint manager = 0, document = 0, context = 0, services = 0;
        try
        {
            if (TF_GetThreadMgr(out manager) < 0 || manager == 0 ||
                !TryGet(manager, ThreadManagerGetFocus, out document) ||
                !TryGet(document, DocumentManagerGetTop, out context) ||
                Marshal.QueryInterface(context, in ContextOwnerServices, out services) < 0 || services == 0)
                return;

            var notify = (delegate* unmanaged[Stdcall]<nint, int>)(*(void***)services)[OwnerServicesOnLayoutChange];
            _ = notify(services);
        }
        finally
        {
            if (services != 0) Marshal.Release(services);
            if (context != 0) Marshal.Release(context);
            if (document != 0) Marshal.Release(document);
            if (manager != 0) Marshal.Release(manager);
        }
    }
}
