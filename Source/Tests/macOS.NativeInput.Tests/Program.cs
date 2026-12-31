using AppKit;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.macOS;
using MicroSugar.Mxui.macOS.Rendering;
using MicroSugar.Mxui.macOS.Rendering.Metal;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

var builder = ApplicationBuilder.UseMxuiApp<EditingApplication>().UseMacOS().UseRender();
if (args.Contains("--metal")) builder.UseNativeGPURender();
await builder.Build().RunAsync();

internal sealed class EditingApplication : MxuiApplication
{
    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<bool> OnStopped() => Task.FromResult(true);

    protected override Task<IVirtualView?> OnCreating()
    {
        var first = new TextBox { Text = "alpha beta gamma", Width = 520, Height = 32, Margin = new Thickness(20, 20, 20, 0) };
        var second = new TextBox { Text = "F8 selects all", Width = 520, Height = 32, Margin = new Thickness(20, 88, 20, 0) };
        foreach (var binding in second.InputBindings.Where(b => b.Command == ApplicationCommands.Copy).ToArray())
            second.InputBindings.Remove(binding);
        second.InputBindings.Add(new KeyBinding { Command = ApplicationCommands.SelectAll, Gesture = new KeyGesture(Key.F8) });
        var panel = new Grid();
        panel.Children.Add(first);
        panel.Children.Add(second);
        var mode = Environment.GetCommandLineArgs().Contains("--metal") ? "Metal" : "Software";
        var window = new Window { Title = $"Mxui native editing · {mode}", Width = 640, Height = 240, Content = panel };
        window.Shown += (_, _) => NSApplication.SharedApplication.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                first.Focus();
                if (Environment.GetCommandLineArgs().Contains("--verify-preedit") || Environment.GetCommandLineArgs().Contains("--verify-casing") || Environment.GetCommandLineArgs().Contains("--verify-replacement"))
                {
                    if (Environment.GetCommandLineArgs().Contains("--verify-preedit")) AppleTextBoxEditingTests.VerifyPreedit(first);
                    else if (Environment.GetCommandLineArgs().Contains("--verify-replacement")) AppleTextBoxEditingTests.VerifyReplacement(first);
                    else await AppleTextBoxEditingTests.VerifyCasing(first);
                    Environment.Exit(0);
                }
                AppleTextBoxEditingTests.Verify(first);
                VerifyLimitedPaste(first);
                first.Select(6, 4);
                Console.WriteLine($"READY {mode}");
                first.SelectionChanged += (_, _) => Trace("default", first);
                second.SelectionChanged += (_, _) => Trace("custom", second);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                Environment.Exit(1);
            }
        });
        return Task.FromResult<IVirtualView?>(window);
    }

    private static void VerifyLimitedPaste(TextBox box)
    {
        box.MaxLength = 18;
        box.Select(0, 5);
        if (!box.Copy()) throw new InvalidOperationException("Copy failed");
        box.CaretIndex = 6;
        if (!box.Paste() || box.Text != "alpha albeta gamma")
            throw new InvalidOperationException("Limited paste must preserve the suffix");
        if (!box.Undo() || box.Text != "alpha beta gamma")
            throw new InvalidOperationException("Paste undo failed");
        box.MaxLength = 0;
        Console.WriteLine("PASS limited paste and undo");
    }

    private static void Trace(string name, TextBox field) =>
        Console.WriteLine($"{name} range={field.SelectionStart},{field.SelectionLength} length={field.Text?.Length}");
}
