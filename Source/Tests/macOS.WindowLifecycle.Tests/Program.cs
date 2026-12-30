using System.Runtime.CompilerServices;
using AppKit;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.macOS;
using MicroSugar.Mxui.macOS.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

await ApplicationBuilder.UseMxuiApp<WindowLifecycleApplication>().UseMacOS().UseRender().Build().RunAsync();

internal sealed class WindowLifecycleApplication : MxuiApplication
{
    private Observation? _closedWindow;

    private int _running;
    private int _stopping;
    protected override void OnRunning() => _running++;

    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping()
    {
        _stopping++;
        return Task.FromResult(true);
    }
    protected override Task<bool> OnStopped()
    {
        Console.WriteLine($"OnRunning={_running} OnStopping={_stopping} OnStopped");
        if (_running != 1 || _stopping != 1) Environment.Exit(1);
        return Task.FromResult(true);
    }

    protected override Task<IVirtualView?> OnCreating()
    {
        _ = RunProbeAsync();
        return Task.FromResult<IVirtualView?>(new Window { Title = "Mxui lifecycle test" });
    }

    private async Task RunProbeAsync()
    {
        await Task.Delay(800).ConfigureAwait(false);
        NSApplication.SharedApplication.BeginInvokeOnMainThread(OpenWindow);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OpenWindow()
    {
        if (Environment.GetCommandLineArgs().Contains("--dialogs"))
        {
            WindowDialogTests.Run(Environment.GetCommandLineArgs().Contains("--quit"));
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--placement"))
        {
            WindowPlacementProbe.Run();
            return;
        }
        var label = new DrawingTextBlock { Text = "Ordinary window lifetime", Theme = null };
        var scene = new DrawingScene(this) { Content = label };
        var content = new DrawingContentView(scene);
        var window = new Window
        {
            Title = "Window lifecycle test target", Width = 630, Height = 240,
            StartPosition = StartPosition.CenterScreen, Content = content
        };
        var native = (NSWindow)window.Handler!.PlatformView!.View!;
        _closedWindow = new(new(window), new(native), new(content), new(scene), new(label));
        window.Closed += WindowClosed;
        window.Show();
        _ = CloseNativeWindowAsync(_closedWindow);
    }

    private async Task CloseNativeWindowAsync(Observation sample)
    {
        await Task.Delay(450).ConfigureAwait(false);
        NSApplication.SharedApplication.BeginInvokeOnMainThread(() => CloseNativeWindow(sample));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CloseNativeWindow(Observation sample)
    {
        if (!sample.Native.TryGetTarget(out var window) || !window.IsVisible)
        {
            Console.Error.WriteLine("The native window did not show.");
            Environment.Exit(1);
            return;
        }

        Console.WriteLine($"Closing native window isKey={window.IsKeyWindow}");
        window.PerformClose(null);
        _ = CheckClosedAsync(sample);
    }

    private void WindowClosed(object? sender, EventArgs args)
    {
        if (sender is Window window && !Windows.All.Contains(window) && _closedWindow is { } sample)
            sample.Closed = true;
    }

    private async Task CheckClosedAsync(Observation sample)
    {
        for (var pass = 1; pass <= 10; pass++)
        {
            await Task.Delay(300).ConfigureAwait(false);
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            var alive = sample.Alive();
            Console.WriteLine($"pass={pass} closed={sample.Closed} {alive}");
            if (sample.Closed && !alive.Any)
            {
                NSApplication.SharedApplication.BeginInvokeOnMainThread(() =>
                {
                    if (_running != 1)
                    {
                        Console.Error.WriteLine($"Expected OnRunning once before quit, got {_running}.");
                        Environment.Exit(1);
                    }
                    NSApplication.SharedApplication.Terminate(null);
                });
                return;
            }
        }

        Console.Error.WriteLine("The closed window graph still has live references.");
        Environment.Exit(1);
    }

    private sealed record Observation(WeakReference<Window> Window, WeakReference<NSWindow> Native,
        WeakReference<DrawingContentView> View, WeakReference<DrawingScene> Scene, WeakReference<DrawingTextBlock> Label)
    {
        public volatile bool Closed;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal (bool Any, string Details) Alive()
        {
            var window = Window.TryGetTarget(out _);
            var native = Native.TryGetTarget(out _);
            var view = View.TryGetTarget(out _);
            var scene = Scene.TryGetTarget(out _);
            var label = Label.TryGetTarget(out _);
            return (window || native || view || scene || label,
                $"window={window} native={native} view={view} scene={scene} label={label}");
        }
    }
}
