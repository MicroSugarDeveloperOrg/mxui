using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>GPU contracts never fall back. The framework reports an absent driver, device,
/// extension, layer or queue capability as <see cref="NotSupportedException"/>; on such a machine
/// the contract cannot run, which is inconclusive rather than a product failure.</summary>
internal static class GpuCapability
{
    private const string Marker = "System.NotSupportedException: ";

    public static string? Missing(Exception? error)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            if (current is NotSupportedException unsupported) return unsupported.Message;
            if (current is AggregateException aggregate)
                foreach (var inner in aggregate.InnerExceptions)
                    if (Missing(inner) is { } reason) return reason;
            // Contracts report captured surface errors through assertion messages (error.ToString()).
            if (current is AssertFailedException && current.Message.IndexOf(Marker, StringComparison.Ordinal) is var at and >= 0)
            {
                var reason = current.Message[(at + Marker.Length)..];
                var end = reason.IndexOfAny(['\r', '\n']);
                return end >= 0 ? reason[..end] : reason;
            }
        }
        return null;
    }

    public static void InconclusiveIfMissing(Exception? error)
    {
        if (Missing(error) is { } reason) Assert.Inconclusive("Required GPU capability is unavailable on this machine: " + reason);
    }
}

/// <summary>A test method whose failure is caused by an absent GPU capability reports inconclusive.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
internal sealed class GpuTestMethodAttribute([CallerFilePath] string callerFilePath = "", [CallerLineNumber] int callerLineNumber = -1)
    : TestMethodAttribute(callerFilePath, callerLineNumber)
{
    public override async Task<TestResult[]> ExecuteAsync(ITestMethod testMethod)
    {
        var results = await base.ExecuteAsync(testMethod).ConfigureAwait(false);
        foreach (var result in results)
            if (result.Outcome == UnitTestOutcome.Failed && GpuCapability.Missing(result.TestFailureException) is { } reason)
            {
                result.Outcome = UnitTestOutcome.Inconclusive;
                result.LogOutput += Environment.NewLine + "Inconclusive: required GPU capability is unavailable on this machine: " + reason;
            }
        return results;
    }
}
