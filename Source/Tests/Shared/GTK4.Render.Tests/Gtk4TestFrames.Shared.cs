using System.Diagnostics;

namespace MicroSugar.Mxui.ContractTests;

internal static class Gtk4TestFrames
{
    internal static bool WaitUntil(Func<bool> predicate)
    {
        var context = GLib.MainContext.Default();
        var watch = Stopwatch.StartNew();
        while (!predicate() && watch.ElapsedMilliseconds < 3000)
        {
            for (var dispatch = 0; dispatch < 100 && context.Pending(); dispatch++)
                context.Iteration(false);
            Thread.Sleep(1);
        }
        return predicate();
    }
}
