using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class MountedTextSnapshotTests
{
    [TestMethod]
    public void CaptureUsesIndependentLayoutForWrappedRichTextAndEmoji() =>
        MountedTextSnapshot.Verify(TestSnapshots.Create(), TestSnapshots.Create());
}
