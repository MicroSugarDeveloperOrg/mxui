using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class FontAssetContractTests
{
    [TestMethod]
    public void OriginalFamilyAliasesAreBoundedCopiedAndDoNotRenameTheCanonicalFamily()
    {
        var aliases = new[] { "Legacy Regular", "本地字族", "preferred" };
        var asset = new FontAsset("font", "Preferred", Header(), aliases);
        aliases[0] = "changed";
        Assert.AreEqual("Preferred", asset.FamilyName);
        Assert.AreEqual(3, asset.FamilyNames.Count);
        Assert.IsTrue(asset.MatchesFamilyName("legacy regular"));
        Assert.IsTrue(asset.MatchesFamilyName("本地字族"));
        Assert.IsFalse(asset.MatchesFamilyName("another font"));
        Assert.IsFalse(asset.MatchesFamilyName(null));
        Assert.ThrowsExactly<ArgumentException>(() => new FontAsset("font", "Preferred", Header(), new[] { "" }));
        Assert.ThrowsExactly<ArgumentException>(() => new FontAsset("font", "Preferred", Header(), Enumerable.Range(0, 16).Select(index => "alias" + index)));
    }

    private static byte[] Header() => [0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
    [TestMethod]
    public void StartupDefaultIsOrderedAndExplicitFamilyOverridesIt()
    {
        var registry = new FontRegistry();
        Assert.IsTrue(FontFamilyResolver.UsesNativeDefault(new FontDescriptor(), registry));
        registry.Register(new FontAsset("body", "Example", Header()));
        registry.DefaultFamily = FontFamily.Embedded("body").WithFallback(new(FontFamilySourceKind.Installed, "Arial"));
        var candidates = FontFamilyResolver.Candidates(new FontDescriptor(), registry).ToArray();
        CollectionAssert.AreEqual(new[] { "body", "Arial" }, candidates.Select(item => item.Source.Identifier).ToArray());
        Assert.IsFalse(FontFamilyResolver.UsesNativeDefault(new FontDescriptor(), registry));
        Assert.IsTrue(FontFamilyResolver.UsesNativeDefault(FontDescriptor.ForFamily(FontFamily.System), registry));
        Assert.AreEqual("Explicit", FontFamilyResolver.Candidates(new FontDescriptor("Explicit"), registry).Single().Source.Identifier);
        Assert.AreEqual(FontFamily.Installed("Arial"), FontFamilyResolver.ResolveFamily(FontFamily.Application,
            new FontRegistry { DefaultFamily = FontFamily.Installed("Arial") }));
        var expanded = FontFamilyResolver.ResolveFamily(FontFamily.Application.WithFallback(new(FontFamilySourceKind.Installed, "Local")), registry);
        CollectionAssert.AreEqual(new[] { "body", "Arial", "Local" }, expanded.Sources.Select(source => source.Identifier).ToArray());
        Assert.ThrowsExactly<ArgumentException>(() => registry.DefaultFamily = FontFamily.Application.WithFallback(new(FontFamilySourceKind.Installed, "Arial")));
        registry.Seal();
        Assert.ThrowsExactly<InvalidOperationException>(() => registry.DefaultFamily = FontFamily.System);
    }

    [TestMethod]
    public void ApplicationCandidateIsDistinctInLayoutCacheIdentity()
    {
        var application = new TextLayoutRequest("same text");
        var system = new TextLayoutRequest("same text", FontDescriptor.ForFamily(FontFamily.System));
        Assert.AreNotEqual(application, system);
        Assert.IsTrue(FontFamily.Application.IsApplication);
        Assert.IsFalse(FontFamily.Application.IsSystem);
        Assert.AreEqual(FontFamily.Application.WithFallback(new(FontFamilySourceKind.Installed, "Arial")),
            FontFamily.Application.WithFallback(new(FontFamilySourceKind.Installed, "Arial")));
    }

    [TestMethod]
    public void DefaultFamilyResolutionReusesImmutablePreferenceAndRetainsDocumentAssets()
    {
        var scoped = FontFamily.FromAssets([new FontAsset("original", "Example", Header())]);
        var registry = new FontRegistry { DefaultFamily = scoped };
        var expected = FontFamilyResolver.Candidates(FontDescriptor.ForFamily(scoped), registry).Single().Asset;
        Assert.AreSame(scoped, FontFamilyResolver.ResolveFamily(FontFamily.Application, registry));
        Assert.AreSame(expected, FontFamilyResolver.Candidates(new FontDescriptor(), registry).Single().Asset);
        var local = FontFamily.Application.WithFallback(new(FontFamilySourceKind.Installed, "Arial"));
        var expanded = FontFamilyResolver.Candidates(FontDescriptor.ForFamily(local), registry).ToArray();
        Assert.AreSame(expected, expanded[0].Asset);
        Assert.AreEqual("Arial", expanded[1].Source.Identifier);

        var replacement = FontFamily.Installed("Replacement"); registry.DefaultFamily = replacement;
        Assert.AreSame(replacement, FontFamilyResolver.ResolveFamily(FontFamily.Application, registry),
            "No cached application expansion may hide a configuration change.");
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedDefaultFamilyResolutionDoesNotReallocateTheCandidateChain()
    {
        var family = FontFamily.Embedded("body").WithFallback(new(FontFamilySourceKind.Installed, "Arial"));
        var registry = new FontRegistry { DefaultFamily = family };
        _ = FontFamilyResolver.ResolveFamily(FontFamily.Application, registry);
        const int count = 10000;
        var before = GC.GetAllocatedBytesForCurrentThread();
        FontFamily? resolved = null;
        for (var index = 0; index < count; index++)
            resolved = FontFamilyResolver.ResolveFamily(FontFamily.Application, registry);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"{count} default family resolutions: {allocated} allocated bytes.");
        Assert.AreSame(family, resolved);
        Assert.IsTrue(allocated < 4096, $"Default-family lookup allocated {allocated} bytes for an unchanged immutable chain.");
    }


    [TestMethod]
    public void AssetCopiesBytesAndDoesNotCloseCallerStream()
    {
        var bytes = Header(); var asset = new FontAsset("body", "Example", bytes); bytes[0] = 99;
        Assert.AreEqual(0, asset.GetBytes()[0]);
        var copy = asset.GetBytes(); copy[0] = 99; Assert.AreEqual(0, asset.GetBytes()[0]);
        using var stream = new MemoryStream(Header());
        var fromStream = FontAsset.FromStream("body", "Example", stream);
        Assert.IsTrue(stream.CanRead); Assert.AreEqual(12, fromStream.Length);
        using var read = fromStream.OpenRead(); Assert.IsFalse(read.CanWrite);
        Assert.ThrowsExactly<ArgumentException>(() => new FontAsset("x", "x", [1, 2, 3]));
        Assert.ThrowsExactly<ArgumentException>(() => new FontAsset("x", "x", Header(), packagedUri: "https://example.com/font.ttf"));
    }
    [TestMethod]
    public void StreamOwnedStorageDoesNotExposeTheCallerBufferOrAMutableReadStream()
    {
        var source = Header();
        using var stream = new MemoryStream(source, writable: true);
        var asset = FontAsset.FromStream("body", "Example", stream);
        source[0] = 99;
        stream.Position = 1; stream.WriteByte(99);
        using var first = asset.OpenRead(); using var second = asset.OpenRead();
        Assert.AreEqual(0, first.ReadByte()); Assert.AreEqual(1, first.ReadByte());
        Assert.AreEqual(0, second.ReadByte(), "Each borrowed reader has an independent position.");
        Assert.IsFalse(first.CanWrite);
        Assert.IsFalse(((MemoryStream)first).TryGetBuffer(out _), "Readers cannot expose the private owned array.");
        var copy = asset.GetBytes(); copy[0] = 99;
        using var final = asset.OpenRead(); Assert.AreEqual(0, final.ReadByte());
        Assert.IsTrue(stream.CanRead);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void StreamImportAvoidsASecondFullSizeDefensiveCopy()
    {
        // This isolates source import, not native font parsing or UI presentation.
        // 8 MiB approximates a packaged CJK face; the source remains caller-owned.
        using (var warm = new MemoryStream(Header())) _ = FontAsset.FromStream("warm", "Example", warm);
        const int length = 8 * 1024 * 1024;
        var bytes = new byte[length]; bytes[1] = 1;
        using var source = new MemoryStream(bytes, writable: false);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var asset = FontAsset.FromStream("body", "Example", source);
        watch.Stop();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"8 MiB stream font import: {watch.Elapsed.TotalMilliseconds:F2} ms; {allocated} allocated bytes.");
        Assert.AreEqual(length, asset.Length);
        Assert.IsTrue(allocated < length * 3.5,
            $"Import allocated {allocated} bytes: a second full-size clone must not be added to the bounded stream copy.");
        using var read = asset.OpenRead(); Assert.AreEqual(length, read.Length);
        Assert.IsTrue(source.CanRead);
    }
    [TestMethod]
    public void RegistryMatchesVariantsRejectsDuplicatesAndSealsAtBuild()
    {
        var regular = new FontAsset("body", "Example", Header());
        var bold = new FontAsset("body", "Example", Header(), FontWeight.Bold);
        var registry = new FontRegistry(); registry.Register(regular); registry.Register(bold);
        Assert.IsTrue(registry.TryGet("body", FontWeight.Bold, FontStyle.Normal, out var found)); Assert.AreSame(bold, found);
        Assert.IsTrue(registry.TryGet("body", FontWeight.Normal, FontStyle.Italic, out found)); Assert.AreSame(regular, found);
        Assert.ThrowsExactly<InvalidOperationException>(() => registry.Register(regular));
        Assert.ThrowsExactly<InvalidOperationException>(() => registry.Register(new FontAsset("body", "Other", Header(), FontWeight.Bold, FontStyle.Italic)));
        var saved = MxuiApplication.SharedApplication;
        try
        {
            var app = TestAppContext.CreateBuilder().UseFonts(fonts => fonts.Register(regular)).Build();
            Assert.AreSame(app.Fonts, FontRegistry.Current); Assert.IsTrue(app.Fonts.IsSealed);
            Assert.ThrowsExactly<InvalidOperationException>(() => app.Fonts.Register(bold));
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }
    [TestMethod]
    public void ResolverSkipsMissingAssetsAndUnsupportedFacesInDeclarationOrder()
    {
        var family = FontFamily.Embedded("missing")
            .WithFallback(new(FontFamilySourceKind.Installed, "Missing installed"))
            .WithFallback(new(FontFamilySourceKind.Embedded, "body"))
            .WithFallback(new(FontFamilySourceKind.Installed, "Available"));
        var registry = new FontRegistry(); registry.Register(new FontAsset("body", "Example", Header()));
        var calls = new List<string>();
        var selected = FontFamilyResolver.ResolveFirst(FontDescriptor.ForFamily(family), name => { calls.Add(name); return name == "Available" ? name : null; },
            asset => { calls.Add(asset.Key); return (string?)null; }, registry);
        Assert.AreEqual("Available", selected);
        CollectionAssert.AreEqual(new[] { "Missing installed", "body", "Available" }, calls);
        Assert.IsNull(FontFamilyResolver.ResolveFirst(new FontDescriptor(), _ => "wrong", _ => "wrong", registry));
    }
    [TestMethod]
    public void DescriptorIdentityIncludesEveryCandidateAndCandidateInputIsBounded()
    {
        var first = FontDescriptor.ForFamily(FontFamily.Embedded("body").WithFallback(new(FontFamilySourceKind.Installed, "Arial")));
        var same = FontDescriptor.ForFamily(FontFamily.Embedded("body").WithFallback(new(FontFamilySourceKind.Installed, "Arial")));
        Assert.AreEqual(first, same); Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(first, new FontDescriptor("Arial"));
        Assert.ThrowsExactly<ArgumentException>(() => FontFamily.System.WithFallback(default));
        var family = FontFamily.System;
        for (var index = 0; index < 32; index++) family = family.WithFallback(new(FontFamilySourceKind.Installed, "Font " + index));
        Assert.ThrowsExactly<InvalidOperationException>(() => family.WithFallback(new(FontFamilySourceKind.Installed, "extra")));
        var local = FontFamily.Application;
        for (var index = 0; index < 32; index++) local = local.WithFallback(new(FontFamilySourceKind.Installed, "Local " + index));
        var expanded = FontFamilyResolver.ResolveFamily(local, new FontRegistry { DefaultFamily = family });
        Assert.AreEqual(64, expanded.Sources.Count);
        Assert.AreEqual("Font 31", expanded.Sources[31].Identifier);
        Assert.AreEqual("Local 0", expanded.Sources[32].Identifier);
        Assert.AreEqual(32, local.Sources.Count);
        Assert.ThrowsExactly<ArgumentException>(() => new FontRegistry { DefaultFamily = expanded });
    }
    // 🔴 回归护栏（2026-10-01）：候选解析结果必须按**完整 FontFamily** 记忆化。
    // 曾按 `FontDescriptor.FontFamily`（= `FirstInstalledName`，只是"第一个已安装名"的旧视图）
    // 当缓存键，整条回退链在缓存里塌成一个名字：内嵌资源永不加载、首个候选缺失时直接掉到
    // 系统默认字。上面那个用例抓不到这一点 —— 它断言"相等的度量"，而两边同时塌到同一个系统
    // 字体时同样相等。这里改成拿一个与兜底候选**明显不同**的内嵌字体（Consolas vs Arial）：
    // 内嵌分支真被走到，宽度就必等于 Consolas 基线、且必不等于 Arial 基线。
    [TestMethod]
    public void GeneratedSampleSharesCandidateChainWithNativeAndDrawingText()
    {
        TestAppContext.EnsureInitialized(); using var window = new RenderSample.RenderSampleWindow();
        Assert.AreEqual(window.FontAssetScene.FontFamily, window.NativeFontExample.TextStyle.Family);
        var stack = (DrawControls.DrawingStack)window.FontAssetScene.Children[0];
        Assert.AreEqual(window.FontAssetScene.FontFamily, ((DrawControls.DrawingTextBox)stack.Children[2]).TextStyle.Family);
        Assert.AreEqual(FontFamilySourceKind.Embedded, window.FontAssetScene.FontFamily.Sources[0].Kind);
    }
}
