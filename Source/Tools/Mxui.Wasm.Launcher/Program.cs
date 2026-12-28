using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Xml.Linq;

return await MicroSugar.Mxui.Tools.Wasm.Launcher.MainAsync(args);

namespace MicroSugar.Mxui.Tools.Wasm
{
    internal sealed record LaunchConfiguration(string Command, string Arguments, string WorkingDirectory, bool LaunchBrowser)
    {
        internal static LaunchConfiguration Read(string path)
        {
            var root = XDocument.Load(path).Root ?? throw new InvalidDataException("Missing Wasm launch configuration.");
            string Required(string name) => root.Element(name)?.Value is { Length: > 0 } value
                ? value : throw new InvalidDataException($"Missing Wasm launch property '{name}'. Rebuild the selected target.");
            return new(Required("Command"), Required("Arguments"), Required("WorkingDirectory"),
                bool.Parse(Required("LaunchBrowser")));
        }
    }

    internal static class Launcher
    {
        internal static async Task<int> MainAsync(string[] args)
        {
            try
            {
                if (args.Length != 1) throw new ArgumentException("Usage: Mxui.Wasm.Launcher <launch.xml>");
                return await RunAsync(LaunchConfiguration.Read(args[0]), uri =>
                {
                    using var browser = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                });
            }
            catch (Exception error)
            {
                Console.Error.WriteLine($"Mxui Wasm launch failed: {error.Message}");
                return 1;
            }
        }

        internal static bool TryGetReadyUrl(string line, out Uri? uri)
        {
            const string prefix = "App url: ";
            uri = null;
            return line.StartsWith(prefix, StringComparison.Ordinal) &&
                Uri.TryCreate(line[prefix.Length..].Trim(), UriKind.Absolute, out uri) &&
                uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
        }

        internal static async Task<int> RunAsync(LaunchConfiguration configuration, Action<Uri> openBrowser,
            CancellationToken cancellationToken = default)
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
            Console.CancelKeyPress += cancel;
            using var termination = OperatingSystem.IsWindows() ? null : PosixSignalRegistration.Create(
                PosixSignal.SIGTERM, context => { context.Cancel = true; cancellation.Cancel(); });
            using var child = new Process
            {
                StartInfo = new(configuration.Command, configuration.Arguments)
                {
                    WorkingDirectory = configuration.WorkingDirectory,
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
                    CreateNoWindow = true
                }
            };
            try
            {
                // Windows releases this job handle even when VS terminates the launcher.
                // Only the server belongs to the job; the user's browser remains independent.
                using var lifetime = ServerLifetime.Create();
                if (!child.Start()) throw new InvalidOperationException("Could not start the WebAssembly SDK host.");
                lifetime?.Attach(child);
                var browserOpened = false;
                async Task ForwardAsync(StreamReader reader, TextWriter output, bool detectReady)
                {
                    while (await reader.ReadLineAsync() is { } line)
                    {
                        await output.WriteLineAsync(line);
                        if (!detectReady || !configuration.LaunchBrowser || browserOpened || !TryGetReadyUrl(line, out var uri)) continue;
                        browserOpened = true;
                        try { openBrowser(uri!); Console.WriteLine($"Mxui: opened browser at {uri}"); }
                        catch (Exception error) { Console.Error.WriteLine($"Mxui: browser launch failed: {error.Message}. Open {uri} manually."); }
                    }
                }
                var stdout = ForwardAsync(child.StandardOutput, Console.Out, true);
                var stderr = ForwardAsync(child.StandardError, Console.Error, false);
                using var stop = cancellation.Token.Register(() =>
                {
                    try { if (!child.HasExited) child.Kill(entireProcessTree: true); }
                    catch (InvalidOperationException) { }
                });
                await child.WaitForExitAsync();
                await Task.WhenAll(stdout, stderr);
                return cancellation.IsCancellationRequested ? 130 : child.ExitCode;
            }
            finally
            {
                Console.CancelKeyPress -= cancel;
                try { if (child.Id != 0 && !child.HasExited) child.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
            }
        }
    }
}
