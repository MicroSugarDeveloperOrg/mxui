using System.IO;
using System.Text.Json;
using MicroSugar.Mxui.Android;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Android.ContractTests;

[TestClass]
public sealed class AndroidSafDirectoryBookmarkTests
{
    private const string Tree = "content://fixture.provider/tree/parent%2Fid";
    private const string OtherTree = "content://fixture.provider/tree/other";
    private const string File = "content://fixture.provider/document/file";
    private const string A = "opaque:id-A";
    private const string B = "relative-looking/B";

    private readonly PermissionDouble _permissions = new();
    private readonly StoreDouble _store = new();

    [TestMethod]
    public void RepeatPersistReusesTokenAndOnlyLastSiblingReleases()
    {
        var scope = Start();
        var a = Persist(scope, A);
        Assert.AreEqual(a, Persist(scope, A));
        var b = Persist(scope, B);
        Assert.AreEqual(1, _permissions.TakeCount);
        Assert.AreEqual(SafRights.Read, Start().Restore(a));
        Assert.IsTrue(Start().Revoke(a));
        Assert.AreEqual(SafRights.None, scope.Restore(a));
        Assert.AreEqual(SafRights.Read, scope.Restore(b));
        Assert.AreEqual(0, _permissions.ReleaseCount);

        var replacement = Persist(scope, A);
        Assert.AreNotEqual(a, replacement);
        Assert.IsFalse(scope.Revoke(a));
        Assert.IsTrue(scope.Revoke(b));
        Assert.AreEqual(0, _permissions.ReleaseCount);
        Assert.IsTrue(scope.Revoke(replacement));
        Assert.AreEqual(1, _permissions.ReleaseCount);
        Assert.AreEqual(SafRights.None, _permissions.Get(Tree));
    }

