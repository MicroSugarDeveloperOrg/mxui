extern alias MxuiWinUI;

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Windows.Storage.Pickers;
using FileDialogHandler = MxuiWinUI::MicroSugar.Mxui.WinUI.FileDialogHandler;

namespace MicroSugar.Mxui.WinUI.Platform.Tests;

[TestClass]
public sealed class FileDialogFolderTests
{
    [TestMethod]
    [DataRow(FilePickerLocation.Unspecified, PickerLocationId.Unspecified)]
    [DataRow(FilePickerLocation.Documents, PickerLocationId.DocumentsLibrary)]
    [DataRow(FilePickerLocation.Desktop, PickerLocationId.Desktop)]
    [DataRow(FilePickerLocation.Downloads, PickerLocationId.Downloads)]
    [DataRow(FilePickerLocation.Pictures, PickerLocationId.PicturesLibrary)]
    [DataRow(FilePickerLocation.Music, PickerLocationId.MusicLibrary)]
    [DataRow(FilePickerLocation.Videos, PickerLocationId.VideosLibrary)]
    [DataRow(FilePickerLocation.Computer, PickerLocationId.ComputerFolder)]
    public void FolderPickerReceivesThePlatformLocation(FilePickerLocation location, PickerLocationId expected)
        => Assert.AreEqual(expected, FileDialogHandler.ToFolderPickerLocation(location));

    [TestMethod]
    [DataRow(null, null)]
    [DataRow("", null)]
    [DataRow("relative", null)]
    [DataRow(@"C:relative", null)]
    [DataRow(@"C:\pick here", @"C:\pick here")]
    [DataRow(@"\\server\share\sub", @"\\server\share\sub")]
    public void OnlyFullyQualifiedInitialDirectoryIsPassedToThePicker(string? path, string? expected)
        => Assert.AreEqual(expected, FileDialogHandler.GetFolderInitialDirectory(path));

    [TestMethod]
    public async Task NullSingleResultAndEmptyMultiResultAreCancellation()
    {
        foreach (var paths in new[] { null, Array.Empty<string>() })
        {
            var result = await FileDialogHandler.CollectFolderResultsAsync(paths);
            Assert.IsTrue(result.IsCanceled);
            Assert.HasCount(0, result.Files);
        }
    }

    [TestMethod]
    public async Task DistinctDirectoryResultsCanEnumerateAndReadTheirOwnFiles()
    {
        var root = Directory.CreateTempSubdirectory("mxui-folder-picker-");
        try
        {
            var alpha = root.CreateSubdirectory("alpha");
            var beta = root.CreateSubdirectory("beta");
            foreach (var directory in new[] { alpha, beta })
                File.WriteAllText(Path.Combine(directory.FullName, "marker.txt"), directory.Name);

            var result = await FileDialogHandler.CollectFolderResultsAsync(new[] { beta.FullName, alpha.FullName });
            Assert.IsFalse(result.IsCanceled);
            CollectionAssert.AreEqual(new[] { beta.FullName, alpha.FullName }, result.Files.Select(file => file.Path).ToArray());
            CollectionAssert.AreEqual(new[] { "beta", "alpha" }, result.Files.Select(file => file.Name).ToArray());
            foreach (var file in result.Files)
            {
                Assert.IsFalse(file.CanSave);
                Assert.IsNull(file.Size);
                Assert.IsNull(file.ContentType);
                Assert.IsNull(await file.OpenReadAsync());
                Assert.IsNotNull(file.StorageAccess?.Directory);
                Assert.IsTrue(file.StorageAccess.CanPersist);
                var child = (await file.StorageAccess.Directory.GetItemsAsync()).Single();
                Assert.AreEqual("marker.txt", child.Name);
                using var stream = await child.OpenReadAsync();
                Assert.IsNotNull(stream);
                using var reader = new StreamReader(stream);
                Assert.AreEqual(file.Name, await reader.ReadToEndAsync());
            }
        }
        finally { root.Delete(recursive: true); }
    }

    [TestMethod]
    public async Task UnavailablePathDoesNotTurnTheSelectionIntoCancelOrDiscardAnotherDirectory()
    {
        var root = Directory.CreateTempSubdirectory("mxui-missing-folder-");
        try
        {
            var missing = Path.Combine(root.FullName, "missing");
            var result = await FileDialogHandler.CollectFolderResultsAsync(new[] { missing, root.FullName });
            Assert.IsFalse(result.IsCanceled);
            Assert.HasCount(2, result.Files);
            Assert.AreEqual(missing, result.Files[0].Path);
            Assert.AreEqual("missing", result.Files[0].Name);
            Assert.IsNull(result.Files[0].StorageAccess);
            Assert.IsNotNull(result.Files[1].StorageAccess?.Directory);
        }
        finally { root.Delete(recursive: true); }
    }
}
