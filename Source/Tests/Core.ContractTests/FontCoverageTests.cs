using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class FontCoverageTests
{
    [TestMethod]
    public void ExplicitAndRegisteredFacesKeepPrecedenceAndRange()
    {
        // The order belongs to the framework, so one installed face stands for every font of the host.
        var family = FontFamily.Installed("Known");
        IFontCoverage coverage = new ProbeFontCoverage((FontDescriptor face, int _, System.Globalization.CultureInfo? culture,
            out ushort index, out FontDescriptor actual) =>
        {
            var found = culture is not null || face.Family.IsSystem || face.Family.Sources.SequenceEqual(family.Sources);
            actual = found ? face.WithFamily(family) : face;
            index = found ? (ushort)7 : (ushort)0;
            return found ? FontLookupStatus.Found : FontLookupStatus.Missing;
        });
        var request = FontDescriptor.ForFamily(FontFamily.Embedded("missing-test-asset"));
        var explicitFace = request.WithFamily(request.Family.WithFallback(family.Sources.Single()));
        Assert.AreEqual(FontLookupStatus.Missing, coverage.GetGlyph(explicitFace, 'A', out _));
        Assert.AreEqual(FontLookupStatus.Found, coverage.MatchCharacter(explicitFace, 'A', out var selected));
        Assert.AreEqual(FontMatchSource.Requested, selected!.Source);
        Assert.AreEqual(family, selected.Typeface.Family);
        var saved = MxuiApplication.SharedApplication;
        try
        {
            TestAppContext.CreateBuilder().UseFonts(fonts =>
                fonts.Fallbacks = [new FontFallback(family, UnicodeRange.Parse("U+0041"))]).Build();
            Assert.AreEqual(FontLookupStatus.Found, coverage.MatchCharacter(request, 'A', out var app));
            Assert.AreEqual(FontMatchSource.ApplicationFallback, app!.Source);
            Assert.AreEqual(FontLookupStatus.Found, coverage.MatchCharacter(request, 'B', out var platform));
            Assert.AreEqual(FontMatchSource.PlatformFallback, platform!.Source);
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }

    [TestMethod]
    public void UnknownHigherPriorityFaceStopsSearchAtTheScalar()
    {
        var count = 0;
        var request = FontDescriptor.ForFamily(FontFamily.Installed("unknown")
            .WithFallback(new(FontFamilySourceKind.Installed, "other")));
        var status = FontCoverageSearch.Match(request, 0x1f680, out var match, null,
            (FontDescriptor face, int scalar, System.Globalization.CultureInfo? culture,
                out ushort index, out FontDescriptor actual) =>
            {
                count++;
                Assert.AreEqual(0x1f680, scalar);
                Assert.IsNull(culture);
                actual = face;
                index = 0;
                return FontLookupStatus.Unavailable;
            });
        Assert.AreEqual(FontLookupStatus.Unavailable, status);
        Assert.IsNull(match);
        Assert.AreEqual(1, count);
    }
}
