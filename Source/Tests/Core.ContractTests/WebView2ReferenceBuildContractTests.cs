using System.Diagnostics;
using System.Security;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class WebView2ReferenceBuildContractTests
{
    [TestMethod]
    [DataRow("", false)]
    [DataRow("false", false)]
    [DataRow("true", true)]
    public void AssemblyResolutionDropsOnlyUnusedWpfWrapper(string useWpf, bool keepWpf)
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-webview-reference-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var targets = Path.Combine(ContractPaths.Repository, "Build", "Directory.build.common.targets");
            Assert.IsTrue(File.Exists(targets), targets);
            var project = Path.Combine(root, "Probe.proj");
            File.WriteAllText(project, $"""
                <Project>
                  <PropertyGroup><UseWPF>{useWpf}</UseWPF></PropertyGroup>
                  <Import Project="{SecurityElement.Escape(targets)}" />
                  <!-- Simulate the package's later buildTransitive injection. -->
                  <ItemGroup>
                    <Reference Include="wrappers/Microsoft.Web.WebView2.Wpf.dll" />
                    <Reference Include="wrappers/Microsoft.Web.WebView2.Core.dll" />
                    <Reference Include="wrappers/Microsoft.Web.WebView2.WinForms.dll" />
                    <Reference Include="wrappers/Unrelated.Wpf.dll" />
                  </ItemGroup>
                  <Target Name="ResolveAssemblyReferences" />
                  <Target Name="Probe" DependsOnTargets="ResolveAssemblyReferences">
                    <Message Importance="high" Text="Retained: @(Reference->'%(Filename)', '|')" />
                  </Target>
                </Project>
                """);
            var start = new ProcessStartInfo("dotnet")
            { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var arg in new[] { "msbuild", project, "-t:Probe", "-v:minimal", "-nologo" })
                start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail("WebView reference resolution probe timed out.");
            }
            var log = output.GetAwaiter().GetResult() + errors.GetAwaiter().GetResult();
            Assert.AreEqual(0, process.ExitCode, log);
            StringAssert.Contains(log, "Microsoft.Web.WebView2.Core");
            StringAssert.Contains(log, "Microsoft.Web.WebView2.WinForms");
            StringAssert.Contains(log, "Unrelated.Wpf");
            Assert.AreEqual(keepWpf, log.Contains("Microsoft.Web.WebView2.Wpf", StringComparison.Ordinal), log);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
