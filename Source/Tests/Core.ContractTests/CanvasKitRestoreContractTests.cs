using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class CanvasKitRestoreContractTests
{
    private string _root = "";
    [TestInitialize] public void Create() => _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "mxui-canvaskit-" + Guid.NewGuid().ToString("N"))).FullName;
    [TestCleanup] public void Delete() => Directory.Delete(_root, true);
    private (string Lock, string Archive) Fixture(params (string Path, string Content, TarEntryType Type)[] files)
    {
        var archive = Path.Combine(_root, "package.tgz");
        using (var file = File.Create(archive))
        using (var gzip = new GZipStream(file, CompressionMode.Compress))
        using (var writer = new TarWriter(gzip, leaveOpen: true))
            foreach (var item in files)
            {
                var entry = new UstarTarEntry(item.Type, item.Path);
                if (item.Type == TarEntryType.RegularFile) entry.DataStream = new MemoryStream(Encoding.UTF8.GetBytes(item.Content));
                else entry.LinkName = item.Content;
                writer.WriteEntry(entry);
            }
        var integrity = "sha512-" + Convert.ToBase64String(SHA512.HashData(File.ReadAllBytes(archive)));
        var lockFile = Path.Combine(_root, "package-lock.json");
        File.WriteAllText(lockFile, "{\"packages\":{\"node_modules/canvaskit-wasm\":{\"version\":\"0.42.0\",\"resolved\":\"https://registry.npmjs.org/canvaskit-wasm/-/canvaskit-wasm-0.42.0.tgz\",\"integrity\":\"" + integrity + "\"}}}");
        return (lockFile, archive);
    }
    private (string Lock, string Archive) Valid(params (string Path, string Content, TarEntryType Type)[] extras)
        => Fixture(new[] { ("package/bin/canvaskit.js", "javascript", TarEntryType.RegularFile),
            ("package/bin/canvaskit.wasm", "wasm", TarEntryType.RegularFile),
            ("package/LICENSE", "license", TarEntryType.RegularFile) }.Concat(extras).ToArray());
    private string Assets => Path.Combine(_root, "assets");
    private string Cache => Path.Combine(_root, "cache");
    private void Restore((string Lock, string Archive) fixture, CancellationToken cancellation = default)
        => MxuiRestoreCanvasKitAssets.Restore(fixture.Lock, Assets, Cache, fixture.Archive, cancellation);

    [TestMethod] public void OfflineRestoreStagesExactFilesAndMarkerWithoutNodeOrNetwork()
    {
        var fixture = Valid(); Restore(fixture);
        Assert.AreEqual("javascript", File.ReadAllText(Path.Combine(Assets, "canvaskit.js")));
        Assert.AreEqual("wasm", File.ReadAllText(Path.Combine(Assets, "canvaskit.wasm")));
        Assert.AreEqual("license", File.ReadAllText(Path.Combine(Assets, "LICENSE")));
        Assert.AreEqual(4, Directory.GetFiles(Assets).Length);
        Assert.IsTrue(File.ReadAllText(Path.Combine(Assets, ".mxui-canvaskit-restored")).StartsWith("0.42.0\n"));
        Assert.AreEqual(0, Directory.GetDirectories(Cache).Length);
        File.Delete(Path.Combine(Assets, "canvaskit.js")); Restore(fixture);
        Assert.AreEqual("javascript", File.ReadAllText(Path.Combine(Assets, "canvaskit.js")));
    }
    [TestMethod] public void IntegrityMismatchDoesNotReplacePreviouslyStagedAssets()
    {
        var fixture = Valid(); Restore(fixture);
        File.AppendAllText(fixture.Archive, "tampered");
        Assert.ThrowsExactly<InvalidDataException>(() => Restore(fixture));
        Assert.AreEqual("wasm", File.ReadAllText(Path.Combine(Assets, "canvaskit.wasm")));
        Assert.AreEqual(0, Directory.GetDirectories(Cache).Length);
    }
    [TestMethod] public void MissingRequiredFileDoesNotPublishPartialAssetsOrLeaveScratchDirectory()
    {
        var fixture = Fixture(("package/bin/canvaskit.js", "javascript", TarEntryType.RegularFile));
        Assert.ThrowsExactly<InvalidDataException>(() => Restore(fixture));
        Assert.IsFalse(Directory.Exists(Assets)); Assert.AreEqual(0, Directory.GetDirectories(Cache).Length);
    }
    [TestMethod] public void ArchiveTraversalAndUnrelatedFilesAreNeverExtracted()
    {
        var fixture = Valid(("package/../../escape", "unsafe", TarEntryType.RegularFile),
            ("package/other.js", "unrelated", TarEntryType.RegularFile));
        Restore(fixture); Assert.IsFalse(File.Exists(Path.Combine(_root, "escape")));
        Assert.IsFalse(File.Exists(Path.Combine(Assets, "other.js")));
    }
    [TestMethod] public void SymbolicLinkCannotSupplyARequiredAsset()
    {
        var fixture = Fixture(("package/bin/canvaskit.js", "../../escape", TarEntryType.SymbolicLink));
        Assert.ThrowsExactly<InvalidDataException>(() => Restore(fixture)); Assert.IsFalse(Directory.Exists(Assets));
    }
    [TestMethod] public void DuplicateAssetIsRejectedBeforeStaging()
    {
        var fixture = Valid(("package/bin/canvaskit.js", "duplicate", TarEntryType.RegularFile));
        Assert.ThrowsExactly<InvalidDataException>(() => Restore(fixture)); Assert.IsFalse(Directory.Exists(Assets));
    }
    [TestMethod] public void UntrustedDownloadEndpointIsRejectedEvenForOfflineArchive()
    {
        var fixture = Valid();
        File.WriteAllText(fixture.Lock, File.ReadAllText(fixture.Lock).Replace("https://registry.npmjs.org", "https://other.invalid"));
        Assert.ThrowsExactly<InvalidDataException>(() => Restore(fixture)); Assert.IsFalse(Directory.Exists(Assets));
    }
    [TestMethod] public void CancelledRestoreDoesNotPublishAssets()
    {
        var fixture = Valid(); using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => Restore(fixture, cancellation.Token)); Assert.IsFalse(Directory.Exists(Assets));
    }
}
