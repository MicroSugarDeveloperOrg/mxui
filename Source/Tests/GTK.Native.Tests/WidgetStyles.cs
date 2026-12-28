using System;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void WidgetStyles()
    {
        using var label = Widget.FromHandle(gtk_label_new(IntPtr.Zero), NativeOwnership.Transfer);
        var context = StyleContext.Get(label.Handle);
        context.AddClass("mxui-test");
        Check(context.HasClass("mxui-test"), "add class");
        context.RemoveClass("mxui-test");
        Check(!context.HasClass("mxui-test"), "remove class");

        using var css = new CssProvider();
        bool rejected = false;
        try { css.LoadFromData("* { not-a-real-property: 0; }"); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "CSS syntax error");
        css.LoadFromData("/* 中文 */ label { color: red; }");
        context.AddProvider(css, 600);
        Abi.gtk_widget_destroy(label.Handle);
        label.Dispose();
        css.Dispose();
        css.Dispose();
        Console.WriteLine("CSS parse, attach, release after destroy OK");
    }
}
