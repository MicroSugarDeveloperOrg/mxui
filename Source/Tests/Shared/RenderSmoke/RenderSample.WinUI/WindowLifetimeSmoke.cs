using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Hosting;
using CompositionTarget = Microsoft.UI.Xaml.Media.CompositionTarget;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.WinUI;
using MicroSugar.Mxui.WinUI.Rendering;

namespace MicroSugar.Mxui.RenderSurface.WinUI;

/// <summary>Opt-in native shutdown regression; normal gallery launches are unchanged.</summary>
internal static class WindowLifetimeSmoke
{
    internal static string LogPath => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-winui-lifetime-smoke.log");

    // an application removes a page without disposing it.
    private static async Task VerifyRemovedControlsAsync(IMxuiApplication app)
    {
        var root = new StackPanel(); var kept = new List<string>();
        using var window = new MicroSugar.Mxui.Window { Width = 320, Height = 240, Content = root };
        window.Show(); await Task.Delay(200);
        (string Name, Func<View> Create)[] kinds =
        [
            ("StackPanel", () => new StackPanel()), ("Grid", () => new Grid()), ("Canvas", () => new Canvas()), ("Button", () => new Button()),
            ("TextBlock", () => new TextBlock { Text = "Text" }), ("TextBox", () => new TextBox { Text = "Text" }), ("Image", () => new Image()),
            ("ScrollViewer", () => new ScrollViewer { Children = { new TextBlock { Text = "Text" } } }),
            ("DrawingContentView", () => new DrawingContentView(new DrawingScene(app) { Content = new DrawingTextBlock { Text = "Text", Theme = null } }))
        ];
        foreach (var (name, create) in kinds)
        {
            var (view, native) = Add(root, create);
            await Task.Delay(300);
            root.Children.Clear();
            for (var pass = 0; pass < 20 && (view.IsAlive || native.IsAlive); pass++)
            {
                await Task.Delay(100); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            }
            Log($"REMOVED {name}: view={view.IsAlive} native={native.IsAlive}");
            if (view.IsAlive || native.IsAlive) kept.Add(name);
        }
        window.Close();
        Require(kept.Count == 0, "Removed controls stay alive: " + string.Join(", ", kept));

        [MethodImpl(MethodImplOptions.NoInlining)]
        static (WeakReference View, WeakReference Native) Add(StackPanel root, Func<View> create)
        {
            var view = create(); root.Children.Add(view);
            return (new(view), new(view.Handler!.PlatformView!.View));
        }
    }

    // XAML hands the variant down, so only the view that starts an area gets it.
    private static async Task VerifyThemeScopeAsync()
    {
        var text = new TextBlock { Text = "Text" }; var area = new StackPanel(); var root = new StackPanel();
        area.Children.Add(text); root.Children.Add(area);
        using var window = new MicroSugar.Mxui.Window { Width = 240, Height = 160, Content = root };
        window.Show(); await Task.Delay(200);
        var label = (Microsoft.UI.Xaml.Controls.TextBlock)text.Handler!.PlatformView!.View!;
        var panel = (Microsoft.UI.Xaml.FrameworkElement)area.Handler!.PlatformView!.View!;
        byte Brightness() => ((Microsoft.UI.Xaml.Media.SolidColorBrush)label.Foreground).Color.R;
        var initial = label.ActualTheme;
        async Task Expect(ThemeVariant variant, Microsoft.UI.Xaml.ElementTheme requested, Microsoft.UI.Xaml.ElementTheme actual)
        {
            area.RequestedThemeVariant = variant; await Task.Delay(100);
            if (panel.RequestedTheme != requested || label.ActualTheme != actual || label.RequestedTheme != Microsoft.UI.Xaml.ElementTheme.Default ||
                Brightness() > 128 != (actual == Microsoft.UI.Xaml.ElementTheme.Dark))
                throw new InvalidOperationException($"Theme area {variant}: requested={panel.RequestedTheme}, actual={label.ActualTheme}, text={Brightness()}");
        }
        await Expect(ThemeVariant.Dark, Microsoft.UI.Xaml.ElementTheme.Dark, Microsoft.UI.Xaml.ElementTheme.Dark);
        await Expect(ThemeVariant.Light, Microsoft.UI.Xaml.ElementTheme.Light, Microsoft.UI.Xaml.ElementTheme.Light);
        await Expect(ThemeVariant.Default, Microsoft.UI.Xaml.ElementTheme.Default, initial);
        window.Close();
    }

