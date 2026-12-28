using System.Runtime.CompilerServices;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;

// Advance on the UI thread, letting the native event loop run between steps. Never
// keep the view itself in the iterator state machine, even across a single yield.
internal sealed class ViewLifetimeChecks(StackPanel root, Func<object, Func<bool>> watch,
    Action collectNative, Action<string> log)
{
    private static readonly string[] Kinds =
        ["StackPanel", "Grid", "Canvas", "Button", "TextBlock", "TextBox", "Image", "ScrollViewer", "DrawingContentView"];

    private sealed record Observation(WeakReference View, Func<bool> NativeAlive);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Observation Create(string kind, bool mount)
    {
        View view = kind switch
        {
            "StackPanel" => new StackPanel(), "Grid" => new Grid(), "Canvas" => new Canvas(),
            "Button" => new MicroSugar.Mxui.Button { Content = "x" },
            "TextBlock" => new TextBlock { Text = "x" }, "TextBox" => new TextBox { Text = "x" },
            "Image" => new Image(), "ScrollViewer" => new ScrollViewer(),
            "DrawingContentView" => new DrawingContentView(new DrawingScene { Content = new DrawingButton { Content = "OK" } }),
            _ => throw new ArgumentException(kind)
        };
        view.Width = 140;
        view.Height = 80;
        view.Background = new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Colors.Red);
        var observation = new Observation(new WeakReference(view), watch(view.Handler!.PlatformView!.View!));
        if (mount) root.Children.Add(view);
        return observation;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Remove() => root.Children.Clear();

    private void Collect()
    {
        GC.Collect();
        if (!OperatingSystem.IsBrowser()) GC.WaitForPendingFinalizers();
        collectNative();
    }

    internal IEnumerable<int> Run()
    {
        int failures = 0;
        foreach (var kind in Kinds)
        foreach (var mount in new[] { false, true })
        {
            var observed = Create(kind, mount);
            if (mount) { yield return 100; Remove(); }
            yield return 10;
            int rounds = 0;
            do
            {
                // Allow the Android scroll bar's initial fade message to leave the queue.
                yield return OperatingSystem.IsAndroid() && kind == "ScrollViewer" && mount ? 180 : 10;
                Collect();
                yield return 25;
                rounds++;
            } while (rounds < 20 && (observed.View.IsAlive || observed.NativeAlive()));
            var managed = observed.View.IsAlive;
            var native = observed.NativeAlive();
            log($"{kind} mounted={mount} rounds={rounds} managed={managed} native={native}");
            if (managed || native) failures++;
        }

        var pages = new List<Observation>();
        for (int page = 0; page <= 50; page++)
        {
            if (page > 0)
            {
                pages.Add(Create(page % 2 == 0 ? "Button" : "TextBlock", true));
                yield return 40;
                Remove();
            }
            if (page % 10 != 0) continue;
            for (int pass = 0; pass < 5; pass++)
            {
                yield return 15;
                Collect();
                yield return 25;
            }
            log($"pages={page} heap={GC.GetTotalMemory(false)} views={pages.Count(x => x.View.IsAlive)} native={pages.Count(x => x.NativeAlive())}");
        }
        if (failures != 0 || pages.Any(x => x.View.IsAlive || x.NativeAlive()))
            throw new InvalidOperationException($"Uncollected controls: {failures} cases. See page counts above.");
    }
}
