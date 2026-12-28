using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinForms.Render.Tests;

[TestClass]
public class DataTransferInteropTests
{
    private static byte[] Descriptors(params string[] names)
    {
        var bytes = new byte[4 + names.Length * 592]; BitConverter.GetBytes(names.Length).CopyTo(bytes, 0);
        for (var i = 0; i < names.Length; i++) System.Text.Encoding.Unicode.GetBytes(names[i] + "\0").CopyTo(bytes, 4 + i * 592 + 72);
        return bytes;
    }
    [TestMethod]
    public async Task IndexedVirtualFilesAreIndependentOwnedCopiesBeforeNativeMediumRelease()
    {
        var requested = new List<int>(); var releases = 0;
        using var batch = WindowsVirtualFileImports.ReadFiles((index, format) =>
        {
            requested.Add(index);
            var bytes = index < 0 ? Descriptors("first.txt", "second.bin") : new byte[] { (byte)(index + 1), 255 };
            return (new System.IO.MemoryStream(bytes), () => { Array.Clear(bytes); releases++; });
        });
        CollectionAssert.AreEqual(new[] { -1, 0, 1 }, requested); Assert.AreEqual(3, releases);
        using var first = await batch.Files[0].OpenReadAsync(); using var second = await batch.Files[1].OpenReadAsync();
        Assert.AreEqual(1, first.Stream!.ReadByte()); Assert.AreEqual(2, second.Stream!.ReadByte());
        Assert.IsNull(batch.Files[0].LocalPath);
    }
    [TestMethod]
    public void BrokenVirtualFileDescriptorsAndDirectoriesNeverOpenContents()
    {
        foreach (var bytes in new[] { Array.Empty<byte>(), new byte[4], BitConverter.GetBytes(129), Descriptors("") })
            Assert.ThrowsExactly<FormatException>(() => WindowsVirtualFileImports.ParseDescriptors(bytes));
        var folder = Descriptors("folder"); BitConverter.GetBytes(4u).CopyTo(folder, 4); BitConverter.GetBytes(16u).CopyTo(folder, 40);
        Assert.ThrowsExactly<NotSupportedException>(() => WindowsVirtualFileImports.ParseDescriptors(folder));
    }
    [TestMethod]
    public void BrokenVirtualContentReleasesTheHeaderAndPreviouslyOpenedMedium()
    {
        var releases = 0;
        Assert.ThrowsExactly<System.IO.IOException>(() => WindowsVirtualFileImports.ReadFiles((index, _) =>
        {
            if (index == 1) throw new System.IO.IOException("provider expired");
            return (new System.IO.MemoryStream(index < 0 ? Descriptors("a", "b") : new byte[] { 1 }), () => releases++);
        }));
        Assert.AreEqual(2, releases);
    }
    [TestMethod]
    public async Task ExportPublishesFileDropAlongsideUriListWithoutTouchingSystemClipboard()
    {
        using var file = new ImportedFile("copy.txt", openReadAsync: _ => Task.FromResult<System.IO.Stream?>(new System.IO.MemoryStream(new byte[] { 42 })));
        using var batch = await FileExportBatch.CreateAsync(new(), new[] { file });
        var data = ClipboardPlatform.CreateDataObject(batch.GetUriData()); ClipboardPlatform.AddFiles(data, batch);
        using var imported = ClipboardPlatform.ReadFileImports(data); using var read = await imported.Files[0].OpenReadAsync();
        Assert.AreEqual(42, read.Stream!.ReadByte()); Assert.AreEqual("copy.txt", imported.Files[0].Name);
    }
    [TestMethod]
    public async Task NativeFileListCreatesLazyReadHandlesWithoutTouchingTheSystemClipboard()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-missing-" + Guid.NewGuid().ToString("N"));
        var data = new System.Windows.Forms.DataObject(); data.SetData(System.Windows.Forms.DataFormats.FileDrop, false, new[] { path });
        using var files = ClipboardPlatform.ReadFileImports(data);
        Assert.AreEqual(1, files.Files.Count); Assert.AreEqual(path, files.Files[0].LocalPath); Assert.IsTrue(files.Files[0].HasReadAccess);
        using var read = await new FileImportService().OpenReadAsync(files.Files[0]); Assert.AreEqual(FileImportStatus.NotFound, read.Status);
    }
    [TestMethod]
    public async Task UriTextCannotInventANativeWindowsFileGrant()
    {
        var package = DataTransferPackage.Empty.WithUris(new[] { new Uri("file:///C:/private/example.txt"), new Uri("https://example.com/") });
        using var files = ClipboardPlatform.ReadFileImports(ClipboardPlatform.CreateDataObject(package));
        Assert.AreEqual(2, files.Files.Count); Assert.IsTrue(files.Files.All(file => !file.HasReadAccess));
        using var denied = await new FileImportService().OpenReadAsync(files.Files[0]); Assert.AreEqual(FileImportStatus.Denied, denied.Status);
    }
    [TestMethod]
    public void NativeFileListRejectsRelativePathsAndOverBudgetItems()
    {
        var data = new System.Windows.Forms.DataObject(); data.SetData(System.Windows.Forms.DataFormats.FileDrop, false, new[] { "relative.txt" });
        Assert.ThrowsExactly<FormatException>(() => ClipboardPlatform.ReadFileImports(data));
        data.SetData(System.Windows.Forms.DataFormats.FileDrop, false, Enumerable.Repeat("C:\\example.txt", 129).ToArray());
        Assert.ThrowsExactly<FormatException>(() => ClipboardPlatform.ReadFileImports(data));
    }
    [TestMethod]
    public void NativeDragPreviewUsesOwnedStraightAlphaPixelsAndActualDpi()
    {
        var pixels = new byte[] { 10, 20, 30, 128, 40, 50, 60, 255 };
        var preview = new SystemDragPreview("copy", image: new ClipboardImage(2, 1, pixels));
        using var native = WindowsDragPreview.Create(preview, 2);
        CollectionAssert.AreEqual(new byte[] { 30, 20, 10, 128, 60, 50, 40, 255 }, WindowsDragPreview.Bgra(native));
        CollectionAssert.AreEqual(pixels, preview.GetImage()!.Rgba32);
        using var badge = WindowsDragPreview.Create(new SystemDragPreview("copy"), 1.5);
        Assert.AreEqual(390, badge.Width); Assert.AreEqual(72, badge.Height);
    }
    [TestMethod]
    public void NativeDataObjectRoundTripsHtmlRtfAndRawMimeWithoutTouchingSystemClipboard()
    {
        var original = DataTransferPackage.Empty.WithText("中文 😀").WithText("<b>中文 😀</b>", DataTransferPackage.Html)
            .WithText(@"{\rtf1 hello}", DataTransferPackage.Rtf).WithBytes("application/x-custom", new byte[] { 0, 255, 10 });
        var native = ClipboardPlatform.CreateDataObject(original);
        var result = ClipboardPlatform.ReadDataObject(native, original.Formats);
        foreach (var format in original.Formats) CollectionAssert.AreEqual(original.GetBytes(format)!, result.GetBytes(format)!, format);
        Assert.IsTrue(native.TryGetData<string>(System.Windows.Forms.DataFormats.Html, false, out var html));
        Assert.IsTrue(html!.StartsWith("Version:1.0"));
    }
    [TestMethod]
    public void NativeReadsAcceptOnlyTextRawBytesStreamsAndFileLists()
    {
        // Reads use IDataObject.GetData, not TryGetData<T> (NativeAOT-safe); a requested CLR object is ignored.
        var native = new System.Windows.Forms.DataObject();
        native.SetData("application/x-business", false, new object());
        native.SetData("application/x-bytes", false, new byte[] { 1, 2, 3 });
        native.SetData("application/x-stream", false, new MemoryStream(new byte[] { 4, 5 }));
        var result = ClipboardPlatform.ReadDataObject(native, new[] { "application/x-business", "application/x-bytes", "application/x-stream" });
        Assert.AreEqual(2, result.Formats.Count);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, result.GetBytes("application/x-bytes")!);
        CollectionAssert.AreEqual(new byte[] { 4, 5 }, result.GetBytes("application/x-stream")!);
        native.SetData(System.Windows.Forms.DataFormats.FileDrop, false, new[] { Path.Combine(Path.GetTempPath(), "mxui-c144.txt") });
        using var files = ClipboardPlatform.ReadFileImports(native);
        Assert.AreEqual(1, files.Files.Count);
    }
    [TestMethod]
    public void ReadRequestsDoNotExposeOtherFormatsOrDeserializeBusinessObjects()
    {
        var native = new System.Windows.Forms.DataObject();
        native.SetData("application/x-business", false, new object());
        native.SetData(System.Windows.Forms.DataFormats.UnicodeText, false, "plain");
        var result = ClipboardPlatform.ReadDataObject(native, new[] { DataTransferPackage.Text });
        Assert.AreEqual("plain", result.GetText()); Assert.AreEqual(1, result.Formats.Count);
    }
}
