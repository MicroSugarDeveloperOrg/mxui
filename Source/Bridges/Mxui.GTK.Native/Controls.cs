using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

public static class GtkApplication
{
    /// <summary>Initialize once on the GTK UI thread.</summary>
    public static void Initialize() => GtkThread.Initialize();
}

public class Container : Widget
{
    internal Container(IntPtr handle, NativeOwnership ownership) : base(handle, ownership) { }
    public void Add(Widget child) => Abi.gtk_container_add(Handle, child.Handle);
    public void Remove(Widget child) => Abi.gtk_container_remove(Handle, child.Handle);
}

public sealed unsafe class Window : Container
{
    private readonly bool ownsWindow;
    // GTK's toplevel list owns the initial reference. Hold a separate lease until Dispose.
    public Window() : this(Create(() => Abi.gtk_window_new(0))) => ownsWindow = true;
    internal Window(string title) : this() => Title = title;
    internal Window(IntPtr existing) : base(existing, NativeOwnership.Borrowed) { }
    internal override void BeforeRelease(IntPtr owned)
    {
        if (ownsWindow) Abi.gtk_widget_destroy(owned);
    }

    /// <summary>Returns a new lease on the transient parent, or null. Dispose the lease after use.</summary>
    public Window? GetTransientFor()
    {
        var parent = Abi.gtk_window_get_transient_for(Handle);
        return parent == IntPtr.Zero ? null : new Window(parent);
    }

    /// <summary>Sets the transient parent without taking ownership. Pass null to detach.</summary>
    public void SetTransientFor(Window? parent) =>
        Abi.gtk_window_set_transient_for(Handle, parent?.Handle ?? IntPtr.Zero);

    public bool Modal
    {
        get => Abi.gtk_window_get_modal(Handle) != 0;
        set => Abi.gtk_window_set_modal(Handle, value ? 1 : 0);
    }

    public string Title
    {
        get => Utf8.Read(Abi.gtk_window_get_title(Handle)) ?? string.Empty;
        set { fixed (byte* p = Utf8.Terminated(value)) Abi.gtk_window_set_title(Handle, (IntPtr)p); }
    }
    public new void Add(Widget child) => base.Add(child);
    public void SetDefaultSize(int width, int height) => Abi.gtk_window_set_default_size(Handle, width, height);
}

public sealed class Box : Container
{
    public Box(bool vertical, int spacing) : base(Create(() => Abi.gtk_box_new(vertical ? 1 : 0, spacing)), NativeOwnership.Transfer) { }
    public void PackStart(Widget child, bool expand, bool fill, int spacing) =>
        PackStart(child, expand, fill, checked((uint)spacing));
    public void PackStart(Widget child, bool expand, bool fill, uint padding) =>
        Abi.gtk_box_pack_start(Handle, child.Handle, expand ? 1 : 0, fill ? 1 : 0, padding);
    public new void Remove(Widget child) => base.Remove(child);
}

public sealed unsafe class Button : Widget
{
    public Button() : base(Create(Abi.gtk_button_new), NativeOwnership.Transfer) { }
    internal Button(string label) : this() => Label = label;
    public string Label
    {
        get => Utf8.Read(Abi.gtk_button_get_label(Handle)) ?? string.Empty;
        set { fixed (byte* p = Utf8.Terminated(value)) Abi.gtk_button_set_label(Handle, (IntPtr)p); }
    }
    public void Click() => Abi.gtk_button_clicked(Handle);
}

public sealed unsafe partial class Label : Widget
{
    public Label() : base(Create(() => Abi.gtk_label_new(IntPtr.Zero)), NativeOwnership.Transfer) { }
    public string Text
    {
        get => Utf8.Read(Abi.gtk_label_get_text(Handle)) ?? string.Empty;
        set { fixed (byte* p = Utf8.Terminated(value)) Abi.gtk_label_set_text(Handle, (IntPtr)p); }
    }
}

public sealed unsafe partial class Entry : Widget
{
    public Entry() : base(Create(Abi.gtk_entry_new), NativeOwnership.Transfer) { }
    public string Text
    {
        get => Utf8.Read(Abi.gtk_entry_get_text(Handle)) ?? string.Empty;
        set { fixed (byte* p = Utf8.Terminated(value)) Abi.gtk_entry_set_text(Handle, (IntPtr)p); }
    }
    public string PlaceholderText
    {
        get => Utf8.Read(Abi.gtk_entry_get_placeholder_text(Handle)) ?? string.Empty;
        set { fixed (byte* p = Utf8.Terminated(value)) Abi.gtk_entry_set_placeholder_text(Handle, (IntPtr)p); }
    }
}

public sealed class DrawingArea : Widget
{
    public DrawingArea() : base(Create(Abi.gtk_drawing_area_new), NativeOwnership.Transfer) { }
    public void QueueDraw() => Abi.gtk_widget_queue_draw(Handle);
}

public sealed class Calendar : Widget
{
    public Calendar() : base(Create(Abi.gtk_calendar_new), NativeOwnership.Transfer) { }
}
