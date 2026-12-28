using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    private static void ProfileGalleryWork(string name, Action action)
    {
        var stages = new Dictionary<string, (int Count, double Milliseconds)>();
        var callbacks = new Dictionary<string, (int Count, double Milliseconds)>();
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        using (RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            stages.TryGetValue(sample.Stage, out var previous);
            stages[sample.Stage] = (previous.Count + 1, previous.Milliseconds + sample.Elapsed.TotalMilliseconds);
            if (sample.Stage == "Styles.Batch.Callback")
            {
                callbacks.TryGetValue(sample.Subject, out var callback);
                callbacks[sample.Subject] = (callback.Count + 1, callback.Milliseconds + sample.Elapsed.TotalMilliseconds);
            }
        })) action();
        watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"{name}: {watch.Elapsed.TotalMilliseconds:F2} ms; {bytes / 1048576d:F2} MiB");
        foreach (var stage in stages.OrderByDescending(pair => pair.Value.Milliseconds).Take(12))
            Console.WriteLine($"  {stage.Key}: {stage.Value.Milliseconds:F2} ms / {stage.Value.Count}");
        foreach (var callback in callbacks.OrderByDescending(pair => pair.Value.Milliseconds).Take(5))
            Console.WriteLine($"  callback {callback.Key}: {callback.Value.Milliseconds:F2} ms / {callback.Value.Count}");
    }
}
