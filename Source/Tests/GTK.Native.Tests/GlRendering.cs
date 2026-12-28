using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;

internal static unsafe partial class Program
{
    private static void GlRendering()
    {
        using var window = new Window { Title = "GLArea" };
        using var area = Widget.FromHandle(Abi.gtk_gl_area_new(), NativeOwnership.Transfer);
        GlArea.Configure(area.Handle, depth: true, alpha: false);
        int count = 0;
        var render = new RenderSignal(area.Handle, () => ++count);
        window.SetDefaultSize(640, 420);
        window.Add(area);
        window.ShowAll();
        Check(GlArea.MakeCurrent(area.Handle), "GL context");
        Abi.gtk_gl_area_queue_render(area.Handle);
        PumpUntil(() => count > 0, "GLArea render");
        render.Disconnect(area.Handle);
        int previous = count;
        Abi.gtk_gl_area_queue_render(area.Handle);
        for (int i = 0; i < 80; ++i) { Abi.gtk_main_iteration_do(0); Thread.Sleep(2); }
        Check(count == previous, "GLArea disconnect");
        Console.WriteLine("GLArea render and disconnect OK");
    }
}
