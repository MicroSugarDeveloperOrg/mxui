using MicroSugar.Mxui.HarmonyOS;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass]
public sealed class HarmonyOSFontTests
{
    private static readonly FontAsset Asset = new("contract", "Contract Sans", [0, 1, 0, 0, .. new byte[60]]);

    [TestMethod]
    public void FamiliesKeepTheRequestedOrderAndUseTheRegisteredName()
    {
        var family = FontFamily.FromAssets([Asset]).WithFallback(new(FontFamilySourceKind.Installed, "Second"));
        var style = FontDescriptor.ForFamily(family);
        CollectionAssert.AreEqual(new[] { "registered", "Second" }, OhosTextStyle.Families(style, _ => "registered", out bool assets));
        Assert.IsTrue(assets);
        CollectionAssert.AreEqual(new[] { "Second" }, OhosTextStyle.Families(style, _ => null, out assets), "An unreadable font falls through.");
        Assert.IsFalse(assets);
        Assert.AreEqual(0, OhosTextStyle.Families(FontDescriptor.ForFamily(FontFamily.System), _ => null, out assets).Length);
        Assert.IsFalse(assets);
    }

    [TestMethod]
    public void MissingSystemLibraryMeansUnavailableCoverage()
    {
        var context = new OhosDrawingSnapshotBackend.OhosDrawingContext(1, new OhosTextCache());
        var coverage = context.GetFontCoverage()!;
        Assert.AreEqual(FontLookupStatus.Unavailable, coverage.GetGlyph(FontDescriptor.Default, 'A', out var glyph));
        Assert.AreEqual(0, glyph);
        Assert.AreEqual(FontLookupStatus.Unavailable, coverage.MatchCharacter(FontDescriptor.Default, 0x4e00, out var match));
        Assert.IsNull(match);
        context.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => coverage.GetGlyph(FontDescriptor.Default, 'A', out _));
    }

    [TestMethod]
    public void SnapshotsAndSurfacesOfferTextLayoutOutsideAFrame()
    {
        Assert.IsTrue(new OhosDrawingSnapshotBackend().TryGetTextLayoutProvider(2, out var snapshot));
        Assert.IsNotNull(snapshot);
        Assert.IsNotNull(snapshot.GetFontCoverage());
        using var formatter = snapshot.CreateTextFormatter(new TextLayoutRequest("text"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new OhosDrawingSnapshotBackend().TryGetTextLayoutProvider(0, out _));

        using var host = new OhosRenderSurfaceHost().EnableSoftware(new OhosWindowBuffer(), false);
        var provider = (ITextLayoutProvider)host.GetFeature<IRenderSurfaceTextLayoutFeature>()!;
        Assert.IsNotNull(provider.GetFontCoverage());
        Assert.ThrowsExactly<NotSupportedException>(() => provider.CreateTextLayout(new TextLayoutRequest("text")), "There is no surface yet.");
    }

    [TestMethod]
    public void SoftwareDrawingAcceptsPerspectiveButNotAnEdgeOnPlane()
    {
        var context = new OhosDrawingSnapshotBackend.OhosDrawingContext(1, new OhosTextCache());
        var projective = (IProjectiveDrawingContext)context;
        var edge = new Rotate3DTransform(0, 90, 0, 50, 50, 0, 0).ProjectiveValue;
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => projective.PushProjection(edge, null, 1024, default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            projective.PushProjection(new Rotate3DTransform(0, 30, 0, 50, 50, 0, 300).ProjectiveValue, null, 0, default));
        context.Dispose();
    }
}
