using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class PickedFileSaveContractTests
{
    private static PickedFile Target(Func<Stream, CancellationToken, Task<PickedFileSaveStatus>>? save = null)
        => new("not-an-authority", "target.bin", null, null, () => Task.FromResult<Stream?>(null), save);

    [TestMethod]
    public async Task LegacyReadOnlyResultDoesNotInferWritePermissionFromPath()
    {
        var file = new PickedFile("existing-path", "a", null, null, () => Task.FromResult<Stream?>(null));
        using var source = new MemoryStream(new byte[] { 1, 2 });
        Assert.IsFalse(file.CanSave);
        Assert.AreEqual(PickedFileSaveStatus.Unsupported, (await file.SaveAsync(source)).Status);
        Assert.AreEqual(0L, source.Position);
        Assert.IsTrue(source.CanRead);
    }

    [TestMethod]
    public async Task SaveIsLazyBorrowsSourceAndStartsAtCurrentPosition()
    {
        var calls = 0;
        using var output = new MemoryStream();
        var file = Target(async (source, token) =>
        {
            calls++;
            await source.CopyToAsync(output, token);
            return PickedFileSaveStatus.Saved;
        });
        Assert.IsTrue(file.CanSave);
        Assert.AreEqual(0, calls);
        using var source = new MemoryStream(new byte[] { 1, 2, 3 });
        source.Position = 1;
        Assert.AreEqual(PickedFileSaveStatus.Saved, (await file.SaveAsync(source)).Status);
        CollectionAssert.AreEqual(new byte[] { 2, 3 }, output.ToArray());
        Assert.IsTrue(source.CanRead);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task PreCancellationNeverInvokesWriterOrConsumesSource()
    {
        var calls = 0;
        var file = Target((source, token) => { calls++; return Task.FromResult(PickedFileSaveStatus.Saved); });
        using var source = new MemoryStream(new byte[] { 1 });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.AreEqual(PickedFileSaveStatus.Canceled, (await file.SaveAsync(source, cancellation.Token)).Status);
        Assert.AreEqual(0, calls);
        Assert.AreEqual(0L, source.Position);
    }

    [TestMethod]
    public async Task WriterFailureIsNotCancellationAndPreservesOriginalError()
    {
        var error = new IOException("disk full");
        var file = Target((source, token) => Task.FromException<PickedFileSaveStatus>(error));
        using var source = new MemoryStream();
        var result = await file.SaveAsync(source);
        Assert.AreEqual(PickedFileSaveStatus.Failed, result.Status);
        Assert.AreSame(error, result.Error);
        Assert.IsTrue(source.CanRead);
    }

    [TestMethod]
    public async Task UnrelatedOperationCanceledExceptionIsFailure()
    {
        var file = Target((source, token) => throw new OperationCanceledException());
        using var source = new MemoryStream();
        Assert.AreEqual(PickedFileSaveStatus.Failed, (await file.SaveAsync(source)).Status);
    }

    [TestMethod]
    public async Task InvalidSourceAndInvalidProviderStatusAreFailures()
    {
        var file = Target((source, token) => Task.FromResult((PickedFileSaveStatus)999));
        Assert.AreEqual(PickedFileSaveStatus.Failed, (await file.SaveAsync(null!)).Status);
        using var source = new MemoryStream();
        Assert.AreEqual(PickedFileSaveStatus.Failed, (await file.SaveAsync(source)).Status);
        source.Dispose();
        Assert.AreEqual(PickedFileSaveStatus.Failed, (await file.SaveAsync(source)).Status);
    }

    [TestMethod]
    public async Task BrowserRequestDoesNotClaimDiskSave()
    {
        using var source = new MemoryStream();
        var file = Target((input, token) => Task.FromResult(PickedFileSaveStatus.DownloadRequested));
        Assert.AreEqual(PickedFileSaveStatus.DownloadRequested, (await file.SaveAsync(source)).Status);
    }

    [TestMethod]
    public async Task ConcurrentSavesAreSerializedAndWaitingCancellationDoesNotReleaseOwner()
    {
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var file = Target(async (input, token) =>
        {
            calls++;
            started.TrySetResult(true);
            await release.Task;
            return PickedFileSaveStatus.Saved;
        });
        using var firstInput = new MemoryStream();
        using var secondInput = new MemoryStream();
        var first = file.SaveAsync(firstInput);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var cancellation = new CancellationTokenSource();
        var waiting = file.SaveAsync(secondInput, cancellation.Token);
        cancellation.Cancel();
        Assert.AreEqual(PickedFileSaveStatus.Canceled, (await waiting).Status);
        Assert.AreEqual(1, calls);
        var next = file.SaveAsync(secondInput);
        Assert.AreEqual(1, calls);
        release.SetResult(true);
        Assert.AreEqual(PickedFileSaveStatus.Saved, (await first).Status);
        Assert.AreEqual(PickedFileSaveStatus.Saved, (await next).Status);
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public async Task LocalSaveDoesNotCreateTargetUntilCommitAndTruncatesOldTail()
    {
        var path = Path.Combine(Path.GetTempPath(), "mxui-save-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var file = Target((source, token) => PickedFileStorage.SavePathAsync(path, source, token));
            Assert.IsFalse(File.Exists(path));
            using var first = new MemoryStream(new byte[] { 1, 2, 3, 4 });
            Assert.AreEqual(PickedFileSaveStatus.Saved, (await file.SaveAsync(first)).Status);
            using var second = new MemoryStream(new byte[] { 9 });
            Assert.AreEqual(PickedFileSaveStatus.Saved, (await file.SaveAsync(second)).Status);
            CollectionAssert.AreEqual(new byte[] { 9 }, File.ReadAllBytes(path));
            using var empty = new MemoryStream();
            Assert.AreEqual(PickedFileSaveStatus.Saved, (await file.SaveAsync(empty)).Status);
            Assert.AreEqual(0L, new FileInfo(path).Length);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [TestMethod]
    public async Task TargetCloseFailureMustNotReportSuccess()
    {
        var error = new IOException("close failed");
        var file = Target((source, token) => PickedFileStorage.SaveStreamAsync(() => new CloseFailureStream(error), source, token));
        using var source = new MemoryStream(new byte[] { 1 });
        var result = await file.SaveAsync(source);
        Assert.AreEqual(PickedFileSaveStatus.Failed, result.Status);
        Assert.AreSame(error, result.Error);
        Assert.IsTrue(source.CanRead);
    }

    [TestMethod]
    public async Task NativeProviderOpenFailureMustNotReportUnsupportedOrSuccess()
    {
        var file = Target((source, token) => PickedFileStorage.SaveStreamAsync(() => null, source, token));
        using var source = new MemoryStream();
        Assert.AreEqual(PickedFileSaveStatus.Failed, (await file.SaveAsync(source)).Status);
    }

    private sealed class CloseFailureStream(Exception error) : MemoryStream
    {
        protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) throw error; }
    }

    [TestMethod]
    public async Task SourceFailureClosesTargetAndPreservesPrimaryErrorEvenIfCloseAlsoFails()
    {
        var primary = new IOException("source read failed");
        var closed = false;
        var target = new RecordingCloseStream(() => closed = true);
        var file = Target((input, token) => PickedFileStorage.SaveStreamAsync(() => target, input, token));
        using var source = new FailingInput(primary);
        var result = await file.SaveAsync(source);
        Assert.AreEqual(PickedFileSaveStatus.Failed, result.Status);
        Assert.AreSame(primary, result.Error);
        Assert.IsTrue(closed);
        Assert.IsTrue(source.CanRead);
    }

    [TestMethod]
    public async Task InProgressCancellationClosesNativeTargetAndLeavesSourceOwnedByCaller()
    {
        using var cancellation = new CancellationTokenSource();
        var closed = false;
        var target = new RecordingCloseStream(() => closed = true);
        using var source = new CancelingInput(cancellation);
        var file = Target((input, token) => PickedFileStorage.SaveStreamAsync(() => target, input, token));
        var result = await file.SaveAsync(source, cancellation.Token);
        Assert.AreEqual(PickedFileSaveStatus.Canceled, result.Status);
        Assert.IsTrue(closed);
        Assert.IsTrue(source.CanRead);
    }

    private sealed class RecordingCloseStream(Action closed) : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { closed(); throw new IOException("secondary close failure"); }
        }
    }

    private class FailingInput(Exception error) : Stream
    {
        public override bool CanRead => true;
        public override bool CanWrite => false;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw error;
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) => Task.FromException<int>(error);
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long length) => throw new NotSupportedException();
    }

    private sealed class CancelingInput(CancellationTokenSource cancellation) : FailingInput(new OperationCanceledException())
    {
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
        {
            cancellation.Cancel();
            return Task.FromCanceled<int>(token);
        }
    }
}
