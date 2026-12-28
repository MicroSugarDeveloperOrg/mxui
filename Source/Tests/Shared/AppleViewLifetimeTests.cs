using Foundation;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering.Hosting;
#if IOS
using UIKit;
using MicroSugar.Mxui.iOS.Rendering;
using MicroSugar.Mxui.iOS;
using NativeView = UIKit.UIView;

UIApplication.Main(args, null, typeof(LifetimeDelegate));

[Register(nameof(LifetimeDelegate))]
public sealed class LifetimeDelegate : MxuiApplicationDelegate { }

[Register(nameof(AppleRenderTestScene)), Preserve(AllMembers = true)]
public sealed class AppleRenderTestScene : MxuiWindowSceneDelegate
{
    protected override Task<bool> StartApplicationAsync() =>
        ApplicationBuilder.UseMxuiApp<LifetimeApplication>().UseRender().UseIOS().Build().RunAsync();
}
#else
using AppKit;
using MicroSugar.Mxui.macOS.Rendering;
using MicroSugar.Mxui.macOS;
using NativeView = AppKit.NSView;

[DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
static extern uint CGMainDisplayID();

if (CGMainDisplayID() == 0)
{
    Console.WriteLine("SKIP C259: no display");
    return;
}
await ApplicationBuilder.UseMxuiApp<LifetimeApplication>().UseRender().UseMacOS().Build().RunAsync();
#endif

// Run with -p:MxuiTestViewLifetime=true in a separate application lifetime.
// No test calls Dispose on a view. Timers unwind the owning stack between steps.
internal sealed class LifetimeApplication : MxuiApplication
{
    private static readonly string[] Types =
    [
        "StackPanel", "Grid", "Canvas", "Button", "TextBlock", "TextBox", "Image",
        "ScrollViewer", "DrawingContentView"
    ];
    private const int MaxRounds = 20;
    private readonly List<WeakReference> pages = new();
    private StackPanel root = null!;
    private WeakReference view = null!, wrapper = null!, handler = null!;
    private int index = -1, round, pageCount, failures;
    private nint slot;

    // A collected NSObject wrapper alone does not establish native deallocation.
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC)] private static extern nint objc_initWeak(nint slot, nint obj);
    [DllImport(ObjC)] private static extern nint objc_loadWeakRetained(nint slot);
    [DllImport(ObjC)] private static extern void objc_destroyWeak(nint slot);
    [DllImport(ObjC)] private static extern void objc_release(nint obj);

    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<IVirtualView?> OnCreating()
    {
        root = new StackPanel();
        var window = new Window { Title = "C259", Width = 460, Height = 300, Content = root };
        Later(.65, Collect);
        return Task.FromResult<IVirtualView?>(window);
    }

    private static void Log(string message)
    {
        Console.WriteLine("C259 " + message);
        Console.Out.Flush();
    }

    private static void Later(double delay, Action action) =>
        NSTimer.CreateScheduledTimer(delay, _ =>
        {
            try { action(); }
            catch (Exception error)
            {
                Log("ERROR " + error);
                Environment.Exit(2);
            }
        });

    private View Make(string kind) => kind switch
    {
        "StackPanel" => new StackPanel(),
        "Grid" => new Grid(),
        "Canvas" => new Canvas(),
        "Button" => new Button { Content = "x" },
        "TextBlock" => new TextBlock { Text = "x" },
        "TextBox" => new TextBox { Text = "x" },
        "Image" => new Image(),
        "ScrollViewer" => new ScrollViewer(),
        "DrawingContentView" => new DrawingContentView(new DrawingScene(this)
        {
            Content = new DrawingTextBlock { Text = "x", Theme = null }
        }),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static NativeView Native(View item) => (NativeView)item.Handler!.PlatformView!.View!;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Create(string kind, bool attach)
    {
        var item = Make(kind);
        item.Background = new SolidColorBrush(Colors.Red);
        var native = Native(item);
        slot = Marshal.AllocHGlobal(IntPtr.Size);
        Marshal.WriteIntPtr(slot, 0);
        if (objc_initWeak(slot, native.Handle) == 0) throw new InvalidOperationException("No native view");
        view = new(item);
        wrapper = new(native);
        handler = new(item.Handler);
        Log($"start {index} {kind} {attach} {native.GetType().Name}");
        if (attach) root.Children.Add(item);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Remove(View item)
    {
        var native = Native(item);
        if (native.Window is null) throw new InvalidOperationException("Not mounted");
        CheckCallback(item);
        root.Children.Remove(item);
        if (native.Superview is not null) throw new InvalidOperationException("Not detached");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Swap()
    {
        if (pageCount > 0) Remove((StackPanel)pages[^Types.Length].Target!);
        if (pageCount == 50)
        {
            Collect();
            return;
        }
        var page = new StackPanel();
        pages.Add(new(page));
        foreach (var kind in Types.Skip(1))
        {
            var item = Make(kind);
            pages.Add(new(item));
            page.Children.Add(item);
        }
        root.Children.Add(page);
        pageCount++;
        Later(.06, Swap);
    }

    private static void CheckCallback(View item)
    {
        if (item is Button button)
        {
            int clicks = 0;
            button.Click += (_, _) => clicks++;
#if IOS
            ((UIButton)Native(item)).SendActionForControlEvents(UIControlEvent.TouchUpInside);
#else
            ((NSButton)Native(item)).PerformClick(Native(item));
#endif
            if (clicks != 1) throw new InvalidOperationException($"Received {clicks} clicks");
            Log("live button");
        }
        if (item is TextBox text)
        {
#if IOS
            var field = (UITextField)Native(item);
            field.Text = "edited";
            field.SendActionForControlEvents(UIControlEvent.EditingChanged);
#else
            var field = (NSTextField)Native(item);
            field.StringValue = "edited";
            NSNotificationCenter.DefaultCenter.PostNotificationName(NSControl.TextDidChangeNotification, field);
#endif
            if (text.Text != "edited") throw new InvalidOperationException("Missing edit");
            Log("live edit");
        }
    }

    private void Next()
    {
        if (++index == Types.Length * 2)
        {
            Log($"DONE failures={failures}");
            Later(.2, () => Environment.Exit(failures == 0 ? 0 : 1));
            return;
        }
        round = 0;
        Create(Types[index / 2], index % 2 == 1);
        Later(.12, () =>
        {
            if (index % 2 == 1) Remove((View)view.Target!);
            Collect();
        });
    }

    // UIKit/AppKit finalizers may enqueue work on the main thread.
    private void Collect() => Task.Run(() =>
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        NSRunLoop.Main.BeginInvokeOnMainThread(() => Later(.055, Check));
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Check()
    {
        round++;
        if (index < 0)
        {
            if (round < MaxRounds) { Collect(); return; }
            round = 0;
            int alive = pages.Count(p => p.IsAlive);
            Log($"pages={pageCount} heap={GC.GetTotalMemory(false)} alive={alive}/{pages.Count}");
            if (pageCount == 0) { Swap(); return; }
            if (alive != 0) failures++;
            Next();
            return;
        }

        var handle = objc_loadWeakRetained(slot);
        bool native = handle != 0;
        if (native) objc_release(handle);
        Log($"round {index} {round} {view.IsAlive} {handler.IsAlive} {wrapper.IsAlive} {native}");
        if (view.IsAlive || handler.IsAlive || wrapper.IsAlive || native)
        {
            if (round < MaxRounds) { Collect(); return; }
            failures++;
        }
        objc_destroyWeak(slot);
        Marshal.FreeHGlobal(slot);
        Later(.03, Next);
    }
}
