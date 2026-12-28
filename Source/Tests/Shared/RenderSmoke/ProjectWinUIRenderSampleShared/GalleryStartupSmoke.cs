using System.Reflection;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

#if MXUI_SAMPLE_SKIA_GPU
namespace MicroSugar.Mxui.RenderSample.Skia.WinUI;
#else
namespace MicroSugar.Mxui.RenderSurface.WinUI;
#endif

/// <summary>Opt-in full startup/page regression, including application-level
/// preferences before window creation. Normal gallery launches are unchanged.</summary>
internal static class GalleryStartupSmoke
{
    internal static async Task RunAsync(IMxuiApplication app)
    {
        var log = Path.Combine(Path.GetTempPath(), "mxui-winui-gallery-startup-smoke.log");
        try
        {
            Require(app.MainView is RenderSampleGalleryWindow, "Gallery startup failed.");
            var shell = (RenderSampleGalleryWindow)app.MainView!;
            var preferences = app.GetSystemUiPreferences();
            Require(preferences.Current.Contrast != SystemContrastPreference.Unknown &&
                preferences.Current.TextScaleFactor > 0 && preferences.Current.ReducedMotion.HasValue &&
                preferences.Current.ForcedColors.HasValue, "System preferences did not initialize before window creation.");
            preferences.Refresh();
            var view = Field<DrawingContentView>(shell, "_host");
            var host = Field<IRenderSurfaceHost>(view.Handler!, "_host");
            var scene = Field<DrawingScene>(shell, "_scene");
            var frames = 0;
            EventHandler painted = (_, _) => frames++;
            host.Frame += painted;
            try
            {
                host.RequestFrame(); await Settle();
                CheckFrame(0);
                foreach (var index in new[] { 2, 1, 3, 1, 2, 3, 1 })
                {
                    var before = frames;
                    var button = (Button)shell.CategoryNavigation.Children[index];
                    var peer = new ButtonAutomationPeer((Microsoft.UI.Xaml.Controls.Button)button.Handler!.PlatformView!.View!);
                    ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
                    await Settle(); CheckFrame(before);
                    Require(shell.GalleryTitle.Text!.Contains(RenderSampleGalleryPage.Categories[index]), "Native navigation did not select the page.");
                    if (index != 1) continue;
                    var point = FindButtonPoint(scene);
                    before = frames;
                    scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
                        { PointerId = 99, X = point.X, Y = point.Y, Button = MouseButton.Left });
                    scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
                        { PointerId = 99, X = point.X, Y = point.Y, Button = MouseButton.Left });
                    await Settle(); CheckFrame(before);
                    Require(Field<RenderSampleGalleryPage>(shell, "_page").PageStatus.Text == "Clicked: Default button",
                        "Drawing control input stopped after navigation.");
                }
                void CheckFrame(int before)
                {
                    if (view.LastRenderError is { } error) throw new InvalidOperationException("Gallery render failed.", error);
                    Require(frames > before, "The selected page did not produce a frame.");
                }
            }
            finally { host.Frame -= painted; }
            ((Microsoft.UI.Xaml.Window)shell.Handler!.PlatformView!.View!).Close();
            await Settle();
            Require(preferences.Current.Equals(SystemUiPreferencesSnapshot.Unknown), "System preferences remained active after close.");
            File.WriteAllText(log, $"PASS: full startup, system preferences, Typography/Input navigation, drawing clicks and close; frames={frames}.");
        }
        catch (Exception error) { File.WriteAllText(log, "FAIL: " + error); throw; }
    }
    static async Task Settle() => await Task.Delay(500);
    static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;
    static Point FindButtonPoint(DrawingScene scene)
    {
        for (var y = 8d; y < Math.Min(450, scene.LayoutRect.Height); y += 4)
        {
            var point = new Point(scene.LayoutRect.Width / 2, y);
            for (var node = scene.HitTest(point); node is not null; node = node.VisualParent)
                if (node is DrawingButton { Content: "Default button" }) return point;
        }
        throw new InvalidOperationException("Default drawing button has no visible hit region.");
    }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
