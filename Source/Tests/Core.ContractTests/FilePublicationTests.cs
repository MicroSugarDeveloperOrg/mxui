using System.IO;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class FilePublicationTests
{
    [TestMethod]
    public async Task KnownNativePermissionFailuresRemainRecoverableInsteadOfBecomingGenericErrors()
    {
        foreach (var (code, status) in new[] { (unchecked((int)0x80070005), FileImportStatus.Denied), (unchecked((int)0x80030005), FileImportStatus.Denied), (unchecked((int)0x80070002), FileImportStatus.NotFound), (unchecked((int)0x800704C7), FileImportStatus.Canceled) })
        {
            using var file = new ImportedFile("native", openReadAsync: _ => Task.FromException<Stream?>(new System.Runtime.InteropServices.COMException("native failure", code)));
            using var read = await file.OpenReadAsync(); Assert.AreEqual(status, read.Status);
        }
    }
    private static ImportedFile Memory(string name = "note.txt", byte[]? bytes = null, Action? opened = null)
        => new(name, contentType: "text/plain", openReadAsync: _ => { opened?.Invoke(); return Task.FromResult<Stream?>(new MemoryStream(bytes ?? new byte[] { 1, 2, 255 }, false)); });
    [TestMethod]
    public async Task TemporaryProviderCanDisappearWhileOwnedStagingRemainsReadable()
    {
        using var source = new MemoryStream(new byte[] { 0, 255, 1 });
        var original = VirtualFileImport.Capture("temporary.bin", source); var held = original.Retain();
        original.Dispose(); source.Dispose();
        using var read = await held.OpenReadAsync(); held.Dispose();
        Assert.AreEqual(FileImportStatus.Success, read.Status); using var copy = new MemoryStream(); await read.Stream!.CopyToAsync(copy);
        CollectionAssert.AreEqual(new byte[] { 0, 255, 1 }, copy.ToArray());
        Assert.IsNull(original.LocalPath); Assert.IsNull(original.Uri); Assert.IsFalse(original.CanPersistReadAccess);
    }
    [TestMethod]
    public void TemporaryCaptureRejectsOversizedAndCanceledProviders()
    {
        using var source = new MemoryStream(new byte[5]);
        Assert.ThrowsExactly<FileImportLimitException>(() => VirtualFileImport.Capture("large", source, 4));
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => VirtualFileImport.Capture("cancel", source, cancellationToken: canceled.Token));
    }
    [TestMethod]
    public async Task SameNamesAndTraversalCannotEscapeTheSnapshotAndSourceIsUnchanged()
    {
        using var first = Memory("../../note.txt"); using var second = Memory("note.txt", new byte[] { 42 });
        using var batch = await FileExportBatch.CreateAsync(new(), new[] { first, second });
        Assert.AreEqual("note.txt", batch.Files[0].Name); Assert.AreNotEqual(batch.Files[0].Path, batch.Files[1].Path);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 255 }, await File.ReadAllBytesAsync(batch.Files[0].Path));
        using var original = await first.OpenReadAsync(); Assert.AreEqual(FileImportStatus.Success, original.Status);
        Assert.AreEqual(2, TransferUriList.Parse(batch.GetUriData().GetText(TransferUriList.Format)).Count);
    }
    [TestMethod]
    public async Task LastSnapshotLeaseReleasesNativeRegistrationAndFilesExactlyOnce()
    {
        using var source = Memory(); var batch = await FileExportBatch.CreateAsync(new(), new[] { source });
        var path = batch.Files[0].Path; var released = 0; batch.OwnNativeLease(new FileImportLease(() => released++));
        var retained = batch.Retain(); batch.Dispose(); Assert.IsTrue(File.Exists(path)); Assert.AreEqual(0, released);
        retained.Dispose(); retained.Dispose(); Assert.IsFalse(File.Exists(path)); Assert.AreEqual(1, released);
        Assert.ThrowsExactly<ObjectDisposedException>(() => batch.Retain());
    }
    [TestMethod]
    public async Task ExportChecksReadPolicyAndBothPerFileAndTotalBudgets()
    {
        var calls = 0; using var first = Memory(opened: () => calls++); using var second = Memory();
        try { using var unexpected = await FileExportBatch.CreateAsync(new(authorizeReadAsync: (_, _) => Task.FromResult(false)), new[] { first }); Assert.Fail(); }
        catch (FileExportException error) { Assert.AreEqual(FileImportStatus.Denied, error.Status); }
        Assert.AreEqual(0, calls);
        try { using var unexpected = await FileExportBatch.CreateAsync(new(maximumBytesPerFile: 2), new[] { first }); Assert.Fail(); }
        catch (FileExportException error) { Assert.AreEqual(FileImportStatus.TooLarge, error.Status); }
        await Assert.ThrowsExactlyAsync<FileImportLimitException>(async () => { using var batch = await FileExportBatch.CreateAsync(new(), new[] { first, second }, 5); });
    }
    [TestMethod]
    public async Task CanceledExportNeverCallsTheProviderOrPublishesAnEmptyBatch()
    {
        var calls = 0; using var file = Memory(opened: () => calls++); using var canceled = new CancellationTokenSource(); canceled.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => { using var batch = await FileExportBatch.CreateAsync(new(), new[] { file }, cancellationToken: canceled.Token); });
        Assert.AreEqual(0, calls);
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => { using var batch = await FileExportBatch.CreateAsync(new(), Array.Empty<ImportedFile>()); });
    }
    [TestMethod]
    public async Task UnsupportedRecoveryReasonsNeverOpenAPicker()
    {
        using var file = Memory(); var calls = 0;
        var service = new FileImportService(reauthorizeReadAsync: (_, _) => { calls++; return Task.FromResult<ImportedFile?>(Memory()); });
        foreach (var reason in new[] { FileImportStatus.Success, FileImportStatus.TooLarge, FileImportStatus.Canceled, FileImportStatus.Unsupported, FileImportStatus.Failed })
        { using var result = await service.RecoverReadAccessAsync(file, reason); Assert.AreEqual(FileImportStatus.Unsupported, result.Status); }
        Assert.AreEqual(0, calls);
    }
    [TestMethod]
    public async Task RecoveryReplacesWithANewAuthorizedHandleWithoutRevivingTheOldOne()
    {
        using var old = Memory(); old.Revoke(); var calls = 0;
        var service = new FileImportService(reauthorizeReadAsync: (request, _) => { calls++; Assert.AreSame(old, request.File); return Task.FromResult<ImportedFile?>(Memory("replacement")); });
        using var recovered = await service.RecoverReadAccessAsync(old, FileImportStatus.Revoked);
        Assert.AreEqual(FileImportStatus.Success, recovered.Status); Assert.AreEqual(1, calls); Assert.IsTrue(old.IsRevoked);
        var retained = recovered.File!.Retain(); recovered.Dispose(); using (retained) using (var read = await retained.OpenReadAsync()) Assert.AreEqual(FileImportStatus.Success, read.Status);
    }
    [TestMethod]
    public async Task ReplacementStillPassesPolicyAndDeniedRecoveryDoesNotLoop()
    {
        using var file = Memory(); var calls = 0; var released = 0;
        var service = new FileImportService(authorizeReadAsync: (_, _) => Task.FromResult(false), reauthorizeReadAsync: (_, _) =>
        { calls++; return Task.FromResult<ImportedFile?>(new("new", openReadAsync: _ => throw new Exception("Must not open"), lease: new FileImportLease(() => released++))); });
        using var result = await service.RecoverReadAccessAsync(file, FileImportStatus.Denied);
        Assert.AreEqual(FileImportStatus.Denied, result.Status); Assert.AreEqual(1, calls); Assert.AreEqual(1, released); Assert.IsNull(result.File);
    }
    [TestMethod]
    public async Task LateRecoveryAfterCancellationReleasesTheNewGrant()
    {
        using var file = Memory(); using var cancel = new CancellationTokenSource(); var released = 0;
        var completion = new TaskCompletionSource<ImportedFile?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new FileImportService(reauthorizeReadAsync: (_, _) => completion.Task);
        var operation = service.RecoverReadAccessAsync(file, FileImportStatus.NotFound, cancel.Token); cancel.Cancel();
        completion.SetResult(new("new", lease: new FileImportLease(() => released++)));
        using var result = await operation; Assert.AreEqual(FileImportStatus.Canceled, result.Status); Assert.AreEqual(1, released);
    }
    private class Clipboard : IClipboardProvider, IClipboardFileExportProvider
    {
        public bool CanPublishFiles => true; public bool Accepted = true;
        public bool IsSupported => true; public bool IsTextSupported => true; public bool IsImageSupported => false; public bool IsChangedNotificationSupported => false;
        public virtual Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken token = default) => Task.FromResult(Accepted);
        public Task<bool> SetTextAsync(string? text) => Task.FromResult(Accepted); public Task<string?> GetTextAsync() => Task.FromResult<string?>(null);
        public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(false); public Task<ClipboardImage?> GetImageAsync() => Task.FromResult<ClipboardImage?>(null);
        public void StartWatching() { } public void StopWatching() { } public event EventHandler? Changed { add { } remove { } }
    }
    private sealed class DelayedClipboard : Clipboard
    {
        public readonly TaskCompletionSource<bool> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken token = default) => Completion.Task;
    }
    [TestMethod]
    public async Task LatePublicationCannotRestoreALeaseAfterApplicationStopOrProviderDetach()
    {
        foreach (var detach in new[] { false, true })
        {
            using var file = Memory(); var batch = await FileExportBatch.CreateAsync(new(), new[] { file }); var path = batch.Files[0].Path;
            var native = new DelayedClipboard(); var facade = new ClipboardService(); facade.Attach(native);
            var write = facade.SetFilesAsync(batch);
            if (detach) facade.Attach(null); else facade.SetListeningEnabled(false);
            native.Completion.SetResult(true); Assert.IsFalse(await write);
            batch.Dispose(); Assert.IsFalse(File.Exists(path));
        }
    }
    [TestMethod]
    public async Task AppClipboardRetainsFilesAfterThePageClosesAndReleasesOnReplacement()
    {
        using var file = Memory(); var batch = await FileExportBatch.CreateAsync(new(), new[] { file }); var path = batch.Files[0].Path;
        var native = new Clipboard(); var facade = new ClipboardService(); facade.Attach(native);
        Assert.IsTrue(facade.CanPublishFiles); Assert.IsTrue((facade.Capabilities & ClipboardCapabilities.WriteFiles) != 0);
        Assert.IsTrue(await facade.SetFilesAsync(batch)); batch.Dispose(); Assert.IsTrue(File.Exists(path));
        native.Accepted = false; Assert.IsFalse(await facade.SetTextAsync("rejected")); Assert.IsTrue(File.Exists(path));
        native.Accepted = true; Assert.IsTrue(await facade.SetTextAsync("new clipboard")); Assert.IsFalse(File.Exists(path));
        facade.Attach(null); Assert.IsFalse(facade.CanPublishFiles);
    }
    [TestMethod]
    public async Task RejectedFilePublicationReleasesItsLeaseWithoutReplacingTheClipboard()
    {
        using var file = Memory(); var batch = await FileExportBatch.CreateAsync(new(), new[] { file }); var path = batch.Files[0].Path;
        var facade = new ClipboardService(); facade.Attach(new Clipboard { Accepted = false }); Assert.IsFalse(await facade.SetFilesAsync(batch));
        batch.Dispose(); Assert.IsFalse(File.Exists(path));
    }
    private sealed class Source(FileExportBatch files) : ISystemDragSource
    {
        public SystemDragRequest? PrepareSystemDrag(Point position, ModifierKeys? modifiers) => new(DataTransferPackage.Empty, files: files);
        public void SystemDragStarted(SystemDragRequest request) { } public void SystemDragCompleted(SystemDragRequest request, DragEffect effect, bool canceled) { }
    }
    [TestMethod]
    public async Task AbandonedFileDragReleasesPreparedSnapshotsAndNativeLeaseCanOutliveCancellation()
    {
        using var file = Memory(); var batch = await FileExportBatch.CreateAsync(new(), new[] { file }); var path = batch.Files[0].Path;
        using var session = new SystemDragSourceSession(new Source(batch));
        Assert.IsTrue(session.Prepare(new(), null)); Assert.IsTrue(session.Prepare(new(), null));
        var nativeLease = session.Request!.Files!.Retain(); batch.Dispose(); Assert.IsTrue(session.Start()); session.Dispose();
        Assert.IsTrue(File.Exists(path)); nativeLease.Dispose(); Assert.IsFalse(File.Exists(path));
    }
}
