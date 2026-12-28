using Xunit;
using Xunit.Sdk;
using Xunit.v3;

namespace MicroSugar.Mxui.Headless;

[XunitTestCaseDiscoverer(typeof(Discoverer))]
public sealed class HeadlessFactAttribute : FactAttribute
{
    internal sealed class Discoverer : FactDiscoverer
    {
        protected override IXunitTestCase CreateTestCase(ITestFrameworkDiscoveryOptions discoveryOptions,
            IXunitTestMethod testMethod, IFactAttribute factAttribute)
            => new HeadlessCase(base.CreateTestCase(discoveryOptions, testMethod, factAttribute));
    }

    internal sealed class HeadlessCase : XunitTestCase, ISelfExecutingXunitTestCase
    {
        [Obsolete("For xUnit deserialization only.")]
        public HeadlessCase() { }

        internal HeadlessCase(IXunitTestCase test)
            : base(test.TestMethod, test.TestCaseDisplayName, test.UniqueID, test.Explicit, test.SkipExceptions,
                test.SkipReason, test.SkipType, test.SkipUnless, test.SkipWhen,
                test.Traits.ToDictionary(pair => pair.Key, pair => pair.Value.ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase),
                null, test.SourceFilePath, test.SourceLineNumber, test.Timeout) { }

        public ValueTask<RunSummary> Run(ExplicitOption explicitOption, IMessageBus messageBus,
            object?[] constructorArguments, ExceptionAggregator aggregator, CancellationTokenSource cancellationTokenSource)
            => new(HeadlessExecution.Run(TestMethod.TestClass.Class.Assembly, () =>
                XunitRunnerHelper.RunXunitTestCase(this, messageBus, cancellationTokenSource, aggregator,
                    explicitOption, constructorArguments).AsTask()));
    }
}
