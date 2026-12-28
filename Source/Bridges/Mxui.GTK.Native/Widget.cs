using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

/// <summary>A GTK-thread lease on one native widget reference. Dispose on that thread.</summary>
public class Widget : IDisposable
{
    private IntPtr handle;

    internal Widget(IntPtr value, NativeOwnership ownership)
    {
        GtkThread.Check();
        if (value == IntPtr.Zero) throw new ArgumentNullException(nameof(value));
        if (ownership != NativeOwnership.Borrowed && ownership != NativeOwnership.Transfer)
            throw new ArgumentOutOfRangeException(nameof(ownership));
        if (Abi.g_type_check_instance_is_a(value, Abi.gtk_widget_get_type()) == 0)
            throw new ArgumentException("Expected a live GTK3 widget.", nameof(value));

        bool floating = Abi.g_object_is_floating(value) != 0;
        if (ownership == NativeOwnership.Borrowed)
        {
            if (floating)
                throw new ArgumentException("Cannot borrow a floating reference. Use Transfer instead.", nameof(ownership));
            Abi.g_object_ref(value);
        }
        else if (floating) Abi.g_object_ref_sink(value);
        handle = value;
    }

    /// <summary>The caller must pass a live GtkWidget*. Borrowed requires a non-floating reference. Transfer consumes one reference on success.</summary>
    public static Widget FromHandle(IntPtr handle, NativeOwnership ownership) => new(handle, ownership);

    internal IntPtr LiveHandle { get { GtkThread.Check(); return handle; } }

    public IntPtr Handle
    {
        get
        {
            GtkThread.Check();
            return handle != IntPtr.Zero ? handle : throw new ObjectDisposedException(nameof(Widget));
        }
    }

    public bool IsRealized => Abi.gtk_widget_get_realized(Handle) != 0;
    public bool IsMapped => Abi.gtk_widget_get_mapped(Handle) != 0;
    public bool IsVisible => Abi.gtk_widget_get_visible(Handle) != 0;
    public int ScaleFactor => Abi.gtk_widget_get_scale_factor(Handle);

    /// <summary>Translates widget coordinates within a common GTK hierarchy.</summary>
    public bool TryTranslateCoordinates(Widget target, int x, int y, out int targetX, out int targetY)
        => Allocation.Translate(Handle, (target ?? throw new ArgumentNullException(nameof(target))).Handle,
            x, y, out targetX, out targetY);

    /// <summary>Draws this widget into memory at its device scale. Returns null while unmapped.</summary>
    public WidgetImage? Capture()
    {
        if (!IsMapped) return null;
        var scale = ScaleFactor;
        using var surface = new Cairo.Drawing.ImageSurface(Cairo.Drawing.Format.Argb32,
            checked(AllocatedWidth * scale), checked(AllocatedHeight * scale));
        if (surface.Status != Cairo.Drawing.Status.Success)
            throw new InvalidOperationException("Could not allocate the widget image.");
        using (var context = new Cairo.Drawing.Context(surface))
        {
            context.Scale(scale, scale);
            Abi.gtk_widget_draw(Handle, context.Handle);
            if (context.Status != Cairo.Drawing.Status.Success)
                throw new InvalidOperationException("Could not draw the widget.");
        }
        return new WidgetImage(surface);
    }

    public bool HorizontalExpand
    {
        get => Abi.gtk_widget_get_hexpand(Handle) != 0;
        set => Abi.gtk_widget_set_hexpand(Handle, value ? 1 : 0);
    }
    public bool VerticalExpand
    {
        get => Abi.gtk_widget_get_vexpand(Handle) != 0;
        set => Abi.gtk_widget_set_vexpand(Handle, value ? 1 : 0);
    }
    /// <summary>Set only before realization.</summary>
    public bool HasWindow
    {
        get => Abi.gtk_widget_get_has_window(Handle) != 0;
        set => Abi.gtk_widget_set_has_window(Handle, value ? 1 : 0);
    }
    /// <summary>A new reference to the parent. Dispose it on the GTK thread.</summary>
    public Widget? Parent
    {
        get
        {
            var parent = Abi.gtk_widget_get_parent(Handle);
            return parent == IntPtr.Zero ? null : FromHandle(parent, NativeOwnership.Borrowed);
        }
    }
    public void Show() => Abi.gtk_widget_show(Handle);

