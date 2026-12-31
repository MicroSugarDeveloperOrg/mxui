using System.Runtime.InteropServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.WinUI;
using MicroSugar.Mxui.WinUI.Rendering;
using MxWindow = MicroSugar.Mxui.Window;
using XamlApplication = Microsoft.UI.Xaml.Application;
using XamlWindow = Microsoft.UI.Xaml.Window;

namespace MicroSugar.Mxui.WindowActivationProbe.WinUI;

// Usage: WindowActivation.WinUI.Tests.exe <casing|buttons|hide-dispose|hide-close|sibling|toggle|animations|all> [--gpu] [--graceful] [--log path]
public partial class App : XamlApplication
{
    private string _log = Path.Combine(AppContext.BaseDirectory, "activation-probe.log");
    private int _failures;

    public App() => InitializeComponent();

    protected override async void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        var command = Environment.GetCommandLineArgs().Skip(1).ToArray();
        var gpu = command.Contains("--gpu");
        var logIndex = Array.IndexOf(command, "--log");
        if (logIndex >= 0 && logIndex + 1 < command.Length) _log = command[logIndex + 1];
        var scenario = command.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) && a != _log) ?? "all";
        Write($"START scenario={scenario} backend={(gpu ? "NativeGpu" : "Software")} pid={Environment.ProcessId}");
        try
        {
            if (scenario == "casing")
            {
                var app = ApplicationBuilder.UseMxuiApp<ButtonApplication>().UseWinUI().Build();
                app.ExitMode = AppExitMode.Never;
                await app.RunAsync();
                using var window = (MxWindow)MxuiApplication.SharedApplication.MainView;
                using var box = new TextBox { Text = "aBc" };
                window.Content = box;
                await Frames();
                var editor = (Microsoft.UI.Xaml.Controls.TextBox)box.Handler!.PlatformView!.View!;
                editor.Select(1, 1);
                box.CharacterCasing = CharacterCasing.Upper;
                Check("preserve text and selection", editor.Text == "aBc" && editor.SelectionStart == 1 && editor.SelectionLength == 1);
                Check("upper", editor.CharacterCasing == Microsoft.UI.Xaml.Controls.CharacterCasing.Upper);
                box.Text = "cOdE";
                await Frames();
                Check("code " + editor.Text, editor.Text == "cOdE" && box.Text == "cOdE");
                box.IsPassword = true;
                Check("password", editor.CharacterCasing == Microsoft.UI.Xaml.Controls.CharacterCasing.Normal);
                box.CharacterCasing = CharacterCasing.Lower;
                box.IsPassword = false;
                Check("lower", editor.CharacterCasing == Microsoft.UI.Xaml.Controls.CharacterCasing.Lower && editor.Text == "cOdE");
                box.Select(1, 2);
                box.ReplaceSelection("Hi");
                await Frames();
                Check("only replace selection", editor.Text == "chiE" && editor.SelectionStart == 3);
                editor.Undo();
                await Frames();
                Check("one undo", editor.Text == "cOdE" && box.Text == editor.Text);
                window.Close();
                Write("casing verified");
            }
            else if (scenario == "buttons")
            {
                await VerifyButtons();
            }
            else
            {
                var builder = ApplicationBuilder.UseMxuiApp<ProbeApplication>().UseWinUI().UseRender();
                if (gpu) builder.UseNativeGPURender();
                await builder.Build().RunAsync();
                await Task.Delay(800);
                var owner = (MxWindow)MxuiApplication.SharedApplication.MainView;
                if (scenario is "hide-dispose" or "all") await HideThenDispose(owner, close: false);
                if (scenario is "hide-close" or "all") await HideThenDispose(owner, close: true);
                if (scenario is "sibling" or "all") await SiblingTopMost(owner);
                if (scenario is "toggle" or "all") await ToggleCanActivate(owner);
                if (scenario is "animations" or "all") await IndependentAnimations(owner);
                // Give deferred native work (composition, swap chains, queued messages) time to run.
                for (var i = 0; i < 20; i++) await Task.Delay(100);
            }
        }
        catch (Exception error) { Write("EXCEPTION " + error); _failures += 100; }
        Write($"EXIT {_failures}");
        if (!command.Contains("--graceful")) Environment.Exit(_failures);
        // Ordinary shutdown: XAML tears down every remaining window, so native work left behind
        // by disposed windows runs here. A native crash replaces the exit code.
        Environment.ExitCode = _failures;
        Exit();
    }

    private async Task VerifyButtons()
    {
        var app = ApplicationBuilder.UseMxuiApp<ButtonApplication>().UseWinUI().Build();
        app.ExitMode = AppExitMode.Never;
        var panel = ButtonApplication.Panel;
        var before = panel.Measures;
        await app.RunAsync();
        using var window = (MxWindow)MxuiApplication.SharedApplication.MainView;
        var buttons = panel.Children.Cast<Button>().ToArray();
        await NextLayout();
        // One retry for each button would measure the panel at least once per button.
        Check($"{buttons.Length} buttons took {panel.Measures - before} layouts", panel.Measures - before < buttons.Length / 2);
        var initial = buttons.Select(SizeOf).ToArray();
        window.Width += 80;
        await Frames();
        for (int i = 0; i < 2; i++)
        {
            var resized = SizeOf(buttons[i]);
            Check($"button {i} first {initial[i]} resized {resized}",
                initial[i].Width > 0 && initial[i].Height > 0 && initial[i] == resized);
        }
        using var second = new MxWindow { Width = 480, Height = 300, CanActivate = false };
        panel.Children.Remove(buttons[0]);
        second.Content = new StackPanel { Children = { buttons[0] } };
        second.Show();
        await Frames();
        Check("button in second window", SizeOf(buttons[0]) == initial[0]);
        second.Close();
        window.Close();
        Write("buttons verified");

        static (double Width, double Height) SizeOf(Button button)
        {
            var view = (Microsoft.UI.Xaml.Controls.Button)button.Handler!.PlatformView!.View!;
            return (view.ActualWidth, view.ActualHeight);
        }

        static Task NextLayout()
        {
            var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Rendering(object? sender, object args)
            {
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= Rendering;
                rendered.SetResult();
            }
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += Rendering;
            return rendered.Task;
        }
    }

    private sealed class ButtonApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(new MxWindow
        {
            Width = 480, Height = 300, CanActivate = false,
            Content = Panel
        });

        internal static readonly CountingPanel Panel = Create();
        private static CountingPanel Create()
        {
            var panel = new CountingPanel { Children = { new Button { Content = "One" }, new Button { Content = "Second button" } } };
            // Their size is known in the end, yet Content is set first and cannot be measured: they wait as well.
            for (var i = 0; i < 38; i++) panel.Children.Add(new Button { Content = "Button " + i, Width = 100, Height = 4 });
            return panel;
        }
    }

    private sealed class CountingPanel : StackPanel
    {
        internal int Measures;
        protected override Size MeasureOverride(Size constraint) { Measures++; return base.MeasureOverride(constraint); }
    }

    private async Task HideThenDispose(MxWindow owner, bool close)
    {
        var child = Child(owner, "hide-" + (close ? "close" : "dispose"), topMost: false, canActivate: false);
        child.Show(); await Frames();
        var hwnd = Hwnd(child);
        Check("shown visible", IsWindowVisible(hwnd));
        child.Hide(); await Frames();
        Check("hidden", !IsWindowVisible(hwnd));
        if (close) child.Close(); else child.Dispose();
        await Frames();
        Write($"  after {(close ? "Close" : "Dispose")}: IsWindow={IsWindow(hwnd)} exStyle=0x{GetWindowLongPtrW(hwnd, -20):X}");
        if (close) { child.Dispose(); await Frames(); Write($"  after Dispose: IsWindow={IsWindow(hwnd)}"); }
        Check("native window destroyed", !IsWindow(hwnd));
    }

    private async Task SiblingTopMost(MxWindow owner)
    {
        using var quiet = Child(owner, "quiet-topmost", topMost: true, canActivate: false);
        using var sibling = Child(owner, "sibling-topmost", topMost: true, canActivate: true);
        quiet.Show(); sibling.Show(); await Frames();
        var hwnd = Hwnd(quiet);
        Check("quiet topmost after show", TopMost(hwnd));
        sibling.TopMost = false; await Frames();
        Check("quiet topmost after sibling un-topmost", TopMost(hwnd));
        Check("sibling not topmost", !TopMost(Hwnd(sibling)));
        sibling.TopMost = true; await Frames();
        Check("quiet topmost after sibling topmost again", TopMost(hwnd));
        quiet.Hide(); sibling.Hide(); await Frames();
    }

    private async Task ToggleCanActivate(MxWindow owner)
    {
        using var child = Child(owner, "toggle", topMost: false, canActivate: false);
        child.Show(); await Frames();
        var hwnd = Hwnd(child);
        Check("no-activate while false", MouseActivate(hwnd) == 3 && NoActivateStyle(hwnd));
        child.CanActivate = true; await Frames();
        Check("activates after toggling true while shown", MouseActivate(hwnd) == 1 && !NoActivateStyle(hwnd));
        child.CanActivate = false; await Frames();
        Check("no-activate after toggling false while shown", MouseActivate(hwnd) == 3 && NoActivateStyle(hwnd));
        child.Hide(); await Frames();
    }

    /// <summary>A composition object closed while the compositor still had it queued ended the process in the next XAML
    /// commit. Collections in the background make a dead object visible soon.</summary>
    private async Task IndependentAnimations(MxWindow owner)
    {
        var text = new DrawingTextBlock { Text = "0" };
        var moving = new DrawingBorder { Width = 80, Height = 40, IsHitTestVisible = false, Child = text };
        var scene = new DrawingScene { Content = new DrawingBorder { Child = moving } };
        using var child = new MxWindow { Owner = owner, Title = "animations", Width = 320, Height = 200, ShowActivated = false, CanActivate = false, Content = new DrawingContentView(scene) };
        child.Show(); await Frames();
        DrawingComposition.SetRasterization(moving, DrawingAnimationRasterization.CachedPixels);
        var move = DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty, new(new[]
        {
            new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity), new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(60, 0))
        }, TimeSpan.FromMilliseconds(400)));
        using var stop = new CancellationTokenSource();
        var collecting = Task.Run(() => { while (!stop.IsCancellationRequested) { GC.Collect(); GC.WaitForPendingFinalizers(); Thread.Sleep(5); } });
        var independent = 0; const int rounds = 25;
        for (var round = 0; round < rounds; round++)
        {
            using var session = scene.Decorations.StartSubtree(moving, new[] { move }, DrawingAnimationMode.Auto);
            for (var wait = 0; wait < 60 && session.State == DrawingDecorationState.AwaitingPresentation; wait++) await Task.Delay(20);
            if (session.State == DrawingDecorationState.Native && session.Route == IndependentCompositionRoute.Independent) independent++;
            // Half of the rounds run to their end, the others stop on the way; new content replaces the layer's pixels meanwhile.
            text.Text = round.ToString(System.Globalization.CultureInfo.InvariantCulture); await Task.Delay(round % 2 == 0 ? 120 : 450);
        }
        stop.Cancel(); await collecting; await Frames();
        Check($"independent playback started in {independent} of {rounds} rounds", independent == rounds);
        child.Hide(); await Frames();
    }

    private static MxWindow Child(MxWindow owner, string title, bool topMost, bool canActivate) => new()
    {
        Owner = owner, Title = title, Width = 320, Height = 200, TopMost = topMost,
        ShowActivated = false, CanActivate = canActivate,
        Content = new DrawingContentView(new DrawingScene { Content = new DrawingTextBlock { Text = title } })
    };

    private static async Task Frames() { for (var i = 0; i < 5; i++) await Task.Delay(60); }
    private static nint Hwnd(MxWindow window)
        => window.Handler?.PlatformView?.View is XamlWindow native ? WinRT.Interop.WindowNative.GetWindowHandle(native) : 0;
    private static bool TopMost(nint hwnd) => (GetWindowLongPtrW(hwnd, -20) & 0x8) != 0;
    private static bool NoActivateStyle(nint hwnd) => (GetWindowLongPtrW(hwnd, -20) & 0x08000000) != 0;
    private static nint MouseActivate(nint hwnd) => SendMessageW(hwnd, 0x21, hwnd, 0x02010001);

    private void Check(string name, bool ok)
    {
        if (!ok) _failures++;
        Write($"  {(ok ? "PASS" : "FAIL")} {name}");
    }
    private void Write(string line) => File.AppendAllText(_log, $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}");

    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint hwnd, int msg, nint wParam, nint lParam);
}

internal sealed class ProbeApplication : MxuiApplication
{
    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);
    protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(new MxWindow
    {
        Title = "M40 owner", Width = 480, Height = 320,
        Content = new DrawingContentView(new DrawingScene { Content = new DrawingTextBlock { Text = "owner" } })
    });
}
