using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void Controls()
    {
        int before = finalized;
        using (var window = new Window { Title = "GTK3 中文" })
        using (var box = new Box(true, 6))
        using (var button = new Button { Label = "提交" })
        using (var label = new Label { Text = "文字" })
        using (var entry = new Entry { PlaceholderText = "输入" })
        using (var area = new DrawingArea())
        {
            window.SetDefaultSize(640, 420);
            window.Add(box);
            foreach (Widget item in new Widget[] { window, box, button, label, entry, area })
            {
                Abi.g_object_weak_ref(item.Handle, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Finalized, IntPtr.Zero);
                if (item != window && item != box) box.PackStart(item, item == area, true, 0);
            }
            int clicks = 0, edits = 0, errors = 0;
            var click = button.Connect("clicked", () => clicks++, _ => errors++);
            var changed = entry.Connect("changed", () => edits++, _ => errors++);
            window.ShowAll();
            area.QueueDraw();
            for (int i = 0; i < 100 && Abi.gtk_events_pending() != 0; i++) Abi.gtk_main_iteration_do(0);
            Check(Abi.gtk_widget_get_visible(window.Handle) != 0 && area.AllocatedHeight > 10 && box.AllocatedWidth >= 640, "allocation");
            Check(window.Title == "GTK3 中文" && button.Label == "提交" && label.Text == "文字" && entry.PlaceholderText == "输入", "UTF-8 properties");
            button.Click();
            entry.Text = "内容😀";
            Check(clicks == 1 && edits == 1 && entry.Text == "内容😀", "control signals");
            entry.Disconnect(changed);
            button.Disconnect(click);
            entry.Text = "";
            button.Click();
            Check(errors == 0 && clicks == 1 && edits == 1, "disconnect");
            int unmapped = 0, unrealized = 0;
            using var unmap = area.SubscribeUnmap(() => { if (!area.IsMapped) unmapped++; }, _ => errors++);
            using var unrealize = area.SubscribeUnrealize(() => { if (!area.IsRealized) unrealized++; }, _ => errors++);
            using var removed = area.SubscribeUnmap(() => errors++, _ => errors++);
            removed.Dispose();
            box.Remove(area);
            Check(unmapped == 1 && unrealized == 1 && errors == 0, "after unmap and unrealize, unsubscribe");
            Check(Abi.gtk_widget_get_parent(area.Handle) == IntPtr.Zero, "remove");
        }
        for (int i = 0; i < 100 && Abi.gtk_events_pending() != 0; i++) Abi.gtk_main_iteration_do(0);
        Check(finalized == before + 6, $"released {finalized - before}/6");
        Console.WriteLine("GTK3 window/box/button/entry/label/area: allocation, text, signals, release 6/6");
    }
}
