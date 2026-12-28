using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class RenderingBoundaryTests
{
    private static RenderSurfaceInfo Info(long generation) => new(new Size(8, 12), 8, 12, 1, 1, generation);

    [TestMethod]
    public void SurfaceRejectsReplacementAndRetirement()
    {
        var current = Info(1);
        var lifetime = new SurfaceLayoutLifetime(() => current);
        lifetime.Validate(1);
        current = Info(2);
        Assert.ThrowsExactly<InvalidOperationException>(() => lifetime.Validate(1));
        lifetime.Validate(2);
        lifetime.Retire();
        Assert.IsNull(lifetime.Info);
        Assert.ThrowsExactly<InvalidOperationException>(() => lifetime.Validate(2));
    }

    [TestMethod]
    public void DetachedShapingRequiresCreatingThreadAndPreservesCoverage()
    {
        var coverage = FontCoverageSearch.Create((FontDescriptor face, int code, System.Globalization.CultureInfo? culture,
            out ushort glyph, out FontDescriptor actual) =>
        {
            glyph = 7;
            actual = face;
            return FontLookupStatus.Missing;
        });
        var provider = TextLayoutProviderExtensions.CreateDetachedProvider(_ => throw new NotSupportedException(), coverage);
        Assert.AreSame(coverage, ((IFontCoverageSource)provider).FontCoverage);
        Assert.AreEqual(FontLookupStatus.Missing, coverage.GetGlyph(new FontDescriptor(), 65, out var index));
        Assert.AreEqual((ushort)0, index);
        var request = new TextLayoutRequest("A");
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { provider.CreateTextLayout(request); }
            catch (Exception ex) { failure = ex; }
        });
        thread.Start();
        thread.Join();
        Assert.IsInstanceOfType<InvalidOperationException>(failure);
        Assert.ThrowsExactly<NotSupportedException>(() => provider.CreateTextLayout(request));
    }

    [TestMethod]
    public void GeometryUsesSuppliedCellsAndPreservesNonbreakingSpace()
    {
        Assert.AreEqual(2, TextLineEnd.Whitespace("x\u00a0  ", 0, 4));
        var request = new TextLayoutRequest("x");
        var metrics = new TextLayoutMetrics(new Size(8,12), new[] { new TextLineMetrics(0,1,0,0,8,12,9) });
        var geometry = new TextGeometry(request, metrics, _ => new[] { new TextGeometryCell(0,1,0,8) }, _ => 0, 12);
        Assert.AreEqual(8d, geometry.Range(0,1).Single().Width);
    }

    [TestMethod]
    public void PixelEffectsPreserveIdentityAndReflectedScale()
    {
        var table = DrawingColorFilterKernels.Table(DrawingTransferFunction.Identity, false);
        CollectionAssert.AreEqual(Enumerable.Range(0,256).Select(i => (byte)i).ToArray(), table);
        Assert.AreEqual(4d, DrawingPixelEffects.ScaleOf(-2,0,0,8));
        var bytes = new byte[] { 1,2,3,255 };
        var image = DrawingImage.FromRgba32(1,1,bytes);
        bytes[0] = 0;
        Assert.AreEqual((byte)1, image.CopyRgba32Pixels()[0]);
    }

    private sealed class Snapshot : DrawingSnapshotBackend
    {
        protected override DrawingImage CaptureCore(RenderSurfaceInfo info, Action<IDrawingContext> painter)
            => throw new AssertFailedException("Shaping capability checks must not capture.");
    }

    [TestMethod]
    public void SnapshotCanDeclineTextWithoutPainting()
    {
        IDrawingSnapshotTextSource snapshot = new Snapshot();
        Assert.IsFalse(snapshot.TryGetTextLayoutProvider(1, out var provider));
        Assert.IsNull(provider);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => snapshot.TryGetTextLayoutProvider(0, out _));
    }
}
