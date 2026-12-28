using System.Diagnostics;
using System.Security;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class RestoreCacheBuildContractTests
{
    [TestMethod]
    [DataRow("healthy", false)]
    [DataRow("failed", false)]
    [DataRow("missing", false)]
    [DataRow("failed", true)]
    public void MatchingStampDoesNotCertifyAFailedOrMissingRestore(string cacheState, bool restoreFails)
    {
        var repository = ContractPaths.Repository;
        var targets = Path.Combine(repository, "Directory.Build.targets");
        Assert.IsTrue(File.Exists(targets), targets);
        var root = Path.Combine(Path.GetTempPath(), "mxui-restore-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var project = Path.Combine(root, "Probe.proj");
            var healthyCache = SecurityElement.Escape("{\"success\":true}");
            File.WriteAllText(project, $"""
                <Project>
                  <PropertyGroup>
                    <BuildToolsDirectory>{SecurityElement.Escape(Path.Combine(repository, "Build"))}/</BuildToolsDirectory>
                    <RepositoryDirectory>{SecurityElement.Escape(repository)}/</RepositoryDirectory>
                    <MSBuildProjectExtensionsPath>{SecurityElement.Escape(root)}/</MSBuildProjectExtensionsPath>
                    <ProjectAssetsFile>{SecurityElement.Escape(Path.Combine(root, "project.assets.json"))}</ProjectAssetsFile>
                    <NETCoreSdkVersion>restore-cache-probe</NETCoreSdkVersion>
                    <SourceLinkEnabled>false</SourceLinkEnabled>
                  </PropertyGroup>
                  <Import Project="{SecurityElement.Escape(targets)}" />
                  <Target Name="Restore">
                    <Error Condition="'$(FailRestore)' == 'true'" Code="NU1101" Text="Real dependency failure must remain visible." />
                    <Error Condition="'$(RestoreForce)' != 'true'" Text="Self-healing must force restore." />
                    <WriteLinesToFile File="$(ProjectAssetsFile)" Lines="healthy" Overwrite="true" />
                    <WriteLinesToFile File="$(MSBuildProjectExtensionsPath)project.nuget.cache" Lines="{healthyCache}" Overwrite="true" />
                    <WriteLinesToFile File="$(MSBuildProjectDirectory)/restored.txt" Lines="restored" Overwrite="true" />
                  </Target>
                  <Target Name="ResolvePackageAssets">
                    <Error Condition="!Exists('$(ProjectAssetsFile)')" Text="Unusable restore reached asset resolution." />
                  </Target>
                </Project>
                """);
            var baseline = Run(project, false);
            Assert.AreEqual(0, baseline.ExitCode, baseline.Log);
            var stamp = File.ReadAllText(Path.Combine(root, "mxui.restore.stamp"));
            var restored = Path.Combine(root, "restored.txt");
            File.Delete(restored);
            if (cacheState == "failed")
                File.WriteAllText(Path.Combine(root, "project.nuget.cache"), "{\"success\": false, \"logs\": [{\"code\":\"NU1010\"}]}");
            else if (cacheState == "missing") File.Delete(Path.Combine(root, "project.assets.json"));
            var result = Run(project, restoreFails);
            if (restoreFails)
            {
                Assert.AreNotEqual(0, result.ExitCode, result.Log);
                StringAssert.Contains(result.Log, "NU1101");
                Assert.IsFalse(File.Exists(restored));
            }
            else
            {
                Assert.AreEqual(0, result.ExitCode, result.Log);
                Assert.AreEqual(cacheState != "healthy", File.Exists(restored), result.Log);
                Assert.AreEqual(stamp, File.ReadAllText(Path.Combine(root, "mxui.restore.stamp")));
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static (int ExitCode, string Log) Run(string project, bool failRestore)
    {
        var start = new ProcessStartInfo("dotnet")
        { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "msbuild", project, "-t:ResolvePackageAssets", "-nologo", "-v:minimal", $"-p:FailRestore={failRestore.ToString().ToLowerInvariant()}" })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("Restore-cache probe timed out.");
        }
        return (process.ExitCode, output.GetAwaiter().GetResult() + errors.GetAwaiter().GetResult());
    }
}
