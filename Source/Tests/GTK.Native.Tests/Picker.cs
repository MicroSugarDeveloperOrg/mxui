using System;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void Picker()
    {
        using var parent = new Window();
        foreach (var action in new[] { FileChooserAction.Open, FileChooserAction.Save, FileChooserAction.SelectFolder })
        {
            using var picker = new FileChooserNative(parent.Handle, action, "确认");
            Check(picker.Action == action, "picker mode");
            picker.Title = "测试";
            picker.SetCurrentFolder(System.IO.Path.GetTempPath());
            if (action == FileChooserAction.Save) picker.CurrentName = "中文.txt";
            if (action == FileChooserAction.Open) picker.SelectMultiple = true;
            if (action != FileChooserAction.SelectFolder)
            {
                var filter = new FileFilter { Name = "文本" };
                filter.AddPattern("*.txt");
                filter.AddMimeType("text/plain");
                picker.AddFilter(filter);
                picker.ClearFilters();
                picker.AddFilter(filter);
            }
            bool hidden = false;
            var timeout = MainLoop.Timeout(250, () =>
            {
                hidden = true;
                Abi.gtk_native_dialog_hide(picker.Handle);
                return false;
            });
            try { Check(picker.Run() != -3 && hidden, "native picker dismiss"); }
            finally { if (!hidden) MainLoop.Remove(timeout); }
            picker.Dispose();
        }
        Console.WriteLine("Open, save, folder GTK native picker OK");
    }
}
