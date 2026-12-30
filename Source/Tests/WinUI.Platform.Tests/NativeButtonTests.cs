using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinUI.Platform.Tests;

[TestClass]
public sealed class NativeButtonTests
{
    [TestMethod]
    public async Task ButtonsHaveTheirFinalSizeBeforeTheFirstResize()
    {
        // XAML needs its own application resources and message loop, outside testhost.
        var root = AppContext.BaseDirectory;
        var exe = File.ReadAllText(Path.Combine(root, "WinUIHost.path")).Trim();
        var log = Path.Combine(root, $"buttons-{Guid.NewGuid():N}.log");
        using var host = Process.Start(new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            ArgumentList = { "buttons", "--log", log }
        })!;
        try
        {
            await host.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            var result = File.Exists(log) ? File.ReadAllText(log) : "No result from WinUI host";
            Assert.AreEqual(0, host.ExitCode, result);
            StringAssert.Contains(result, "buttons verified");
        }
        finally
        {
            if (!host.HasExited) { host.Kill(); await host.WaitForExitAsync(); }
            File.Delete(log);
        }
    }
}
