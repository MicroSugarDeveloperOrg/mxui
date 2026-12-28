using System;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void EntryAndLabel()
    {
        using var label = new Label { Text = "一\n二", Wrap = true, LineWrapMode = 2, Ellipsize = 3, Lines = 2, Xalign = 0.5f };
        Check(label.Wrap && label.LineWrapMode == 2 && label.Ellipsize == 3 &&
            label.Lines == 2 && label.Xalign == 0.5f, "label layout");
        using var entry = new Entry { Text = "A😀中B", MaxLength = 6, Xalign = 1, Visibility = false, IsEditable = false };
        Check(entry.MaxLength == 6 && entry.Xalign == 1 && !entry.Visibility && !entry.IsEditable, "entry options");
        entry.IsEditable = true;
        entry.Visibility = true;
        entry.InputPurpose = 2;
        entry.InputHints = 128;
        Check(entry.InputPurpose == 2 && entry.InputHints == 128, "entry input hints");
        int notifications = 0;
        var notify = Callbacks.ConnectNotify(entry.Handle, "cursor-position",
            new Callbacks.Operation((_, _) => notifications++, ex => Console.Error.WriteLine(ex)));
        entry.SelectRegion(3, 1);
        Check(entry.GetSelectionBounds(out var a, out var b) && a == 1 && b == 3 && entry.Position == 1, "reverse selection");
        entry.DeleteSelection();
        int offset = 1;
        entry.InsertText("好😀", ref offset);
        Check(entry.Text == "A好😀B" && offset == 3 && notifications > 0, "UTF-8 byte length and character position");
        entry.Disconnect(notify);
        int before = notifications;
        entry.Position = 0;
        Check(before == notifications, "selection disconnect");
        Console.WriteLine("Entry Unicode editing and label layout OK");
    }
}
