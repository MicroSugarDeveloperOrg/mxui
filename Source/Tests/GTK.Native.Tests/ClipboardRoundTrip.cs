using System;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.GTK.Native;

internal static unsafe partial class Program
{
    // Call only on an isolated test display: replacing clipboard ownership is destructive.
    private static void ClipboardRoundTrip()
    {
        var clipboard = Clipboard.Get() ?? throw new InvalidOperationException("No clipboard");
        var changes = 0;
        var watch = clipboard.Watch(() => changes++);
        clipboard.SetText("Mxui 中文");
        Check(clipboard.WaitForText() == "Mxui 中文", "clipboard UTF-8");
        PumpUntil(() => changes > 0, "clipboard owner change");
        clipboard.Unwatch(watch);
        var previous = changes;
        var weak = OfferBytes(clipboard);
        GC.Collect();
        Check(weak.IsAlive, "retained offer");
        byte[]? copy = null;
        Exception? failure = null;
        clipboard.Request("application/x-mxui-test", 64, (_, bytes) => copy = bytes, e => failure = e);
        PumpUntil(() => copy != null || failure != null, "clipboard response");
        Check(copy is { Length: 3 } && copy[0] == 1 && copy[1] == 0 && copy[2] == 255, "clipboard binary");
        int? length = null;
        clipboard.Request("application/x-mxui-test", 2, (count, bytes) =>
        {
            length = bytes.Length == 0 ? count : -1;
        }, e => failure = e);
        PumpUntil(() => length != null || failure != null, "clipboard limit");
        Check(length == 3, "oversize data not copied");
        clipboard.SetText("replacement");
        GC.Collect();
        Check(!weak.IsAlive && previous == changes, "clear callback and disconnect");
        Console.WriteLine("Private clipboard text, binary, limit and release OK");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference OfferBytes(Clipboard clipboard)
    {
        var bytes = new byte[] { 1, 0, 255 };
        Check(clipboard.Offer(new[] { "application/x-mxui-test" }, _ => bytes), "offer clipboard");
        return new WeakReference(bytes);
    }
}
