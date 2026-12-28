using Microsoft.VisualStudio.TestTools.UnitTesting;
using Backend = MicroSugar.Mxui.WinForms.Rendering.WinFormsDrawingSnapshotBackend;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class MountedTextSnapshotTests
{
    [TestMethod]
    public void CaptureUsesIndependentLayoutForWrappedRichTextAndEmoji() =>
        MountedTextSnapshot.Verify(new Backend(), new Backend());
}
