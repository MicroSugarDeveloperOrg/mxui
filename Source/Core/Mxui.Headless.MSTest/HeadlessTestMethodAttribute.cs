using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Headless;

[AttributeUsage(AttributeTargets.Method)]
public sealed class HeadlessTestMethodAttribute([CallerFilePath] string callerFilePath = "", [CallerLineNumber] int callerLineNumber = 0)
    : TestMethodAttribute(callerFilePath, callerLineNumber)
{
    public override Task<TestResult[]> ExecuteAsync(ITestMethod testMethod)
        => HeadlessExecution.Run(testMethod.MethodInfo.DeclaringType!.Assembly, () => base.ExecuteAsync(testMethod));
}