    [TestMethod]
    public async Task ConcurrentPersistAndRevokeKeepAnyRegisteredSiblingReadable()
    {
        var scope = Start();
        var a = Persist(scope, A);
        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => Persist(scope, B))));
        Assert.IsTrue(results.All(bookmark => bookmark == results[0]));

        using var ready = new Barrier(3);
        var revoking = Task.Run(() => { ready.SignalAndWait(); return scope.Revoke(a); });
        var persisting = Task.Run(() => { ready.SignalAndWait(); return Persist(scope, "C"); });
        ready.SignalAndWait();
        Assert.IsTrue(await revoking);
        Assert.AreEqual(SafRights.Read, scope.Restore(results[0]));
        Assert.AreEqual(SafRights.Read, scope.Restore(await persisting));
        Assert.AreEqual(1, _permissions.TakeCount);
        Assert.AreEqual(0, _permissions.ReleaseCount);
    }

    [TestMethod]
    public void ExternalReadAndWriteRemainBorrowedAcrossRestart()
    {
        _permissions.Set(Tree, SafRights.Read | SafRights.Write);
        var a = Persist(Start(), A);
        Assert.AreEqual(SafRights.Read | SafRights.Write, Start().Restore(a));
        Assert.IsTrue(Start().Revoke(a));
        Assert.AreEqual(SafRights.Read | SafRights.Write, _permissions.Get(Tree));
        Assert.AreEqual(0, _permissions.TakeCount);
        Assert.AreEqual(0, _permissions.ReleaseCount);
    }

    [TestMethod]
    public void FailedLastReleaseIsRetriedWithoutRestoringRevokedBookmark()
    {
        var a = Persist(Start(), A);
        _permissions.FailRelease = true;
        Assert.ThrowsExactly<IOException>(() => Start().Revoke(a));
        Assert.AreEqual(SafRights.None, Start().Restore(a));
        Assert.AreEqual(SafRights.Read, _permissions.Get(Tree));

        _permissions.FailRelease = false;
        Assert.IsTrue(Start().Revoke(a));
        Assert.AreEqual(2, _permissions.ReleaseCount);
        Assert.AreEqual(SafRights.None, _permissions.Get(Tree));
    }

    [TestMethod]
    public void RestartAfterSuccessfulReleaseAndFailedFinalWriteDoesNotReleaseAgain()
    {
        var a = Persist(Start(), A);
        _store.FailWhen = registry => registry.Trees[Tree].PendingRelease == SafRights.None;
        Assert.ThrowsExactly<IOException>(() => Start().Revoke(a));
        Assert.AreEqual(SafRights.None, _permissions.Get(Tree));
        _store.FailWhen = null;

        Assert.IsTrue(Start().Revoke(a));
        Assert.AreEqual(1, _permissions.ReleaseCount);
        Assert.AreEqual(SafRights.None, Start().Restore(a));
    }

    [TestMethod]
    public void RestartAfterTakenPermissionAndInterruptedWriteTreatsObservedReadAsBorrowed()
    {
        _store.FailWhen = registry => registry.Trees[Tree].Bookmarks.Count != 0;
        Assert.ThrowsExactly<IOException>(() => Persist(Start(), A));
        Assert.AreEqual(SafRights.Read, _permissions.Get(Tree));
        Assert.AreEqual(1, _permissions.TakeCount);
        _store.FailWhen = null;

        var recovered = Persist(Start(), A);
        Assert.IsTrue(Start().Revoke(recovered));
        Assert.AreEqual(SafRights.Read, _permissions.Get(Tree));
        Assert.AreEqual(0, _permissions.ReleaseCount);
        Assert.AreEqual(1, _permissions.TakeCount);
    }

    [TestMethod]
    public void FailedPrepareWriteNeverTakesOrReleasesSystemRights()
    {
        _store.FailWhen = _ => true;
        Assert.ThrowsExactly<IOException>(() => Persist(Start(), A));
        Assert.AreEqual(0, _permissions.TakeCount);
        _store.FailWhen = null;
        var a = Persist(Start(), A);

        _store.FailWhen = registry => registry.Trees[Tree].PendingRelease != SafRights.None;
        Assert.ThrowsExactly<IOException>(() => Start().Revoke(a));
        Assert.AreEqual(SafRights.Read, Start().Restore(a));
        Assert.AreEqual(0, _permissions.ReleaseCount);
    }

    [TestMethod]
    public void AlreadyRevokedByAndroidCanBeRemovedWithoutAnotherSystemCall()
    {
        var a = Persist(Start(), A);
        _permissions.Set(Tree, SafRights.None);

        Assert.AreEqual(SafRights.None, Start().Restore(a));
        Assert.IsTrue(Start().Revoke(a));
        Assert.AreEqual(0, _permissions.ReleaseCount);
        Assert.IsNull(Start().Persist(Tree, A, mayTakeRead: false));
    }

    [TestMethod]
    public void CorruptRegistryDoesNotRestoreV2OrReleaseUnknownRights()
    {
        var a = Persist(Start(), A);
        _store.Data = "{}";
        Assert.ThrowsExactly<JsonException>(() => Start().Restore(a));
        Assert.ThrowsExactly<JsonException>(() => Start().Revoke(a));
        Assert.ThrowsExactly<JsonException>(() => Start().RevokeLegacy(Tree));
        Assert.AreEqual(SafRights.Read, _permissions.Get(Tree));
        Assert.AreEqual(0, _permissions.ReleaseCount);
    }

    [TestMethod]
    public void V1FileAndTreeStillRestoreWithSystemRightsAndWithoutAnExistingRegistry()
    {
        _permissions.Set(Tree, SafRights.Read | SafRights.Write);
        _permissions.Set(File, SafRights.Read | SafRights.Write);
        Assert.AreEqual(SafRights.Read | SafRights.Write, Start().RestoreLegacy(Tree));
        Assert.AreEqual(SafRights.Read | SafRights.Write, Start().RestoreLegacy(File));
        Assert.IsTrue(Start().RevokeLegacy(File));
        Assert.AreEqual(SafRights.Write, _permissions.Get(File));

        var a = Persist(Start(), A);
        Assert.IsTrue(Start().Revoke(a));
        Assert.AreEqual(SafRights.Read | SafRights.Write, Start().RestoreLegacy(Tree));
        Assert.IsTrue(Start().RevokeLegacy(Tree));
        Assert.AreEqual(SafRights.Write, _permissions.Get(Tree));
    }

    [TestMethod]
    public void OldV1RevokeDefersReadReleaseAndBlocksV1RestoreAcrossRestart()
    {
        _permissions.Set(Tree, SafRights.Read | SafRights.Write);
        var a = Persist(Start(), A);
        var b = Persist(Start(), B);

        Assert.IsTrue(Start().RevokeLegacy(Tree));
        Assert.AreEqual(SafRights.None, Start().RestoreLegacy(Tree));
        Assert.AreEqual(SafRights.Read | SafRights.Write, Start().Restore(a));
        Assert.IsTrue(Start().Revoke(a));
        Assert.AreEqual(0, _permissions.ReleaseCount);
        Assert.IsTrue(Start().Revoke(b));
        Assert.AreEqual(SafRights.Write, _permissions.Get(Tree));
        Assert.AreEqual(1, _permissions.ReleaseCount);
    }

    [TestMethod]
    public void RecordingV1AgainCancelsDeferredReleaseBeforeV2IsRevoked()
    {
        _permissions.Set(Tree, SafRights.Read | SafRights.Write);
        var a = Persist(Start(), A);
        Assert.IsTrue(Start().RevokeLegacy(Tree));
        Assert.IsTrue(Start().PersistLegacy(Tree, SafRights.Read | SafRights.Write));

        Assert.IsTrue(Start().Revoke(a));
        Assert.AreEqual(0, _permissions.ReleaseCount);
        Assert.AreEqual(SafRights.Read | SafRights.Write, Start().RestoreLegacy(Tree));
        Assert.IsTrue(Start().RevokeLegacy(Tree));
        Assert.AreEqual(SafRights.Write, _permissions.Get(Tree));
    }

    [TestMethod]
    public void V1PersistDuringFrameworkOwnedV2KeepsItsOwnReference()
    {
        var a = Persist(Start(), A);
        Assert.IsTrue(Start().PersistLegacy(Tree, SafRights.Read | SafRights.Write));
        Assert.IsTrue(Start().Revoke(a));
        Assert.AreEqual(0, _permissions.ReleaseCount);
        Assert.AreEqual(SafRights.Read | SafRights.Write, Start().RestoreLegacy(Tree));
        Assert.IsTrue(Start().RevokeLegacy(Tree));
        Assert.AreEqual(SafRights.Write, _permissions.Get(Tree));
    }

    [TestMethod]
    public void V2BookmarkBindsExactlyToTreeDocumentAndId()
    {
        var scope = Start();
        var a = Persist(scope, A);
        var b = Persist(scope, B);
        var other = scope.Persist(OtherTree, A, mayTakeRead: true)!;
        Assert.AreEqual(a, SafDirectoryBookmark.Decode(a.Encode()));
        Assert.AreEqual(SafRights.None, scope.Restore(a with { DocumentId = b.DocumentId }));
        Assert.AreEqual(SafRights.None, scope.Restore(a with { TreeUri = other.TreeUri }));
        Assert.IsFalse(scope.Revoke(a with { BookmarkId = Guid.NewGuid() }));
        Assert.IsNull(SafDirectoryBookmark.Decode("v2:{\"treeUri\":true}"));
        Assert.IsNull(SafDirectoryBookmark.Decode("v3:{}"));
        Assert.IsNull(SafDirectoryBookmark.Decode((a with { TreeUri = Tree + "/document/child" }).Encode()));
        Assert.IsNull(SafDirectoryBookmark.Decode((a with { TreeUri = "https://fixture.provider/tree/a" }).Encode()));
        Assert.IsNull(SafDirectoryBookmark.Decode((a with { TreeUri = "content:///tree/a" }).Encode()));
        Assert.IsNull(SafDirectoryBookmark.Decode((a with { DocumentId = "" }).Encode()));
        Assert.IsNull(SafDirectoryBookmark.Decode((a with { BookmarkId = Guid.Empty }).Encode()));
    }

    [TestMethod]
    public void RegistryFileIgnoresAnInterruptedStagingWriteAndAtomicallyReplacesIt()
    {
        var location = Directory.CreateTempSubdirectory("mxui-c57-");
        try
        {
            var path = Path.Combine(location.FullName, "registry.json");
            var store = new SafBookmarkFile(path);
            var firstProcess = new AndroidSafDirectoryBookmarks(store, _permissions);
            var a = Persist(firstProcess, A);
            System.IO.File.WriteAllText(path + ".new", "{ interrupted");

            var secondProcess = new AndroidSafDirectoryBookmarks(store, _permissions);
            Assert.AreEqual(SafRights.Read, secondProcess.Restore(a));
            var b = Persist(secondProcess, B);
            Assert.IsFalse(System.IO.File.Exists(path + ".new"));
            Assert.AreEqual(SafRights.Read, new AndroidSafDirectoryBookmarks(store, _permissions).Restore(b));
        }
        finally { location.Delete(recursive: true); }
    }

    private AndroidSafDirectoryBookmarks Start() => new(_store, _permissions);

    private static SafDirectoryBookmark Persist(AndroidSafDirectoryBookmarks scope, string id)
        => scope.Persist(Tree, id, mayTakeRead: true)!;

    private sealed class PermissionDouble : ISafPersistedPermissions
    {
        private readonly Dictionary<string, SafRights> _grants = new();
        public int TakeCount { get; private set; }
        public int ReleaseCount { get; private set; }
        public bool FailRelease { get; set; }

        public SafRights Get(string uri) => _grants.GetValueOrDefault(uri);
        public void Set(string uri, SafRights rights) => _grants[uri] = rights;

        public void Take(string uri, SafRights rights)
        {
            TakeCount++;
            Set(uri, Get(uri) | rights);
        }

        public void Release(string uri, SafRights rights)
        {
            ReleaseCount++;
            if (FailRelease) throw new IOException("Injected release failure.");
            Set(uri, Get(uri) & ~rights);
        }
    }

    private sealed class StoreDouble : ISafBookmarkStore
    {
        public string? Data { get; set; }
        public Func<SafBookmarkRegistry, bool>? FailWhen { get; set; }

        public SafBookmarkRegistry Read() => Data is null ? new() :
            JsonSerializer.Deserialize(Data, SafBookmarkJsonContext.Default.SafBookmarkRegistry)!;

        public void Write(SafBookmarkRegistry registry)
        {
            if (FailWhen?.Invoke(registry) == true) throw new IOException("Injected atomic write failure.");
            Data = JsonSerializer.Serialize(registry, SafBookmarkJsonContext.Default.SafBookmarkRegistry);
        }
    }
}