    internal static async Task RunAsync()
    {
        Action<WinUIRenderSurfaceHost>? beforeDrawingStateChanged = null;
        var app = ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp())
            .UseWinUI()
            .UseRender(options => options.Register(new RenderBackendRegistration("WinUI:Software", RenderDrawingMode.Software, _ =>
            {
                var host = new WinUIRenderSurfaceHost(enableDrawing: true);
                // Subscribe before the real DrawingContentViewHandler is created,
                // so its original event snapshot can outlive synchronous retirement.
                host.StateChanged += (_, _) => beforeDrawingStateChanged?.Invoke(host);
                return host;
            }, renderer => renderer.UseWin2DRender()) { SupportsTransparentWindows = true, SupportsMultipleTransparentSurfaces = true }))
            .Build();
        app.ExitMode = AppExitMode.Never;
        // Keep the native WinUI application alive across every async phase,
        // including the interval between the last stress window and later tests.
        var pump = new Microsoft.UI.Xaml.Window { Content = new Microsoft.UI.Xaml.Controls.Grid() };
        pump.Activate();
        try { await RunCasesAsync(); }
        finally
        {
            System.IO.File.AppendAllText(LogPath, "RUNNING: closing the native lifetime pump.\n");
            pump.Close();
            System.IO.File.AppendAllText(LogPath, "RUNNING: native lifetime pump closed.\n");
        }

        async Task RunCasesAsync()
        {
            System.IO.File.WriteAllText(LogPath, "RUNNING: native composition surface lifecycle; explicit GC is a lifecycle stress, not a performance measurement.\n");
            VerifyNativeOwnerClose();
            var canvasResult = await VerifyCompositionSurfaceLifetimeAsync();
            System.IO.File.AppendAllText(LogPath, "RUNNING: drawing-handler synchronous retirement during native unload.\n");
            await VerifyDrawingHandlerRetirementAsync(observer => beforeDrawingStateChanged = observer);
            System.IO.File.AppendAllText(LogPath, "RUNNING: owned GPU synchronous retirement during native unload.\n");
            await VerifyOwnedGpuRetirementAsync();
            System.IO.File.AppendAllText(LogPath, "RUNNING: native Popup.Child mapping and synchronous window close.\n");
            VerifyPopupChildLifetime();
            System.IO.File.AppendAllText(LogPath, "RUNNING: native controls in an area with its own theme.\n");
            await VerifyThemeScopeAsync();
            System.IO.File.AppendAllText(LogPath, "RUNNING: removed controls that nobody disposes.\n");
            await VerifyRemovedControlsAsync(app);
            await VerifyNativeWindowCollectionAsync(app);
            await VerifyTransferAfterCloseAsync(app);
            using var window = new MicroSugar.Mxui.Window
            {
                Title = "Mxui window lifecycle regression", Width = 320, Height = 240,
                Content = new StackPanel()
            };
            var handler = (WindowHandler)window.Handler!;
            var native = handler.PlatformView.View!;
            var appWindow = native.AppWindow;
            var closed = false;
            var closedAck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) =>
            {
                try
                {
                    closed = true;
                    // Exercise the supported synchronous retirement from Closed,
                    // after native getters such as Window.Content are unavailable.
                    window.Dispose();
                    closedAck.TrySetResult();
                }
                catch (Exception error) { closedAck.TrySetException(error); }
            };
            native.Activate();
            await VerifyWindowVisibilityAsync(window, native);
            appWindow.Resize(new Windows.Graphics.SizeInt32(360, 260));
            native.Close();
            await closedAck.Task.WaitAsync(TimeSpan.FromSeconds(10));
            if (!closed || !window.IsDisposed || ((IViewHandler)handler).VirtualView is not null
                || ((IViewHandler)handler).PlatformView is not null)
                throw new InvalidOperationException($"Closing did not disconnect the window: closed={closed}, disposed={window.IsDisposed}, virtualView={((IViewHandler)handler).VirtualView is not null}, platformView={((IViewHandler)handler).PlatformView is not null}.");

