using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MicroSugar.Mxui.Wasm;

namespace MicroSugar.Mxui.Wasm.ContractTests;

[TestClass]
public class DownloadContentWriterTests
{
    [TestMethod]
    public async Task TransfersExactBytesInBoundedChunksAndCommitsOnlyAfterComplete()
    {
        var bytes = Enumerable.Range(0, 200000).Select(i => (byte)i).ToArray();
        using var input = new NonSeekableStream(bytes);
        using var output = new MemoryStream();
        var calls = new List<string>();
        var result = await DownloadContentWriter.SaveAsync(input, default,
            () => { calls.Add("begin"); return 7; },
            (id, buffer, count) =>
            {
                Assert.AreEqual(7, id);
                Assert.IsTrue(count <= 81920);
                calls.Add("append");
                output.Write(buffer, 0, count);
            },
            id => { CollectionAssert.AreEqual(bytes, output.ToArray()); calls.Add("commit"); return true; },
            id => calls.Add("abort"));
        Assert.AreEqual(PickedFileSaveStatus.DownloadRequested, result);
        CollectionAssert.AreEqual(new[] { "begin", "append", "append", "append", "commit", "abort" }, calls);
        Assert.IsTrue(input.CanRead);
    }

    [TestMethod]
    public async Task EmptyContentIsExplicitlyDownloadable()
    {
        var committed = false;
        var aborted = false;
        using var input = new MemoryStream();
        await DownloadContentWriter.SaveAsync(input, default, () => 1,
            (id, bytes, count) => Assert.Fail("Empty content should have no chunks"),
            id => { committed = true; return true; }, id => aborted = true);
        Assert.IsTrue(committed);
        Assert.IsTrue(aborted);
    }

    [TestMethod]
    public async Task CancellationAbortsWithoutCommitAndPreCancellationDoesNotBegin()
    {
        using var input = new MemoryStream(new byte[] { 1 });
        using var cancellation = new CancellationTokenSource();
        var begins = 0;
        var aborts = 0;
        var file = new PickedFile(null, "a", null, null, () => Task.FromResult<Stream?>(null),
            (source, token) => DownloadContentWriter.SaveAsync(source, token, () => ++begins,
                (id, bytes, count) => cancellation.Cancel(),
                id => { Assert.Fail("Canceled content must not download"); return false; }, id => aborts++));
        Assert.AreEqual(PickedFileSaveStatus.Canceled, (await file.SaveAsync(input, cancellation.Token)).Status);
        Assert.AreEqual(1, begins);
        Assert.AreEqual(1, aborts);
        Assert.AreEqual(PickedFileSaveStatus.Canceled, (await file.SaveAsync(input, cancellation.Token)).Status);
        Assert.AreEqual(1, begins);
    }

    [TestMethod]
    public async Task AppendFailurePreservesErrorAndAlwaysAbortsWithoutCommit()
    {
        using var input = new MemoryStream(new byte[] { 1 });
        var error = new IOException("interop failure");
        var aborted = false;
        var file = new PickedFile(null, "a", null, null, () => Task.FromResult<Stream?>(null),
            (source, token) => DownloadContentWriter.SaveAsync(source, token, () => 1,
                (id, bytes, count) => throw error, id => { Assert.Fail(); return false; },
                id => { aborted = true; throw new IOException("cleanup failed"); }));
        var result = await file.SaveAsync(input);
        Assert.AreEqual(PickedFileSaveStatus.Failed, result.Status);
        Assert.AreSame(error, result.Error);
        Assert.IsTrue(aborted);
        Assert.IsTrue(input.CanRead);
    }

    [TestMethod]
    public async Task RejectedDownloadReturnsFailureRatherThanSuccess()
    {
        using var input = new MemoryStream();
        var aborted = false;
        var file = new PickedFile(null, "a", null, null, () => Task.FromResult<Stream?>(null),
            (source, token) => DownloadContentWriter.SaveAsync(source, token, () => 1,
                (id, bytes, count) => { }, id => false, id => aborted = true));
        Assert.AreEqual(PickedFileSaveStatus.Failed, (await file.SaveAsync(input)).Status);
        Assert.IsTrue(aborted);
    }

    private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}
