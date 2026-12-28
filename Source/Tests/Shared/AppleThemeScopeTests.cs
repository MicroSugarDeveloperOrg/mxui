using Foundation;
using System.Runtime.InteropServices;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;
#if IOS
using UIKit;
using MicroSugar.Mxui.iOS.Rendering;
using MicroSugar.Mxui.iOS;
using NativeView = UIKit.UIView;

UIApplication.Main(args, null, typeof(ThemeScopeDelegate));

[Register(nameof(ThemeScopeDelegate))]
public sealed class ThemeScopeDelegate : MxuiApplicationDelegate { }

[Register(nameof(AppleRenderTestScene)), Preserve(AllMembers = true)]
public sealed class AppleRenderTestScene : MxuiWindowSceneDelegate
{
    protected override Task<bool> StartApplicationAsync() =>
        ApplicationBuilder.UseMxuiApp<ThemeScopeApplication>().UseRender().UseIOS().Build().RunAsync();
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
    Console.WriteLine("SKIP C271: no display");
    return;
}
await ApplicationBuilder.UseMxuiApp<ThemeScopeApplication>().UseRender().UseMacOS().Build().RunAsync();
#endif

// Run with -p:MxuiTestThemeScope=true in a separate application lifetime.
internal sealed class ThemeScopeApplication : MxuiApplication
{
    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    private static NativeView Native(View view) => (NativeView)view.Handler!.PlatformView!.View!;

    private static void Later(double delay, Action check) => NSTimer.CreateScheduledTimer(delay, _ =>
    {
        try { check(); }
        catch (Exception e) { Console.WriteLine(e); Environment.Exit(2); }
    });

    private static StackPanel Panel(bool dark)
    {
        var area = new StackPanel { Width = 340, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            Background = new SolidColorBrush(dark ? Colors.Black : Colors.White) };
        area.Children.Add(new TextBlock { Text = dark ? "Dark area" : "Light area", Height = 32 });
        area.Children.Add(new Button { Width = 160, Content = "Button", Height = 38 });
        area.Children.Add(new TextBox { Width = 280, Text = "Editable text", Height = 36 });
        area.Children.Add(new TextBox { Width = 280, Placeholder = "Placeholder", Height = 36 });
        area.Children.Add(new TextBlock { Text = "Explicit blue", Foreground = Colors.DodgerBlue, Height = 30 });
        return area;
    }

    private static void Check(View view, bool dark)
    {
#if IOS
        var actual = Native(view).TraitCollection.UserInterfaceStyle == UIUserInterfaceStyle.Dark;
#else
        var actual = Native(view).EffectiveAppearance.Name == NSAppearance.NameDarkAqua;
#endif
        if (actual != dark) throw new InvalidOperationException($"Wrong appearance on {view.GetType().Name}: dark={actual}");
    }

    private static NSObject TextColor(View label) =>
#if IOS
        ((UILabel)Native(label)).TextColor!;
#else
        ((NSTextField)Native(label)).TextColor!;
#endif

    protected override Task<IVirtualView?> OnCreating()
    {
        RequestedThemeVariant = ThemeVariant.Light;
        var root = new StackPanel();
        var first = Panel(true);
        var second = Panel(false);
        root.Children.Add(first);
        root.Children.Add(second);
        var label = new TextBlock { Text = "Move between areas", Height = 28 };
        first.Children.Add(label);
        var colored = (TextBlock)second.Children[4];
        NSObject? originalColor = null;
        var window = new Window { Title = "C271", Width = 360, Height = 460, Content = root };
#if !IOS
        Later(.4, () => Native(root).Window!.OrderFrontRegardless());
#endif
        Later(1, () =>
        {
            Check(root, false);
            originalColor = TextColor(colored);
            foreach (var child in first.Children) Check((View)child, true);
            foreach (var child in second.Children) Check((View)child, false);
#if !IOS
            Console.WriteLine($"WINDOW {Native(root).Window!.WindowNumber}");
#endif
            Console.WriteLine("READY initial");
            Console.Out.Flush();
        });
        Later(3, () =>
        {
            RequestedThemeVariant = ThemeVariant.Dark;
            first.Children.Remove(label);
            second.Children.Add(label);
        });
        Later(4, () =>
        {
            Check(root, true);
            Check(first, true);
            Check(label, false);
            second.RequestedThemeVariant = ThemeVariant.Dark;
        });
        Later(5, () =>
        {
            Check(label, true);
            if (!TextColor(colored).Equals(originalColor)) throw new InvalidOperationException("Explicit foreground changed.");
            colored.Foreground = null;
            if (TextColor(colored).Equals(originalColor)) throw new InvalidOperationException("Foreground did not reset.");
            second.RequestedThemeVariant = ThemeVariant.Default;
        });
        Later(6, () =>
        {
#if IOS
            if (Native(second).OverrideUserInterfaceStyle != UIUserInterfaceStyle.Unspecified)
#else
            if (Native(second).Appearance != null)
#endif
                throw new InvalidOperationException("Scope did not restore native inheritance.");
            Check(label, true);
            var system = SystemTheme.GetCurrentTheme();
            RequestedThemeVariant = ThemeVariant.Default;
            Later(.5, () =>
            {
                if (SystemTheme.GetCurrentTheme() != system) throw new InvalidOperationException("App request changed system theme.");
                Check(root, system == MicroSugar.Mxui.SystemTheme.Dark);
                Check(label, system == MicroSugar.Mxui.SystemTheme.Dark);
                Check(first, true);
                Console.WriteLine("PASS C304");
                Environment.Exit(0);
            });
            Console.WriteLine("PASS C271");
        });
        return Task.FromResult<IVirtualView?>(window);
    }
}
