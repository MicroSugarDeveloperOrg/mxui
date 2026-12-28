using MicroSugar.Mxui.TestSupport;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed class WinFormsRenderTestAssembly
{
    [AssemblyInitialize]
    public static void Initialize(TestContext context)
    {
        WindowsPerformanceProcess.Initialize(context);
        // The shared testhost runs native-control cases before applications start.
        // Windows fixes the process DPI default before the first HWND is created.
        var previous = System.Windows.Forms.Application.HighDpiMode;
        System.Windows.Forms.Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Assert.AreEqual(HighDpiMode.PerMonitorV2, System.Windows.Forms.Application.HighDpiMode,
            "Initialize the render test process before any Windows Forms handle is created.");
        // Applications enable visual styles before their first HWND. Tests that construct
        // windows directly must also opt in before the common-controls classes are created.
        System.Windows.Forms.Application.EnableVisualStyles();
        context.WriteLine($"WinForms render test process DPI mode: {previous} -> {HighDpiMode.PerMonitorV2}.");
    }

    [AssemblyCleanup]
    public static void Cleanup() => WindowsPerformanceProcess.Cleanup();

    [GlobalTestInitialize]
    public static void ReportConditions(TestContext context)
    {
        // Only performance cases depend on this policy. Keep functional tests runnable on failure.
        var type = typeof(WinFormsRenderTestAssembly).Assembly.GetType(context.FullyQualifiedTestClassName!);
        var method = type?.GetMethod(context.TestName!);
        if (method?.IsDefined(typeof(PerformanceBudgetAttribute), false) == true ||
            method?.GetCustomAttributes(typeof(TestCategoryAttribute), false)
                .OfType<TestCategoryAttribute>().Any(c => c.TestCategories.Contains("Performance")) == true)
            WindowsPerformanceProcess.Require(context);
    }

    internal static void VerifyPerMonitorWindow(Form window)
    {
        var context = GetWindowDpiAwarenessContext(window.Handle);
        Assert.IsTrue(AreDpiAwarenessContextsEqual(context, new nint(-4)),
            $"Workbench HWND must use PerMonitorV2 (reported device DPI {window.DeviceDpi}).");
        Console.WriteLine($"Workbench native HWND: PerMonitorV2, {window.DeviceDpi} DPI, client {window.ClientSize.Width}x{window.ClientSize.Height}.");
    }

    [DllImport("user32.dll")]
    private static extern nint GetWindowDpiAwarenessContext(nint hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AreDpiAwarenessContextsEqual(nint first, nint second);
}

// Also cover time budgets embedded in functional cases without changing test filters.
[AttributeUsage(AttributeTargets.Method)]
internal sealed class PerformanceBudgetAttribute : Attribute;
