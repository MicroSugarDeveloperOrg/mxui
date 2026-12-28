extern alias MxuiWinUI;
using MicroSugar.Mxui;
using ClipboardPlatform = MxuiWinUI::MicroSugar.Mxui.WinUI.ClipboardPlatform;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinUI.Platform.Tests;

[TestClass]
public sealed class ContentBridgeTests
{
    [TestMethod]
    public async Task NativePackageViewPreservesExactFormatsWithoutPublication()
    {
        var data = DataTransferPackage.Empty.WithText("plain").WithText("<b>rich</b>", DataTransferPackage.Html);
        var package = new DataPackage();
        var streams = new List<IRandomAccessStream>();
        await ClipboardPlatform.PopulateDataPackageAsync(package, data, streams);
        var view = package.GetView();
        var result = await ClipboardPlatform.ReadDataAsync(view, (string[])[DataTransferPackage.Text, DataTransferPackage.Html]);
        Assert.AreEqual("plain", result.GetText(DataTransferPackage.Text));
        Assert.AreEqual("<b>rich</b>", result.GetText(DataTransferPackage.Html));
        Assert.IsFalse(result.Contains(DataTransferPackage.Rtf));
        using var platform = new ClipboardPlatform();
        var key = new ClipboardObjectKey<object>();
        var local = ClipboardObjects.Empty.With(key, new object());
        Assert.AreEqual(ClipboardStatus.Unsupported, await platform.AsContent().WriteAsync(new(data, Objects: local)));
    }

    [TestMethod]
    public async Task ApplicationFormatsUseStreamsThatReadersCanReopen()
    {
        const string format = "application/x-mxui-test";
        var bytes = Enumerable.Range(1, 20000).Select(value => (byte)value).ToArray();
        var package = new DataPackage();
        var streams = new List<IRandomAccessStream>();
        await ClipboardPlatform.PopulateDataPackageAsync(package, DataTransferPackage.Empty.WithBytes(format, bytes), streams);
        for (var pass = 0; pass < 2; pass++)
        {
            // Other processes clone the stream or open it at a position; ReadDataAsync does the latter.
            var stream = (IRandomAccessStream)await package.GetView().GetDataAsync(format);
            using var clone = stream.CloneStream();
            Assert.AreEqual((ulong)bytes.Length, clone.Size);
            using var reader = new DataReader(stream.GetInputStreamAt(0));
            var read = new byte[bytes.Length];
            Assert.AreEqual((uint)bytes.Length, await reader.LoadAsync((uint)bytes.Length));
            reader.ReadBytes(read);
            CollectionAssert.AreEqual(bytes, read);
        }
        var result = await ClipboardPlatform.ReadDataAsync(package.GetView(), (string[])[format]);
        CollectionAssert.AreEqual(bytes, result.GetBytes(format));
    }

    [TestMethod]
    public async Task FoldersAreImportedNextToFiles()
    {
        var folder = System.IO.Directory.CreateTempSubdirectory("mxui-import-");
        try
        {
            var file = System.IO.Path.Combine(folder.FullName, "note.txt");
            await System.IO.File.WriteAllTextAsync(file, "note");
            using var export = FileExportBatch.FromPaths((string[])[folder.FullName, file]);
            var package = new DataPackage();
            await ClipboardPlatform.AddFilesAsync(package, export);
            using var imports = await ClipboardPlatform.ReadFileImportsAsync(package.GetView());
            CollectionAssert.AreEqual((string[])[folder.FullName, file], imports.Files.Select(item => item.LocalPath).ToArray());
            Assert.AreEqual(folder.Name, imports.Files[0].Name);
            using var opened = await imports.Files[0].OpenReadAsync();
            Assert.AreEqual(FileImportStatus.Denied, opened.Status);
        }
        finally { folder.Delete(true); }
    }

    [TestMethod]
    public async Task CombinedOfferCancellationPrecedesAnyClipboardAccess()
    {
        using var platform = new ClipboardPlatform();
        var content = platform.AsContent();
        Assert.AreSame(platform, content);
        Assert.IsTrue(content.SupportsCombinedWrite);
        Assert.IsFalse(content.SupportsLocalObjects);
        var offer = new ClipboardOffer(DataTransferPackage.Empty.WithText("sample"),
            new ClipboardImage(1, 1, [1, 2, 3, 255]));
        var token = new System.Threading.CancellationToken(true);
        await Assert.ThrowsAsync<OperationCanceledException>(() => content.WriteAsync(offer, token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => content.ClearAsync(token));
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            content.ReadAsync(new ClipboardRequest((string[])[DataTransferPackage.Text], true, true), token));
    }
}
