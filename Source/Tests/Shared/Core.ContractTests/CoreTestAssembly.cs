using MicroSugar.Mxui.TestSupport;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class CoreTestAssembly
{
    [AssemblyInitialize]
    public static void Initialize(TestContext context)
    {
        if (Environment.GetEnvironmentVariable("MXUI_CORE_PERFORMANCE_RUN") == "1")
            WindowsPerformanceProcess.Initialize(context);
    }

    [GlobalTestInitialize]
    public static void ReportConditions(TestContext context) => WindowsPerformanceProcess.Require(context);

    [AssemblyCleanup]
    public static void Cleanup() => WindowsPerformanceProcess.Cleanup();
}