    public int AllocatedWidth => Abi.gtk_widget_get_allocated_width(Handle);
    public int AllocatedHeight => Abi.gtk_widget_get_allocated_height(Handle);
    public void SetSizeRequest(int width, int height) => Abi.gtk_widget_set_size_request(Handle, width, height);
    public void SetWidthRequest(int width) => WidgetLayout.Width(Handle, width);
    public void SetHeightRequest(int height) => WidgetLayout.Height(Handle, height);

    /// <summary>Keep the returned subscription alive. Runs after GTK has unmapped this widget.</summary>
    public IDisposable SubscribeUnmap(Action callback, Action<Exception> error) =>
        new Subscription(this, "unmap", callback, error);

    /// <summary>Keep the returned subscription alive. Runs after GTK has released the native window.</summary>
    public IDisposable SubscribeUnrealize(Action callback, Action<Exception> error) =>
        new Subscription(this, "unrealize", callback, error);

    private sealed class Subscription : IDisposable
    {
        private readonly Widget widget;
        private readonly Action callback;
        private readonly Action<Exception> error;
        private UIntPtr id;

        internal Subscription(Widget widget, string signal, Action callback, Action<Exception> error)
        {
            this.widget = widget;
            this.callback = callback ?? throw new ArgumentNullException(nameof(callback));
            this.error = error ?? throw new ArgumentNullException(nameof(error));
            var weak = new WeakReference<Subscription>(this);
            var operation = new Callbacks.Operation((_, _) =>
            {
                if (weak.TryGetTarget(out var target)) target.callback();
            }, ex =>
            {
                if (weak.TryGetTarget(out var target)) target.error(ex);
            });
            id = Callbacks.ConnectSimple(widget.Handle, signal, operation, after: true);
            if (id == UIntPtr.Zero) throw new InvalidOperationException("Failed to connect " + signal);
        }

        public void Dispose()
        {
            widget.Disconnect(id);
            id = UIntPtr.Zero;
        }
    }

    public void ShowAll() => Abi.gtk_widget_show_all(Handle);

    internal UIntPtr Connect(string name, Action action, Action<Exception> error) =>
        Callbacks.ConnectSimple(Handle, name, new Callbacks.Operation((_, _) => action(), error));

    internal void Disconnect(UIntPtr id)
    {
        GtkThread.Check();
        // Native destruction already invalidated all signal connections.
        if (handle == IntPtr.Zero) return;
        if (id != UIntPtr.Zero && Abi.g_signal_handler_is_connected(Handle, id) != 0)
            Abi.g_signal_handler_disconnect(Handle, id);
    }

    internal static IntPtr Create(Func<IntPtr> factory)
    {
        GtkThread.Check();
        return factory();
    }

    internal virtual void BeforeRelease(IntPtr owned) { }

    // Post the lease itself: derived widgets must also release their auxiliary
    // references on the GTK thread. A borrowed widget owns one ref, not destruction.
    ~Widget()
    {
        if (handle == IntPtr.Zero) return;
        try { MainLoop.Idle(ReleaseOnGtkThread); }
        catch (Exception) { /* The main context may already be gone during shutdown. */ }
    }

    private bool ReleaseOnGtkThread()
    {
        Dispose();
        return false;
    }

    internal void DisposeOnDestroy(Action<Exception> error)
    {
        var target = new WeakReference<Widget>(this);
        Connect("destroy", () => { if (target.TryGetTarget(out var widget)) widget.Dispose(); }, error);
    }

    public void Dispose()
    {
        GtkThread.Check();
        GC.SuppressFinalize(this);
        var owned = handle;
        handle = IntPtr.Zero;
        if (owned == IntPtr.Zero) return;
        try { BeforeRelease(owned); }
        finally { Abi.g_object_unref(owned); }
    }
}
