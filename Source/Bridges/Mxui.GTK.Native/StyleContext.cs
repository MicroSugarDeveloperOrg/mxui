using System;

namespace MicroSugar.Mxui.GTK.Native;

// Borrowed for the duration of a synchronous widget call. Only a registered
// provider retains a context beyond that call, for teardown after widget destroy.
internal readonly unsafe struct StyleContext
{
    private readonly IntPtr handle;
    private StyleContext(IntPtr context) => handle = context;
    internal static StyleContext? TryGet(IntPtr widget)
    {
        if (widget == IntPtr.Zero) return null;
        var context = Abi.gtk_widget_get_style_context(widget);
        return context == IntPtr.Zero ? null : new StyleContext(context);
    }

    internal static StyleContext Get(IntPtr widget) =>
        TryGet(widget) ?? throw new InvalidOperationException("No GTK style context.");

    internal bool HasClass(string name)
    {
        fixed (byte* text = Utf8.Terminated(name))
            return Abi.gtk_style_context_has_class(handle, (IntPtr)text) != 0;
    }

    internal void AddClass(string name)
    {
        fixed (byte* text = Utf8.Terminated(name))
            Abi.gtk_style_context_add_class(handle, (IntPtr)text);
    }

    internal void RemoveClass(string name)
    {
        fixed (byte* text = Utf8.Terminated(name))
            Abi.gtk_style_context_remove_class(handle, (IntPtr)text);
    }

    internal void AddProvider(CssProvider provider, uint priority) => provider.Attach(handle, priority);
}

internal sealed unsafe class CssProvider : IDisposable
{
    private IntPtr provider;
    private IntPtr context;

    internal void LoadFromData(string css)
    {
        if (provider != IntPtr.Zero) throw new InvalidOperationException("CSS already loaded.");
        var bytes = Utf8.Terminated(css);
        var value = Abi.gtk_css_provider_new();
        IntPtr error = IntPtr.Zero;
        try
        {
            int loaded;
            fixed (byte* p = bytes)
                loaded = Abi.gtk_css_provider_load_from_data(value, (IntPtr)p, (IntPtr)(bytes.Length - 1), (IntPtr)(&error));
            var message = Callbacks.TakeError(ref error);
            if (loaded == 0 || message != null) throw new InvalidOperationException(message ?? "Invalid GTK CSS.");
            provider = value;
        }
        finally { if (provider == IntPtr.Zero) Abi.g_object_unref(value); }
    }

    internal void Attach(IntPtr target, uint priority)
    {
        if (provider == IntPtr.Zero || context != IntPtr.Zero) throw new InvalidOperationException("Invalid GTK CSS attachment.");
        context = Abi.g_object_ref(target);
        Abi.gtk_style_context_add_provider(context, provider, priority);
    }

    public void Dispose()
    {
        if (context != IntPtr.Zero)
        {
            Abi.gtk_style_context_remove_provider(context, provider);
            Abi.g_object_unref(context);
            context = IntPtr.Zero;
        }
        if (provider != IntPtr.Zero) Abi.g_object_unref(provider);
        provider = IntPtr.Zero;
    }
}
