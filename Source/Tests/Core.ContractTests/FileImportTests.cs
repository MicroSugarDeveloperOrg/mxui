using System.IO;
using System.Windows.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class FileImportTests
{
    private static ImportedFile Memory(string name = "a", int length = 4, IDisposable? lease = null) => new(name,
        openReadAsync: _ => Task.FromResult<Stream?>(new MemoryStream(new byte[length], false)), lease: lease);
    private sealed class NonSeek(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes, false);
        public bool Closed;
        public override bool CanRead => !Closed; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) => _inner.ReadAsync(buffer, offset, count, token);
        public override void Flush() { } public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException(); public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { Closed = true; if (disposing) _inner.Dispose(); base.Dispose(disposing); }
    }
    [TestMethod]
    public void UriListsAreMetadataWithCommentsUnicodeDeduplicationAndNoImplicitPaths()
    {
        var uris = TransferUriList.Parse("# source\r\nhttps://example.com/中文\r\nhttps://example.com/中文\nfile:///tmp/a%20b.txt\r\n");
        Assert.AreEqual(2, uris.Count); Assert.AreEqual("/tmp/a b.txt", uris[1].LocalPath.Replace('\\', '/'));
        CollectionAssert.AreEqual(uris.ToArray(), TransferUriList.Parse(TransferUriList.Encode(uris)).ToArray());
        using var batch = FileImportBatch.FromUris(uris); Assert.IsTrue(batch.Files.All(file => !file.HasReadAccess));
    }
    /// <summary>GitHub issue 17: the name is the last segment, and a file URI names its path without granting access.</summary>
    [TestMethod]
    [DataRow("file:///tmp/a%20b.txt", "a b.txt", "/tmp/a b.txt")]
    [DataRow("file:///tmp/%E4%B8%AD%E6%96%87%20%23%25.txt", "中文 #%.txt", "/tmp/中文 #%.txt")]
    [DataRow("file:///tmp/folder/", "folder", "/tmp/folder/")]
    [DataRow("https://example.com/files/report.pdf?version=2#page", "report.pdf", null)]
    [DataRow("https://example.com/files/%E4%B8%AD.txt/", "中.txt", null)]
    [DataRow("https://example.com/a%2Fb.txt", "a%2Fb.txt", null)]
    [DataRow("https://example.com/a%5Cb.txt", "a%5Cb.txt", null)]
    [DataRow("https://example.com/a%0Ab.txt", "a%0Ab.txt", null)]
    [DataRow("https://example.com/%20", "%20", null)]
    [DataRow("https://example.com/", "example.com", null)]
    [DataRow("https://example.com", "example.com", null)]
    public void UriImportsAreNamedAfterTheirLastSegment(string text, string name, string? path)
    {
        var uri = new Uri(text);
        using var imported = FileImportBatch.FromUris(new[] { uri });
        using var dropped = FileImportBatch.FromDrop(new DragData { Data = DataTransferPackage.Empty.WithText(text, TransferUriList.Format) });
        foreach (var file in new[] { imported.Files.Single(), dropped.Files.Single() })
        {
            Assert.AreEqual(name, file.Name); Assert.AreEqual(path, file.LocalPath?.Replace('\\', '/'));
            Assert.AreEqual(uri, file.Uri); Assert.IsFalse(file.HasReadAccess);
        }
    }
    [TestMethod]
    public void UnsafeMalformedAndOversizedUriListsRejectBeforeAnyIo()
    {
        foreach (var value in new[] { "javascript:alert(1)", "data:text/plain,secret", "https://user:secret@example.com", "relative/file", "C:\\a.txt", "/etc/passwd", "https://example.com/\0" })
            Assert.ThrowsExactly<FormatException>(() => TransferUriList.Parse(value), value);
        Assert.ThrowsExactly<FormatException>(() => TransferUriList.Parse(new string('x', TransferUriList.MaximumCharacters + 1)));
        Assert.ThrowsExactly<ArgumentException>(() => TransferUriList.Encode(Enumerable.Range(0, 129).Select(i => new Uri($"https://example.com/{i}"))));
    }
    [TestMethod]
    public async Task NativeGrantOutlivesCallbackAndBatchUntilTheLastStreamCloses()
    {
        var released = 0; using var grant = new FileImportLease(() => released++);
        using var source = Memory(lease: grant.Retain()); using var callback = new FileImportBatch(new[] { source });
        var retained = callback.Retain(); source.Dispose(); callback.Dispose(); grant.Dispose();
        using var read = await new FileImportService().OpenReadAsync(retained.Files[0]); retained.Dispose();
        Assert.AreEqual(FileImportStatus.Success, read.Status); Assert.AreEqual(0, released); Assert.AreEqual(4, read.Stream!.Read(new byte[8], 0, 8));
        Assert.IsFalse(read.Stream.CanSeek); Assert.IsFalse(read.Stream.CanWrite); read.Dispose(); read.Dispose(); Assert.AreEqual(1, released);
    }
    [TestMethod]
    public async Task RevokingOneCopyBlocksAllNewOpensButKeepsExistingStreamsOwned()
    {
        var released = 0; using var file = Memory(lease: new FileImportLease(() => released++)); using var other = file.Retain();
        using var read = await file.OpenReadAsync(); other.Revoke();
        using var denied = await file.OpenReadAsync(); Assert.AreEqual(FileImportStatus.Revoked, denied.Status);
        file.Dispose(); other.Dispose(); Assert.AreEqual(0, released); Assert.AreEqual(4, read.Stream!.Read(new byte[4], 0, 4));
        read.Dispose(); Assert.AreEqual(1, released);
    }
    [TestMethod]
    public async Task RevocationDuringNativeOpenClosesTheLateStream()
    {
        var completion = new TaskCompletionSource<Stream?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var file = new ImportedFile("pending", openReadAsync: _ => completion.Task);
        var pending = file.OpenReadAsync(); file.Revoke(); var stream = new NonSeek(new byte[3]); completion.SetResult(stream);
        using var result = await pending; Assert.AreEqual(FileImportStatus.Revoked, result.Status); Assert.IsTrue(stream.Closed);
    }
    [TestMethod]
    public async Task CancellationDuringNativeOpenDiscardsAProviderIgnoringTheToken()
    {
        var completion = new TaskCompletionSource<Stream?>(TaskCreationOptions.RunContinuationsAsynchronously); using var cancel = new CancellationTokenSource();
        using var file = new ImportedFile("pending", openReadAsync: _ => completion.Task);
        var pending = file.OpenReadAsync(cancellationToken: cancel.Token); cancel.Cancel(); var stream = new NonSeek(new byte[1]); completion.SetResult(stream);
        using var result = await pending; Assert.AreEqual(FileImportStatus.Canceled, result.Status); Assert.IsTrue(stream.Closed);
    }
    [TestMethod]
    public async Task KnownLengthAndPreCancellationRejectWithoutCallingTheSource()
    {
        var opened = 0; using var file = new ImportedFile("large", length: 100, openReadAsync: _ => { opened++; return Task.FromResult<Stream?>(new MemoryStream()); });
        using var result = await file.OpenReadAsync(4); Assert.AreEqual(FileImportStatus.TooLarge, result.Status);
        using var cancel = new CancellationTokenSource(); cancel.Cancel(); using var canceled = await file.OpenReadAsync(cancellationToken: cancel.Token);
        Assert.AreEqual(FileImportStatus.Canceled, canceled.Status); Assert.AreEqual(0, opened);
    }
    [TestMethod]
    public async Task UnknownLengthStreamsEnforceTheActualBudgetAndAllowExactEof()
    {
        foreach (var size in new[] { 4, 5 })
        {
            var stream = new NonSeek(new byte[size]); using var file = new ImportedFile("stream", openReadAsync: _ => Task.FromResult<Stream?>(stream));
            var result = await new FileImportService(4).CopyToAsync(file, Stream.Null);
            Assert.AreEqual(size == 4 ? FileImportStatus.Success : FileImportStatus.TooLarge, result); Assert.IsTrue(stream.Closed);
        }
    }
    [TestMethod]
    public async Task NativePermissionAndMissingFileFailuresHaveDistinctResults()
    {
        foreach (var (error, status) in new (Exception, FileImportStatus)[] { (new UnauthorizedAccessException(), FileImportStatus.Denied), (new FileNotFoundException(), FileImportStatus.NotFound), (new IOException(), FileImportStatus.Failed) })
        {
            using var file = new ImportedFile("failed", openReadAsync: _ => Task.FromException<Stream?>(error)); using var result = await file.OpenReadAsync();
            Assert.AreEqual(status, result.Status); Assert.IsNull(result.Stream);
        }
    }
    private sealed class Resolver : IFileImportUriResolver
    {
        public int Calls, Opened; public bool Redirect;
        public bool CanResolve(Uri uri) => uri.Scheme == "https";
        public Task<ImportedFile?> ResolveAsync(Uri uri, CancellationToken token)
        {
            Calls++; return Task.FromResult<ImportedFile?>(new("resolved", Redirect ? new Uri("https://other.example/") : uri,
                openReadAsync: _ => { Opened++; return Task.FromResult<Stream?>(new MemoryStream(new byte[1])); }));
        }
    }
    [TestMethod]
    public async Task UriAccessRequiresBothExplicitApprovalAndAResolver()
    {
        using var file = new ImportedFile("link", new("https://example.com/")); var resolver = new Resolver();
        using var noApproval = await new FileImportService(uriResolver: resolver).OpenReadAsync(file); Assert.AreEqual(FileImportStatus.Denied, noApproval.Status);
        using var denied = await new FileImportService(authorizeReadAsync: (_, _) => Task.FromResult(false), uriResolver: resolver).OpenReadAsync(file);
        Assert.AreEqual(FileImportStatus.Denied, denied.Status); Assert.AreEqual(0, resolver.Calls);
        using var noResolver = await new FileImportService(authorizeReadAsync: (_, _) => Task.FromResult(true)).OpenReadAsync(file); Assert.AreEqual(FileImportStatus.Unsupported, noResolver.Status);
        using var allowed = await new FileImportService(authorizeReadAsync: (_, _) => Task.FromResult(true), uriResolver: resolver).OpenReadAsync(file);
        Assert.AreEqual(FileImportStatus.Success, allowed.Status); Assert.AreEqual(1, resolver.Opened);
    }
    [TestMethod]
    public async Task ResolverCannotSilentlySubstituteAnUnapprovedResource()
    {
        using var file = new ImportedFile("link", new("https://example.com/")); var resolver = new Resolver { Redirect = true };
        using var result = await new FileImportService(authorizeReadAsync: (_, _) => Task.FromResult(true), uriResolver: resolver).OpenReadAsync(file);
        Assert.AreEqual(FileImportStatus.Denied, result.Status); Assert.AreEqual(0, resolver.Opened);
    }
    [TestMethod]
    public void DropBatchKeepsNativeHandlesSeparateFromUriTextAndDeduplicatesAlternatives()
    {
        using var file = new ImportedFile("native", new("file:///tmp/a"), openReadAsync: _ => Task.FromResult<Stream?>(new MemoryStream()));
        var data = new DragData { Files = new[] { new DragFile(file) }, Data = DataTransferPackage.Empty.WithUris(new[] { file.Uri!, new Uri("https://example.com/") }) };
        Assert.IsFalse(data.Files[0].CanOpenRead); Assert.IsTrue(data.Files[0].CanOpenReadAsync);
        using var batch = FileImportBatch.FromDrop(data); Assert.AreEqual(2, batch.Files.Count); Assert.IsTrue(batch.Files[0].HasReadAccess); Assert.IsFalse(batch.Files[1].HasReadAccess);
    }
    private sealed class Command(Action<FileImportBatch> run) : ICommand
    {
        public bool Allowed; public bool CanExecute(object? parameter) => Allowed && parameter is FileImportBatch;
        public void Execute(object? parameter) => run((FileImportBatch)parameter!);
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
    [TestMethod]
    public async Task SceneCommandRetainsTheCallbackBatchForAsynchronousImport()
    {
        using var scene = new DrawingScene(); using var file = Memory(); FileImportBatch? retained = null;
        var command = new Command(batch => retained = batch.Retain()); scene.FileImportCommand = command;
        var data = new DragData { Files = new[] { new DragFile(file) } };
        Assert.IsFalse(scene.CanImportFiles(data, new())); command.Allowed = true; Assert.IsTrue(scene.ImportFiles(data, new()));
        Assert.IsNotNull(retained); file.Dispose(); using (retained) using (var read = await retained.Files[0].OpenReadAsync()) Assert.AreEqual(FileImportStatus.Success, read.Status);
    }
    private sealed class BookmarkProvider : IPickedFileBookmarkProvider, IPickedFileBookmarkRevoker
    {
        public string ProviderId => "test"; public int Restored, Revoked;
        public Task<PickedFile?> RestoreAsync(PickedFileBookmark bookmark, CancellationToken token = default)
        { Restored++; return Task.FromResult<PickedFile?>(new(null, "restored", null, null, () => Task.FromResult<Stream?>(new MemoryStream()))); }
        public Task<bool> RevokeAsync(PickedFileBookmark bookmark, CancellationToken token = default) { Revoked++; return Task.FromResult(true); }
    }
    [TestMethod]
    public async Task BookmarkRestoreAndRevocationNeverUseAnotherProvidersToken()
    {
        var provider = new BookmarkProvider(); var service = new FileImportService();
        Assert.IsNull(await service.RestoreAsync(provider, new("other", "x"))); Assert.IsFalse(await service.RevokePersistentAccessAsync(provider, new("other", "x")));
        Assert.AreEqual(0, provider.Restored); Assert.AreEqual(0, provider.Revoked);
        using var file = await service.RestoreAsync(provider, new("test", "x")); Assert.IsNotNull(file); Assert.IsTrue(await service.RevokePersistentAccessAsync(provider, new("test", "x")));
        Assert.AreEqual(1, provider.Restored); Assert.AreEqual(1, provider.Revoked);
    }
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true); protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true); protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    [TestMethod]
    public async Task ApplicationRegistrationFreezesOptionsAndCreatesPerApplicationServices()
    {
        var options = new FileImportOptions { MaximumBytesPerFile = 2 }; var compile = options.Compile(); options.MaximumBytesPerFile = 100;
        var first = new App(); var second = new App();
        compile(new(first, _ => { }, _ => { })); compile(new(second, _ => { }, _ => { }));
        Assert.AreNotSame(first.GetFileImports(), second.GetFileImports()); using var file = Memory(length: 3);
        Assert.AreEqual(FileImportStatus.TooLarge, await first.GetFileImports().CopyToAsync(file, Stream.Null));
    }
    private class Clipboard : IClipboardProvider, IClipboardDataProvider
    {
        public DataTransferPackage Data = DataTransferPackage.Empty; public int Reads;
        public bool IsSupported => true; public bool IsTextSupported => true; public bool IsImageSupported => false; public bool IsChangedNotificationSupported => false;
        public Task<bool> SetTextAsync(string? text) => Task.FromResult(false); public Task<string?> GetTextAsync() => Task.FromResult<string?>(null);
        public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(false); public Task<ClipboardImage?> GetImageAsync() => Task.FromResult<ClipboardImage?>(null);
        public void StartWatching() { } public void StopWatching() { } public event EventHandler? Changed { add { } remove { } }
        public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken token = default) => Task.FromResult(false);
        public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken token = default) { Reads++; return Task.FromResult<DataTransferPackage?>(Data.Select(formats)); }
    }
    private sealed class FileClipboard : Clipboard, IClipboardFileImportProvider
    {
        public Task<FileImportBatch?> Result = Task.FromResult<FileImportBatch?>(null);
        public Task<FileImportBatch?> GetFileImportsAsync(CancellationToken token = default) => Result;
    }
    [TestMethod]
    public async Task ClipboardFacadePreservesNativeGrantsButLegacyUriFallbackIsMetadataOnly()
    {
        using var file = Memory(); var native = new FileClipboard { Result = Task.FromResult<FileImportBatch?>(new(new[] { file })) };
        var facade = new ClipboardService(); facade.Attach(native);
        using var imported = await facade.GetFileImportsAsync(); Assert.IsNotNull(imported); Assert.IsTrue(imported.Files[0].HasReadAccess); Assert.AreEqual(0, native.Reads);
        Assert.IsTrue((facade.GetCapabilities() & ClipboardCapabilities.ReadFiles) != 0);
        var legacy = new Clipboard { Data = DataTransferPackage.Empty.WithUris(new[] { new Uri("file:///tmp/untrusted") }) }; facade.Attach(legacy);
        using var metadata = await facade.GetFileImportsAsync(); Assert.IsNotNull(metadata); Assert.IsFalse(metadata.Files[0].HasReadAccess); Assert.AreEqual(1, legacy.Reads);
        Assert.IsFalse((facade.GetCapabilities() & ClipboardCapabilities.ReadFiles) != 0);
    }
    [TestMethod]
    public async Task CanceledClipboardReadReleasesALateNativeBatch()
    {
        var released = 0; using var file = Memory(lease: new FileImportLease(() => released++));
        var late = new FileImportBatch(new[] { file }); file.Dispose();
        var completion = new TaskCompletionSource<FileImportBatch?>(TaskCreationOptions.RunContinuationsAsynchronously);
        IClipboardProvider provider = new FileClipboard { Result = completion.Task }; using var cancel = new CancellationTokenSource();
        var read = provider.GetFileImportsAsync(cancel.Token); cancel.Cancel(); completion.SetResult(late);
        try { await read; Assert.Fail("Canceled native read must not publish a batch."); } catch (OperationCanceledException) { }
        Assert.AreEqual(1, released); Assert.IsTrue(late.Files[0].IsRevoked);
    }
    [TestMethod]
    public async Task SuccessfulPersistenceReturnsItsRevocableTokenEvenIfCancellationRacesCompletion()
    {
        var completion = new TaskCompletionSource<PickedFileBookmark?>(TaskCreationOptions.RunContinuationsAsynchronously); var calls = 0;
        using var file = new ImportedFile("persist", openReadAsync: _ => Task.FromResult<Stream?>(new MemoryStream()), persistReadAccessAsync: _ => { calls++; return completion.Task; });
        using var before = new CancellationTokenSource(); before.Cancel(); Assert.IsNull(await file.PersistReadAccessAsync(before.Token)); Assert.AreEqual(0, calls);
        using var cancel = new CancellationTokenSource(); var pending = file.PersistReadAccessAsync(cancel.Token); cancel.Cancel();
        var bookmark = new PickedFileBookmark("test", "native-grant"); completion.SetResult(bookmark); Assert.AreSame(bookmark, await pending);
    }
    [TestMethod]
    public async Task OptInLocalUriResolverStillNeedsApprovalAndRejectsNetworkAuthorities()
    {
        var resolver = new LocalFileImportUriResolver(); Assert.IsFalse(resolver.CanResolve(new("file://server/share/a")));
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, new byte[] { 9, 3 }); using var file = new ImportedFile("uri", new Uri(path));
            using var denied = await new FileImportService(uriResolver: resolver).OpenReadAsync(file); Assert.AreEqual(FileImportStatus.Denied, denied.Status);
            using var output = new MemoryStream();
            Assert.AreEqual(FileImportStatus.Success, await new FileImportService(authorizeReadAsync: (_, _) => Task.FromResult(true), uriResolver: resolver).CopyToAsync(file, output));
            CollectionAssert.AreEqual(new byte[] { 9, 3 }, output.ToArray());
        }
        finally { File.Delete(path); }
    }
}
