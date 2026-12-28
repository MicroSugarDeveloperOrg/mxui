global using Microsoft.VisualStudio.TestTools.UnitTesting;
using CoreGraphics;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Media;
using Foundation;
using MicroSugar.Mxui.ContractTests;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
#if IOS
using UIKit;
namespace MicroSugar.Mxui.iOS.Rendering.Tests;
#else
using AppKit;
namespace MicroSugar.Mxui.macOS.Rendering.Tests;
#endif

internal static partial class AppleTextAccessTests
{
    private static void Mounted(IRenderSurfaceHost host, bool gpu)
    {
        using var lifetime = host;
        using var scene = new DrawingScene(null);
        var probe = new TextLayoutAccessContract.Probe();
        scene.Children.Add(probe);
        scene.SizeChanged += (_, _) => { probe.Measure(120, 40); probe.Arrange(new Rect(0, 0, 120, 40)); };
        var renderer = scene.CreateRenderer();
        using var controller = new RenderSurfaceController(host) { Renderer = gpu ? renderer.UseGpu2DRender() : renderer };
        scene.OnLoaded();
        var bounds = new CGRect(0, 0, 240, 120);
#if IOS
        using var window = new UIWindow(UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().First());
        using var root = new UIViewController();
        window.RootViewController = root;
        var view = (UIView)host.PlatformView.View!;
        view.Frame = bounds;
        root.View!.AddSubview(view);
        window.Hidden = false;
#else
        using var window = new NSWindow(bounds, NSWindowStyle.Borderless, NSBackingStore.Buffered, false);
        var view = (NSView)host.PlatformView.View!;
        view.Frame = bounds;
        window.ContentView = view;
        window.Center();
        // An occluded test surface cannot draw. Keep it visible without taking focus or mouse input.
        window.IgnoresMouseEvents = true;
        window.Level = NSWindowLevel.Floating;
        window.OrderFrontRegardless();
#endif
        try
        {
            TextLayoutAccessContract.VerifyMounted(scene, probe, () =>
            {
                int draws = probe.Checked.Count(s => s == "draw");
                controller.InvalidateVisual();
                var timeout = System.Diagnostics.Stopwatch.StartNew();
                while (probe.Checked.Count(s => s == "draw") == draws && controller.LastError is null && timeout.ElapsedMilliseconds < 3000)
                {
#if IOS
                    NSRunLoop.Current.RunUntil(NSDate.FromTimeIntervalSinceNow(0.01));
#else
                    var app = NSApplication.SharedApplication;
                    var next = app.NextEvent((NSEventMask)ulong.MaxValue, NSDate.FromTimeIntervalSinceNow(0.01), NSRunLoopMode.Default, true);
                    if (next is not null) app.SendEvent(next);
                    app.UpdateWindows();
                    if (host is MacOSRenderSurfaceHost software) software.RefreshState();
#endif
                }
                Assert.IsTrue(probe.Checked.Count(s => s == "draw") > draws || controller.LastError is not null,
                    $"{host.GetType().Name} timed out. Available={host.Surface.IsAvailable}, visible={host.IsVisible}");
                Assert.IsNull(controller.LastError, controller.LastError?.ToString());
            });
            if (!gpu) VerifyActivation(host);
            if (Environment.GetEnvironmentVariable("MXUI_TEST_KEYFRAMES") == "1")
            {
                var feature = host.Surface.GetFeature<IRenderSurfaceIndependentCompositionFeature>();
                Console.WriteLine($"C230 {host.GetType().Name} {feature?.Backend ?? "no independent composition"}");
                if (!gpu)
                {
#if IOS
                    // Let UIKit finish the simulator's launch transition before sampling.
                    NSRunLoop.Current.RunUntil(NSDate.FromTimeIntervalSinceNow(1));
                    const int windowId = 0;
#else
                    var windowId = window.WindowNumber;
#endif
                    CaptureSpring(feature!, (int)windowId);
                }
            }
        }
        finally
        {
#if IOS
            window.Hidden = true;
            view.RemoveFromSuperview();
#else
            window.OrderOut(null);
#endif
            controller.Dispose();
            host.Dispose();
        }
        using var kept = probe.Kept;
        Assert.IsFalse(kept!.IsCurrent);
    }

    private static void VerifyActivation(IRenderSurfaceHost host)
    {
        var activation = host.Surface.GetFeature<IRenderSurfaceIndependentCompositionActivationFeature>();
        Assert.IsNotNull(activation);
        var feature = host.Surface.GetFeature<IRenderSurfaceIndependentCompositionFeature>()!;
        using var root = feature.CreateLayer(new Rect(0, 0, 10, 10), _ => { });
        using var sibling = feature.CreateLayer(new Rect(10, 0, 10, 10), _ => { });
        var opacity = CompositionVisual.OpacityProperty;
        sibling.SetValue(opacity, 0);
        var show = new IndependentCompositionInitialValue(sibling, opacity, 1);
        var x = CompositionVisual.OffsetXProperty;
        var group = new IndependentCompositionAnimationGroup(
            [new IndependentDoubleAnimation(x, 0, 10, TimeSpan.FromSeconds(1), CompositionEasing.Linear)], [new(x, 0)]);
        Assert.ThrowsExactly<ArgumentException>(() => activation.StartAnimationGroup(root, group, [show, show]));
        Assert.ThrowsExactly<NotSupportedException>(() => activation.StartAnimationGroup(root, group,
            [show, new(sibling, CompositionVisual.RotationAngleXProperty, 10), new(sibling, CompositionVisual.RotationAngleYProperty, 10)]));
        using var playback = activation.StartAnimationGroup(root, group, [show]);
        Assert.ThrowsExactly<InvalidOperationException>(() => activation.StartSpring(sibling, new(x, 0, 10), [new(root, x, 0)]));
        using var spring = activation.StartSpring(sibling, new(x, 0, 10), [show]);
    }

    // The clock travels 100 points in the same group as the spring. A window
    // capture therefore measures the phase without relying on screenshot latency.
    private static void CaptureSpring(IRenderSurfaceIndependentCompositionFeature feature, int windowId)
    {
        using var reference = feature.CreateLayer(new Rect(120, 4, 10, 10),
            c => c.FillRectangle(new Rect(0, 0, 10, 10), Color.FromRgb(0, 255, 255)));
        using var marker = feature.CreateLayer(new Rect(120, 4, 10, 10),
            c => c.FillRectangle(new Rect(0, 0, 10, 10), Color.FromRgb(255, 0, 255)));
        var frames = Enumerable.Range(0, 101).Select(i =>
        {
            double t = i / 100d;
            return new IndependentKeyFrame(t, 18 * (1 - Math.Exp(-2 * t) * Math.Cos(10 * t)));
        }).ToArray();
        var x = CompositionVisual.OffsetXProperty;
        var y = CompositionVisual.OffsetYProperty;
        var duration = TimeSpan.FromSeconds(1);
        using var handle = ((IIndependentCompositionGroupLayer)marker).StartAnimationGroup(new(
            [new IndependentDoubleAnimation(x, frames, duration, holdFinalValue: true),
             new IndependentDoubleAnimation(y, 0, 100, duration, CompositionEasing.Linear, holdFinalValue: true)],
            [new(x, 0), new(y, 0)]));
        CoreAnimation.CATransaction.Flush();
        Console.WriteLine($"C230 BLOCK {windowId}");
        Console.Out.Flush();
        Thread.Sleep(1000);
        Console.WriteLine("C230 RESUME");
    }
}
