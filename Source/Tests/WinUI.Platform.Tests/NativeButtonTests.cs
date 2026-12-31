using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinUI.Platform.Tests;

[TestClass]
public sealed class NativeButtonTests
{
    [TestMethod]
    public async Task ButtonsHaveTheirFinalSizeBeforeTheFirstResize()
        => await RunHost("buttons");

    [TestMethod]
    public async Task CharacterCasingPreservesCodeSelectionAndPasswordText()
        => await RunHost("casing");

    private static async Task RunHost(string scenario)
    {
        // XAML needs its own application resources and message loop, outside testhost.
        var root = AppContext.BaseDirectory;
        var exe = File.ReadAllText(Path.Combine(root, "WinUIHost.path")).Trim();
        var log = Path.Combine(root, $"{scenario}-{Guid.NewGuid():N}.log");
        using var host = Process.Start(new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            ArgumentList = { scenario, "--log", log }
        })!;
        try
        {
            await host.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            var result = File.Exists(log) ? File.ReadAllText(log) : "No result from WinUI host";
            Assert.AreEqual(0, host.ExitCode, result);
            StringAssert.Contains(result, scenario + " verified");
        }
        finally
        {
            if (!host.HasExited) { host.Kill(); await host.WaitForExitAsync(); }
            File.Delete(log);
        }
    }
}
