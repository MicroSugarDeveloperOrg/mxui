using System.Diagnostics;
using System.Xml.Linq;
using MicroSugar.Mxui.Tools.Wasm;

if (args.Length > 0)
{
    if (args[0] == "--server")
    {
        // Let the launcher attach its lifetime job before emitting readiness.
        await Task.Delay(150);
        Console.WriteLine($"SERVER_PID={Environment.ProcessId}");
        Console.WriteLine("App url: https://127.0.0.1:54321/");
        Console.WriteLine("App url: http://127.0.0.1:54320/?arg=a%26b");
        Console.WriteLine("App url: http://127.0.0.1:54320/");
        await Task.Delay(args.Contains("--wait") ? 60000 : 100);
        return 7;
    }
    if (args[0] == "--launcher")
        return await Launcher.RunAsync(Configuration("--server --wait", false), _ => throw new Exception("Browser must be disabled."));
}

static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
static LaunchConfiguration Configuration(string arguments, bool browser) => new(
    Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
    $"\"{System.Reflection.Assembly.GetExecutingAssembly().Location}\" {arguments}", AppContext.BaseDirectory, browser);

foreach (var invalid in new[] { "http://127.0.0.1:54320/", "App url: https://127.0.0.1/", "App url: http://example.com/", "App url: file:///C:/test", "App url: broken" })
    Check(!Launcher.TryGetReadyUrl(invalid, out _), "Accepted a non-ready or non-loopback URL.");
Check(Launcher.TryGetReadyUrl("App url: http://localhost:54320/?a=b", out var ready) && ready!.Query == "?a=b", "Lost ready URL query.");
var opened = new List<Uri>();
Check(await Launcher.RunAsync(Configuration("--server", true), opened.Add) == 7, "Lost child exit code.");
Check(opened.Count == 1 && opened[0].Query == "?arg=a%26b", "Browser did not open exactly once after HTTP readiness.");
var disabledOpens = 0;
Check(await Launcher.RunAsync(Configuration("--server", false), _ => disabledOpens++) == 7, "Disabled browser changed host exit code.");
Check(disabledOpens == 0, "Browser opt-out was ignored.");
using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(1)))
    Check(await Launcher.RunAsync(Configuration("--server --wait", false), _ => { }, cancellation.Token) == 130, "Cancellation did not stop the server.");

var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xml");
try
{
    var original = new LaunchConfiguration("C:/dot net/dotnet.exe", "exec \"C:/a & b/host.dll\" --name 'x;y'", "C:/a & b/", false);
    new XDocument(new XElement("WasmLaunch", new XElement("Command", original.Command), new XElement("Arguments", original.Arguments),
        new XElement("WorkingDirectory", original.WorkingDirectory), new XElement("LaunchBrowser", original.LaunchBrowser))).Save(file);
    Check(LaunchConfiguration.Read(file) == original, "Configuration did not preserve paths, quoting and XML characters.");
}
finally { File.Delete(file); }

if (OperatingSystem.IsWindows())
{
    using var launcher = Process.Start(new ProcessStartInfo(Configuration("--launcher", false).Command,
        Configuration("--launcher", false).Arguments) { RedirectStandardOutput = true, UseShellExecute = false })!;
    // Readiness proves the server was attached to the launcher's job.
    var serverId = 0;
    while (await launcher.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)) is { } line)
    {
        if (line.StartsWith("SERVER_PID=", StringComparison.Ordinal)) serverId = int.Parse(line[11..]);
        if (line.StartsWith("App url: http://", StringComparison.Ordinal)) break;
    }
    Check(serverId > 0, "Missing server PID before forced termination.");
    using var server = Process.GetProcessById(serverId);
    launcher.Kill();
    await launcher.WaitForExitAsync();
    await server.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
    Check(await launcher.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(5)) is not null,
        "Server survived forced launcher termination and kept stdout open.");
}
Console.WriteLine("Passed Wasm launcher readiness, URL validation, browser opt-out, exit code, cancellation, XML roundtrip and forced lifetime checks.");
return 0;