            // Reproduce a queued notification from the old AppWindow after Closed
            // synchronously disconnected its handler. It must return before reading args.
            typeof(WindowHandler).GetMethod("AppWindow_Changed", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(handler, new object?[] { appWindow, null });
            if (handler.ScreenToLocal(0, 0) is not null)
                throw new InvalidOperationException("A disconnected window still maps screen coordinates.");
            System.IO.File.AppendAllText(LogPath, $"PASS: {canvasResult}; real drawing-handler late state notification, owned GPU unload retirement; " +
                "popup child replacement, null mapping and disconnect; hide/show visibility, native close, synchronous disposal and late AppWindow notification.\n");
        }
    }

    private static void VerifyNativeOwnerClose()
    {
        using var owner = new MicroSugar.Mxui.Window { Title = "WinUI Owner regression", Width = 380, Height = 260 };
        using var child = new MicroSugar.Mxui.Window { Title = "WinUI owned window", Width = 300, Height = 220, Owner = owner };
        try
        {
            owner.Show();
            child.Show();
            var nativeOwner = (INativeWindowOwner)child.Handler!;
            Require(nativeOwner.HasNativeOwner, "The child did not acquire a native Win32 owner.");
            child.Owner = null;
            Require(!nativeOwner.HasNativeOwner, "Clearing Owner did not detach the native Win32 owner.");
            child.Owner = owner;
            Require(nativeOwner.HasNativeOwner, "Reassigning Owner did not restore the native Win32 owner.");
            child.Close();
            Require(owner.IsVisible && owner.Handler is not null, "Closing an owned window closed its owner.");
            Log("PASS: native Win32 Owner maps, detaches, remaps, and survives child close.");
        }
        finally
        {
            child.Close();
            owner.Close();
        }
    }

    private static async Task VerifyNativeWindowCollectionAsync(IMxuiApplication app)
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        var failed = false;
        foreach (var (nested, remount) in new[] { (false, false), (false, true), (true, true) })
        {
            for (var round = 1; round <= 3; round++)
            {
                var observed = ShowWindowForCollection(app, nested);
                try
                {
                    await UntilAsync(queue, () => IsRendered(observed, 590));
                    Log($"nested={nested} remount={remount} round={round} {ReadViewport(observed)}");
                    if (remount)
                    {
                        await RemountForCollectionAsync(queue, observed);
                        Log($"remounted {ReadViewport(observed)}");
                    }
                }
                finally { CloseWindowForCollection(observed); }
                var live = "";
                for (var pass = 1; pass <= 10; pass++)
                {
                    await Task.Delay(300);
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                    live = $"window={observed.Window.IsAlive} native={observed.Native.IsAlive} view={observed.View.IsAlive} scene={observed.Scene.IsAlive} label={observed.Label.IsAlive}";
                    Log($"nested={nested} remount={remount} round={round} pass={pass}: {live}");
                    if (!observed.Window.IsAlive && !observed.Native.IsAlive && !observed.View.IsAlive &&
                        !observed.Scene.IsAlive && !observed.Label.IsAlive) break;

                }
                failed |= observed.Window.IsAlive || observed.Native.IsAlive || observed.View.IsAlive ||
                    observed.Scene.IsAlive || observed.Label.IsAlive;
                Log($"RESULT nested={nested} remount={remount} round={round}: {live}");
            }
        }
        Require(!failed, "A normally closed WinUI window retained one or more of the five tracked objects.");
    }

    private static void Log(string line)
        => System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-winui-window-collection.log"),
            line + Environment.NewLine);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WindowCloseObservation ShowWindowForCollection(IMxuiApplication app, bool nested)
    {
        var label = new DrawingTextBlock { Text = "WinUI window lifetime", Theme = null };
        var scene = new DrawingScene(app) { Content = label };
        var view = new DrawingContentView(scene);
        var window = new MicroSugar.Mxui.Window
        {
            Title = "Window lifecycle test target", Width = 630, Height = 240,
            StartPosition = StartPosition.CenterScreen, Content = nested ? new Grid { Children = { view } } : view
        };
        Require(window.Owner is null, "The ordinary window must have no owner.");
        var native = ((WindowHandler)window.Handler!).PlatformView.View!;
        var observed = new WindowCloseObservation(new(window), new(native), new(view), new(scene), new(label));
        window.Closed += (sender, _) => observed.Closed = sender is MicroSugar.Mxui.Window closing && !app.Windows.All.Contains(closing);
        window.Show();
        return observed;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsRendered(WindowCloseObservation observed, double width)
        => observed.Native.Target is Microsoft.UI.Xaml.Window { AppWindow.IsVisible: true } &&
            observed.View.Target is DrawingContentView view && observed.Scene.Target is DrawingScene scene &&
            HasPublishedDrawing(view, scene, width);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ReadViewport(WindowCloseObservation observed)
        => observed.Scene.Target is DrawingScene { SurfaceInfo: { } info }
            ? $"viewport={info.LogicalSize.Width}x{info.LogicalSize.Height} DIP; pixels={info.PixelWidth}x{info.PixelHeight}; scale={info.ScaleX}"
            : throw new InvalidOperationException("The WinUI surface did not report a viewport.");

    private static async Task RemountForCollectionAsync(DispatcherQueue queue, WindowCloseObservation observed)
    {
        var window = (MicroSugar.Mxui.Window)observed.Window.Target!;
        var view = (DrawingContentView)observed.View.Target!;
        var nativeView = (Microsoft.UI.Xaml.FrameworkElement)view.Handler!.PlatformView!.View!;
        var content = window.Content;
        window.Content = null;
        await UntilAsync(queue, () => !nativeView.IsLoaded);
        Require(!view.IsDisposed && ReferenceEquals(view.Handler?.PlatformView?.View, nativeView),
            "Temporary removal retired the reusable drawing view.");
        window.Content = content;
        window.Width = 710;
        await UntilAsync(queue, () => IsRendered(observed, 675));
        Require(ReferenceEquals(view.Handler?.PlatformView?.View, nativeView),
            "Remount did not resume the original native drawing surface.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CloseWindowForCollection(WindowCloseObservation observed)
    {
        if (observed.Native.Target is not Microsoft.UI.Xaml.Window native ||
            observed.Window.Target is not MicroSugar.Mxui.Window window)
            throw new InvalidOperationException("The ordinary native window disappeared before closing.");
        native.Close();
        Require(observed.Closed && window.Handler is null && !window.IsDisposed,
            $"Closing did not unregister or release its bridge: closed={observed.Closed}, handler={window.Handler is not null}, disposed={window.IsDisposed}.");
    }


    private static async Task VerifyTransferAfterCloseAsync(IMxuiApplication app)
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        foreach (var nested in new[] { false, true })
        {
            using var scene = new DrawingScene(app)
            {
                Content = new DrawingTextBlock { Text = "Transfer after close", Theme = null }
            };
            using var view = new DrawingContentView(scene);
            using var grid = nested ? new Grid { Children = { view } } : null;
            using var first = new Window
            {
                Title = "Original WinUI drawing window", Width = 630, Height = 240, Content = (IVirtualView?)grid ?? view
            };
            using var second = new Window { Title = "Replacement WinUI drawing window", Width = 710, Height = 240 };
            var oldWindow = ((WindowHandler)first.Handler!).PlatformView.View!;
            var newWindow = ((WindowHandler)second.Handler!).PlatformView.View!;
            try
            {
                first.Show();
                await UntilAsync(queue, () => HasPublishedDrawing(view, scene, 590));
                var oldSurface = view.Handler!.PlatformView!.View;

                oldWindow.Close();
                Require(!view.IsDisposed && view.Handler is null, "Closing the old window did not release the native drawing host.");
                if (grid is null) first.Content = null;
                else Require(grid.Children.Remove(view), "The drawing view was not in its former container.");
                Require(view.Parent is null && view.Handler is null, "Removing the old parent recreated the drawing host prematurely.");

                second.Content = view;
                second.Show();
                await UntilAsync(queue, () => HasPublishedDrawing(view, scene, 675));
                Require(!ReferenceEquals(oldSurface, view.Handler?.PlatformView?.View),
                    "The new window reused an element from the retired XAML tree.");
                Log($"TRANSFER nested={nested} PASS: same drawing view, new native surface, viewport={scene.SurfaceInfo?.LogicalSize}.");
            }
            finally
            {
                if (second.Handler is not null) newWindow.Close();
                if (first.Handler is not null) oldWindow.Close();
            }
        }
    }

    private static bool HasPublishedDrawing(DrawingContentView view, DrawingScene scene, double width)
        => scene.SurfaceInfo is { } info && info.PixelHeight > 0 && info.LogicalSize.Width >= width &&
            view.Handler?.PlatformView?.View is Microsoft.UI.Xaml.Controls.Border { Child: Microsoft.UI.Xaml.Controls.Panel root } &&
            root.Children.OfType<Microsoft.UI.Xaml.Controls.SwapChainPanel>().FirstOrDefault() is { IsLoaded: true } panel &&
            ElementCompositionPreview.GetElementChildVisual(panel) is SpriteVisual
            {
                Brush: CompositionSurfaceBrush { Surface: CompositionDrawingSurface surface }
            } && surface.Size.Width == info.PixelWidth && surface.Size.Height == info.PixelHeight;


    private sealed record WindowCloseObservation(WeakReference Window, WeakReference Native,
        WeakReference View, WeakReference Scene, WeakReference Label)
    {
        internal bool Closed;
    }

    private static async Task VerifyWindowVisibilityAsync(MicroSugar.Mxui.Window window, Microsoft.UI.Xaml.Window native)
    {
        await UntilAsync(native.DispatcherQueue, () => window.IsVisible && native.AppWindow.IsVisible);
        var transitions = new List<bool>();
        window.Hidden += (_, _) => transitions.Add(window.IsVisible);
        window.Shown += (_, _) => transitions.Add(window.IsVisible);

        for (int attempt = 0; attempt < 2; attempt++)
        {
            window.Hide();
            Require(!window.IsVisible && !native.AppWindow.IsVisible, "Hide did not synchronize WinUI window visibility.");
            window.Hide();
            window.Show();
            Require(window.IsVisible && native.AppWindow.IsVisible, "Show did not restore WinUI window visibility.");
            window.Show();
            await NativeCleanupTickAsync(native.DispatcherQueue);
        }

        Require(transitions.SequenceEqual(new[] { false, true, false, true }),
            "WinUI window visibility transitions were missing or duplicated.");
    }

    private static async Task VerifyDrawingHandlerRetirementAsync(Action<Action<WinUIRenderSurfaceHost>?> observe)
    {
        using var scene = new DrawingScene(null);
        scene.Content = new DrawingTextBox { Text = "Native unload retirement", Height = 44 };
        using var view = new DrawingContentView(scene);
        var nativeView = (Microsoft.UI.Xaml.FrameworkElement)view.Handler!.PlatformView!.View!;
        var window = new Microsoft.UI.Xaml.Window { Title = "Mxui drawing handler unload lifecycle", Content = nativeView };
        var armed = false; var retired = false;
        observe(host =>
        {
            if (!armed || host.IsVisible || !ReferenceEquals(host.PlatformView.View, nativeView)) return;
            armed = false;
            System.IO.File.AppendAllText(LogPath, "RUNNING: native-unload observer disposing DrawingContentView.\n");
            view.Dispose(); retired = true;
            System.IO.File.AppendAllText(LogPath, "RUNNING: native-unload observer disposed DrawingContentView.\n");
        });
        try
        {
            System.IO.File.AppendAllText(LogPath, "RUNNING: activating drawing-handler lifecycle window.\n");
            window.Activate();
            await UntilAsync(nativeView.DispatcherQueue, () => nativeView.IsLoaded && nativeView.XamlRoot?.IsHostVisible == true);
            System.IO.File.AppendAllText(LogPath, "RUNNING: drawing-handler native root loaded.\n");
            await NativeCleanupTickAsync(nativeView.DispatcherQueue);
            System.IO.File.AppendAllText(LogPath, "RUNNING: removing drawing-handler Window.Content.\n");
            armed = true; window.Content = null;
            System.IO.File.AppendAllText(LogPath, $"RUNNING: drawing-handler Window.Content cleared; retired={retired}.\n");
            await UntilAsync(nativeView.DispatcherQueue, () => retired);
            await NativeCleanupTickAsync(nativeView.DispatcherQueue);
            Require(view.IsDisposed && view.Handler is null && view.LastRenderError is null,
                "A native unload event snapshot accessed the retired drawing handler/input.");
            System.IO.File.AppendAllText(LogPath, "PASS: real WinUI unload synchronously disconnects DrawingContentView; late StateChanged snapshot is harmless.\n");
        }
        catch (Exception error)
        {
            System.IO.File.AppendAllText(LogPath, "FAIL before drawing-handler native close: " + error + "\n");
            throw;
        }
        finally
        {
            observe(null);
            System.IO.File.AppendAllText(LogPath, $"RUNNING: drawing-handler finally closing native Window; retired={retired}, viewDisposed={view.IsDisposed}, handlerAttached={view.Handler is not null}.\n");
            window.Close();
            System.IO.File.AppendAllText(LogPath, "RUNNING: drawing-handler native Window.Close returned.\n");
        }
    }

    private static async Task VerifyOwnedGpuRetirementAsync()
    {
        var gpu = new RetirementGpu();
        using var host = new WinUIRenderSurfaceHost(enableDrawing: true, gpuDrawing: gpu);
        var view = (Microsoft.UI.Xaml.FrameworkElement)host.PlatformView.View!;
        var window = new Microsoft.UI.Xaml.Window { Title = "Mxui owned GPU unload lifecycle", Content = view };
        var armed = false; var retired = false;
        EventHandler state = (_, _) =>
        {
            if (!armed || host.IsVisible) return;
            armed = false;
            System.IO.File.AppendAllText(LogPath, "RUNNING: native-unload observer disposing owned-GPU host.\n");
            host.Dispose(); retired = true;
            System.IO.File.AppendAllText(LogPath, "RUNNING: native-unload observer disposed owned-GPU host.\n");
        };
        host.StateChanged += state;
        try
        {
            window.Activate();
            await UntilAsync(view.DispatcherQueue, () => host.IsAvailable && host.IsVisible);
            Require(gpu.Attachments == 1, "The owned GPU did not attach through the real WinUI Loaded event.");
            armed = true; window.Content = null;
            await UntilAsync(view.DispatcherQueue, () => retired);
            await NativeCleanupTickAsync(view.DispatcherQueue);
            Require(gpu.Disposed && gpu.Detachments == 1, "OnUnloaded detached an owned GPU after synchronous disposal.");
            System.IO.File.AppendAllText(LogPath, "PASS: real WinUI unload StateChanged retires host/owned GPU; no post-disposal DetachPanel.\n");
        }
        catch (Exception error)
        {
            System.IO.File.AppendAllText(LogPath, "FAIL before owned-GPU native close: " + error + "\n");
            throw;
        }
        finally
        {
            host.StateChanged -= state;
            System.IO.File.AppendAllText(LogPath, $"RUNNING: owned-GPU finally closing native Window; retired={retired}, gpuDisposed={gpu.Disposed}.\n");
            window.Close();
            System.IO.File.AppendAllText(LogPath, "RUNNING: owned-GPU native Window.Close returned.\n");
        }
    }

    // Native WinUI remains real; this owned facet rejects the exact invalid
    // post-Dispose call, without pretending to exercise GPU rendering.
    private sealed class RetirementGpu : IWinUIGpuFrameFeature, IDisposable
    {
        public bool Disposed { get; private set; }
        public int Attachments { get; private set; }
        public int Detachments { get; private set; }
        public bool IsAvailable => !Disposed;
        public string BackendName => "Owned GPU lifetime contract";
        public bool PreservesContents => false;
        public event EventHandler? StateChanged { add { } remove { } }
        public void AttachPanel(Microsoft.UI.Xaml.Controls.SwapChainPanel panel) => Attachments++;
        public void DetachPanel()
        { ObjectDisposedException.ThrowIf(Disposed, this); Detachments++; }
        public void Dispose() => Disposed = true;
        public void ResizeGpuDrawing(RenderSurfaceInfo info) => throw new NotSupportedException();
        public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame) => throw new NotSupportedException();
        public void BeginFrame(RenderSurfaceInfo info) => throw new NotSupportedException();
        public void CompleteFrame(bool publish) => throw new NotSupportedException();
    }

    private static async Task<string> VerifyCompositionSurfaceLifetimeAsync()
    {
        var frames = 0; var detachments = 0; var sources = new List<WeakReference>();
        var queue = DispatcherQueue.GetForCurrentThread();
        for (var cycle = 0; cycle < 8; cycle++)
        {
            var result = await CompositionSurfaceAttachmentAsync(cycle);
            frames += result.Frames; detachments += result.Detachments; sources.Add(result.Surface);
            // Explicit collection exercises lifetime cleanup, never timing.
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            for (var tick = 0; tick < 2; tick++) await NativeCleanupTickAsync(queue);
        }
        return $"8 native composition attachments, {frames} actual frames, {detachments} visual detachments; " +
            $"{sources.Count(source => !source.IsAlive)}/{sources.Count} retired surface wrappers collected after lifecycle stress";
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<(int Frames, int Detachments, WeakReference Surface)> CompositionSurfaceAttachmentAsync(int cycle)
    {
        var host = new WinUIRenderSurfaceHost(enableDrawing: true);
        var rejected = new InvalidOperationException("Expected lifecycle frame rejection."); var rejectFrame = false;
        Rect? paintedBounds = null;
        var updates = new List<string>();
        using var diagnostics = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.Stage == "WinUI.Canvas.PartialSubmission") updates.Add(sample.Subject);
        });
        IRenderSurfaceRenderer renderer = new DrawingRenderer((drawing, info, frame) =>
        {
            paintedBounds = frame.Damage;
            drawing.FillRectangle(new Rect(info.LogicalSize), MicroSugar.Mxui.Media.Color.FromArgb(128, 30, 90, 180));
            if (rejectFrame) throw rejected;
        }).UseWin2DRender();
        CompositionDrawingSurface? first = null, second = null;
        var panel = ((IWinUISwapChainPanelFeature)host).Panel;
        var nativeView = (Microsoft.UI.Xaml.Controls.Border)host.PlatformView.View!;
        var window = new Microsoft.UI.Xaml.Window { Title = "Mxui native composition lifecycle", Content = nativeView };
        var frames = 0;
        try
        {
            host.SetFrame(new Rect(0, 0, 439, 294)); window.Activate();
            await UntilAsync(nativeView.DispatcherQueue, () => host.IsAvailable && host.IsVisible && host.Info.PixelWidth > 0);
            renderer.Attach(host);
            await PaintAsync();
            first = PublishedSurface(); var retired = new WeakReference(first);
            await PaintAsync();
            second = PublishedSurface();
            Require(!ReferenceEquals(first, second), "A frame overwrote the currently published composition surface.");
            await PaintAsync();
            Require(ReferenceEquals(first, PublishedSurface()), "Stable frames did not reuse their bounded composition surface pair.");
            Require(host.GetFeature<IRenderSurfaceDamageFeature>() is not null, "The Win2D software surface did not advertise damage.");
            var dirty = new Rect(24.1, 19.3, 31.4, 21.5);
            await PaintAsync(damage: dirty);
            Require(paintedBounds is { } repaint && repaint.Left <= dirty.Left && repaint.Top <= dirty.Top &&
                repaint.Right >= dirty.Right && repaint.Bottom >= dirty.Bottom &&
                repaint.Width - dirty.Width <= 2 / host.Info.ScaleX && repaint.Height - dirty.Height <= 2 / host.Info.ScaleY,
                $"The Win2D raster was not limited to pixel-aligned damage. Requested={dirty}, actual={paintedBounds}.");
            Require(ReferenceEquals(first, PublishedSurface()), "Partial submission replaced the current composition surface.");
            Require(updates.Count == 1, "Partial painting must commit exactly one native composition update.");
            rejectFrame = true; await PaintAsync(expectRejection: true, damage: dirty); rejectFrame = false;
            Require(ReferenceEquals(first, PublishedSurface()), "A rejected frame replaced the published composition surface.");
            await PaintAsync(damage: dirty);
            Require(paintedBounds is null && !ReferenceEquals(first, PublishedSurface()),
                "Repair after an aborted partial raster did not repaint and publish a full frame.");
            Require(host.RequestRecovery(), "The software host rejected resource recovery.");
            Require(host.GetFeature<IRenderSurfaceDamageFeature>() is null, "The old generation advertised damage after recovery.");
            await PaintAsync(damage: dirty);
            Require(paintedBounds is null, "Resource recovery must submit a full frame before accepting partial updates.");
            Require(updates.Count == 1, "Aborted, repaired, and recovered frames must not commit partial native updates.");
            System.IO.File.AppendAllText(LogPath, $"RUNNING: attachment {cycle + 1}, native update {updates[0]} px, followed by abort and full repair.\n");
            first = second = null; // Do not keep retired surface owners alive through resize/close.
            foreach (var size in new[] { new Size(503, 321), new Size(439, 294) })
            {
                host.SetFrame(new Rect(size));
                // XAML rounds allocations to the display's physical pixels.
                // Wait for the requested allocation, then verify real pixels below.
                await UntilAsync(nativeView.DispatcherQueue, () =>
                    Math.Abs(host.Info.LogicalSize.Width - size.Width) <= 1 &&
                    Math.Abs(host.Info.LogicalSize.Height - size.Height) <= 1);
                System.IO.File.AppendAllText(LogPath, $"RUNNING: attachment {cycle + 1}, resize requested={size}, " +
                    $"actual={host.Info.LogicalSize}, pixels={host.Info.PixelWidth}x{host.Info.PixelHeight}, scale={host.Info.ScaleX}x{host.Info.ScaleY}.\n");
                await PaintAsync(damage: dirty);
                Require(paintedBounds is null, "A new surface size must be painted in full.");
                VerifySurfaceGeometry();
            }
            renderer.Detach(); window.Content = null;
            await UntilAsync(nativeView.DispatcherQueue, () => !host.IsAvailable);
            Require(ElementCompositionPreview.GetElementChildVisual(panel) is null, "Unloading retained the presentation visual.");
            window.Content = nativeView;
            await UntilAsync(nativeView.DispatcherQueue, () => host.IsAvailable && host.IsVisible);
            renderer.Attach(host); await PaintAsync(); VerifySurfaceGeometry();
            System.IO.File.AppendAllText(LogPath, $"RUNNING: attachment {cycle + 1}, {frames} actual Win2D frames; retiring composition surface and native tree.\n");
            renderer.Detach(); host.Dispose();
            Require(ElementCompositionPreview.GetElementChildVisual(panel) is null, "Disposal retained the presentation visual.");
            return (frames, 2, retired);

            CompositionDrawingSurface PublishedSurface()
                => ElementCompositionPreview.GetElementChildVisual(panel) is SpriteVisual { Brush: CompositionSurfaceBrush { Surface: CompositionDrawingSurface surface } }
                    ? surface : throw new InvalidOperationException("The native host did not publish its composition surface.");

            void VerifySurfaceGeometry()
            {
                var surface = PublishedSurface();
                Require(surface.Size.Width == host.Info.PixelWidth && surface.Size.Height == host.Info.PixelHeight &&
                    surface.PixelFormat == Microsoft.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized &&
                    surface.AlphaMode == Microsoft.Graphics.DirectX.DirectXAlphaMode.Premultiplied,
                    "The resized composition surface lost its physical dimensions or premultiplied alpha.");
                var visual = (SpriteVisual)ElementCompositionPreview.GetElementChildVisual(panel);
                Require(visual.Size.X == (float)host.Info.LogicalSize.Width && visual.Size.Y == (float)host.Info.LogicalSize.Height,
                    "The presentation visual lost its logical dimensions.");
            }

            async Task PaintAsync(bool expectRejection = false, Rect? damage = null)
            {
                var painted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                EventHandler frame = (_, _) =>
                {
                    try
                    {
                        renderer.Resize(host.Info);
                        try { renderer.Render(new RenderFrame(++frames, TimeSpan.Zero, TimeSpan.Zero, damage)); }
                        catch (InvalidOperationException error) when (expectRejection && ReferenceEquals(error, rejected))
                        { painted.TrySetResult(); return; }
                        Require(!expectRejection, "The lifecycle rejection did not reach the real renderer.");
                        if (!nativeView.DispatcherQueue.TryEnqueue(() => painted.TrySetResult()))
                            throw new InvalidOperationException("Native lifecycle dispatcher closed.");
                    }
                    catch (Exception error) { painted.TrySetException(error); throw; }
                };
                host.Frame += frame;
                try { host.RequestFrame(); await painted.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
                finally { host.Frame -= frame; }
                if (host.LastError is { } error) throw new InvalidOperationException("Native lifecycle frame failed.", error);
            }
        }
        finally
        {
            try { renderer.Detach(); }
            finally
            {
                try { host.Dispose(); }
                finally { window.Close(); renderer = null!; host = null!; first = second = null; panel = null!; nativeView = null!; window = null!; }
            }
        }
    }

    private static async Task UntilAsync(DispatcherQueue queue, Func<bool> ready)
    {
        if (ready()) return;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timer = queue.CreateTimer(); timer.Interval = TimeSpan.FromMilliseconds(10);
        void Tick(DispatcherQueueTimer _, object args)
        { try { if (ready()) completion.TrySetResult(); } catch (Exception error) { completion.TrySetException(error); } }
        timer.Tick += Tick; timer.Start();
        try { await completion.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        finally { timer.Stop(); timer.Tick -= Tick; }
    }

    private static async Task NativeCleanupTickAsync(DispatcherQueue queue)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<object>? rendering = null;
        rendering = (_, _) =>
        {
            CompositionTarget.Rendering -= rendering;
            if (!queue.TryEnqueue(DispatcherQueuePriority.Low, () => completion.TrySetResult()))
                completion.TrySetException(new InvalidOperationException("Native cleanup dispatcher closed."));
        };
        CompositionTarget.Rendering += rendering;
        try { await completion.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        finally { CompositionTarget.Rendering -= rendering; }
    }

    private static void VerifyPopupChildLifetime()
    {
        using var first = new StackPanel();
        using var second = new StackPanel();
        using var popup = new MicroSugar.Mxui.Popup { Child = first };
        var handler = (PopupHandler)popup.Handler!;
        var native = handler.PlatformView.View!;
        var firstElement = (Microsoft.UI.Xaml.UIElement)first.Handler!.PlatformView!.View!;
        var secondElement = (Microsoft.UI.Xaml.UIElement)second.Handler!.PlatformView!.View!;
        Require(ReferenceEquals(native.Child, firstElement), "Popup did not attach its first native child.");

        popup.Child = second;
        Require(ReferenceEquals(native.Child, secondElement), "Popup did not replace its native child.");
        popup.Child = null;
        Require(native.Child is null, "Clearing Popup.Child retained the native child.");

        popup.Child = first;
        popup.Dispose();
        Require(native.Child is null, "Disconnect retained the retired popup's native child.");
        Require(!first.IsDisposed && !second.IsDisposed, "Popup disconnect disposed borrowed content.");
        // Detaching the popup must release native parentage without destroying
        // content the application still owns and can reuse elsewhere.
        var parent = new Microsoft.UI.Xaml.Controls.Grid();
        parent.Children.Add(firstElement);
        parent.Children.Add(secondElement);
        Require(parent.Children.Count == 2, "Retired popup content could not be reparented.");
        parent.Children.Clear();
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
