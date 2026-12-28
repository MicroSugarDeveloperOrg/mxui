using System.IO;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class FileExportPathTests
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mxui-export-paths-" + Guid.NewGuid().ToString("N"));

    [TestInitialize] public void Create() => Directory.CreateDirectory(_root);
    [TestCleanup] public void Delete() => Directory.Delete(_root, true);

    private string Write(string name, int length = 3)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, new byte[length]);
        return path;
    }

    [TestMethod]
    public void PathsAreReferencedWithoutCopyingOrDeleting()
    {
        var image = Write("a #1%.PNG", 7); var other = Write("data.unknown");
        var folder = Directory.CreateDirectory(Path.Combine(_root, "folder")).FullName;
        var batch = FileExportBatch.FromPaths(new[] { image, other, folder + Path.DirectorySeparatorChar });
        CollectionAssert.AreEqual(new[] { image, other, folder }, batch.Files.Select(file => file.Path).ToArray());
        CollectionAssert.AreEqual(new[] { "a #1%.PNG", "data.unknown", "folder" }, batch.Files.Select(file => file.Name).ToArray());
        Assert.AreEqual("image/png", batch.Files[0].ContentType); Assert.AreEqual(7L, batch.Files[0].Length); Assert.IsFalse(batch.Files[0].IsDirectory);
        Assert.IsNull(batch.Files[1].ContentType);
        Assert.IsTrue(batch.Files[2].IsDirectory); Assert.AreEqual(0L, batch.Files[2].Length);
        var uris = TransferUriList.Parse(batch.GetUriData().GetText(TransferUriList.Format));
        CollectionAssert.AreEqual(batch.Files.Select(file => file.Path).ToArray(), uris.Select(uri => uri.LocalPath).ToArray());

        var released = 0; batch.OwnNativeLease(new FileImportLease(() => released++));
        var retained = batch.Retain(); batch.Dispose(); Assert.AreEqual(0, released);
        retained.Dispose(); Assert.AreEqual(1, released);
        Assert.IsTrue(File.Exists(image)); Assert.IsTrue(File.Exists(other)); Assert.IsTrue(Directory.Exists(folder));
    }

    [TestMethod]
    public void InvalidPathsNameTheProblem()
    {
        var file = Write("one.txt"); var missing = Path.Combine(_root, "missing.txt");
        Assert.ThrowsExactly<ArgumentNullException>(() => FileExportBatch.FromPaths(null!));
        Assert.ThrowsExactly<ArgumentException>(() => FileExportBatch.FromPaths(Array.Empty<string>()));
        Assert.ThrowsExactly<ArgumentException>(() => FileExportBatch.FromPaths(new[] { file, "" }));
        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => FileExportBatch.FromPaths(new[] { "one.txt" })).Message, "one.txt");
        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => FileExportBatch.FromPaths(new[] { file, file })).Message, file);
        // The same file written differently is still one file.
        Assert.ThrowsExactly<ArgumentException>(() => FileExportBatch.FromPaths(new[] { file, Path.Combine(_root, ".", "one.txt") }));
        Assert.AreEqual(missing, Assert.ThrowsExactly<FileNotFoundException>(() => FileExportBatch.FromPaths(new[] { file, missing })).FileName);
        Assert.ThrowsExactly<ArgumentException>(() => FileExportBatch.FromPaths(
            Enumerable.Range(0, TransferUriList.MaximumItems + 1).Select(index => Write(index + ".txt")).ToArray()));
    }

    [TestMethod]
    public void DriveRelativePathsAreRejectedOnWindows()
    {
        if (Path.DirectorySeparatorChar != '\\') return;
        foreach (var path in new[] { "C:one.txt", "\\one.txt" })
            Assert.ThrowsExactly<ArgumentException>(() => FileExportBatch.FromPaths(new[] { path }), path);
    }

    [TestMethod]
    public async Task ContentCanBeExportedWithoutPassingAService()
    {
        using var source = new ImportedFile("note.txt", openReadAsync: _ => Task.FromResult<Stream?>(new MemoryStream(new byte[] { 1, 2 }, false)));
        var batch = await FileExportBatch.CreateAsync(new[] { source });
        var path = batch.Files[0].Path;
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, File.ReadAllBytes(path));
        batch.Dispose();
        Assert.IsFalse(File.Exists(path));
    }
}
