namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ClipboardContentTests
{
    private class Legacy : IClipboardProvider
    {
        public bool IsSupported => true;
        public bool IsTextSupported => true;
        public bool IsImageSupported => false;
        public bool IsChangedNotificationSupported => false;
        public int Writes;
        public string? Text;
        public Task<bool> SetTextAsync(string? text) { Writes++; Text = text; return Task.FromResult(true); }
        public Task<string?> GetTextAsync() => Task.FromResult(Text);
        public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(false);
        public Task<ClipboardImage?> GetImageAsync() => Task.FromResult<ClipboardImage?>(null);
        public event EventHandler? Changed { add { } remove { } }
        public void StartWatching() { }
        public void StopWatching() { }
    }

    private sealed class Versioned : Legacy, IClipboardDataProvider
    {
        internal long Stamp;
        internal DataTransferPackage Package = DataTransferPackage.Empty;
        internal bool ChangeDuringRead;
        public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
        {
            Package = data;
            Stamp++;
            return Task.FromResult(true);
        }
        public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
        {
            if (ChangeDuringRead) Stamp++;
            return Task.FromResult<DataTransferPackage?>(Package.Select(formats));
        }
    }

    [TestMethod]
    public async Task VersionedContentRejectsChangedReadsAndMarkerReplay()
    {
        var os = new Versioned();
        var content = new VersionedClipboardContent(os, () => os.Stamp, () => os.Stamp++);
        var key = new ClipboardObjectKey<object>();
        var value = new object();
        var offer = new ClipboardOffer(DataTransferPackage.Empty.WithText("abc"),
            Objects: ClipboardObjects.Empty.With(key, value));
        Assert.AreEqual(ClipboardStatus.Success, await content.WriteAsync(offer));
        var request = new ClipboardRequest(new[] { DataTransferPackage.Text }, Objects: new[] { key });
        using var first = (await content.ReadAsync(request)).Snapshot!;
        Assert.IsTrue(first.Objects.TryGet(key, out var original));
        Assert.AreSame(value, original);
        Assert.AreEqual("abc", first.Data.GetText());
        os.Stamp++;
        using var replay = (await content.ReadAsync(request)).Snapshot!;
        Assert.IsFalse(replay.Objects.TryGet(key, out _));
        os.ChangeDuringRead = true;
        Assert.AreEqual(ClipboardStatus.Changed, (await content.ReadAsync(request)).Status);
        Assert.AreEqual(ClipboardStatus.Success, await content.ClearAsync());
    }

    [TestMethod]
    public async Task NativeCombinedWriteKeepsLeaseAndNeverPublishesLocalObjects()
    {
        var os = new Versioned();
        var calls = 0;
        var content = new VersionedClipboardContent(os, () => os.Stamp, () => os.Stamp++, (offer, proof) =>
        {
            calls++;
            if (offer.Objects != null || proof == null || offer.Image == null || offer.Files == null)
                return ClipboardStatus.Failed;
            os.Package = offer.Data.WithBytes(VersionedClipboardContent.Marker, proof);
            os.Stamp++;
            return ClipboardStatus.Success;
        });
        using var file = new ImportedFile("test.txt", openReadAsync: _ =>
            Task.FromResult<System.IO.Stream?>(new System.IO.MemoryStream(new byte[] { 42 })));
        var key = new ClipboardObjectKey<object>();
        var value = new object();
        string path;
        using (var files = await FileExportBatch.CreateAsync(new(), new[] { file }))
        {
            path = files.Files[0].Path;
            var offer = new ClipboardOffer(DataTransferPackage.Empty.WithText("abc"),
                new ClipboardImage(1, 1, new byte[] { 255, 0, 0, 128 }), files, ClipboardObjects.Empty.With(key, value));
            Assert.AreEqual(ClipboardStatus.Success, await content.WriteAsync(offer));
        }
        Assert.AreEqual(1, calls);
        Assert.IsTrue(System.IO.File.Exists(path));
        using var read = (await content.ReadAsync(new ClipboardRequest(new[] { DataTransferPackage.Text }, Objects: new[] { key }))).Snapshot!;
        Assert.IsTrue(read.Objects.TryGet(key, out var local));
        Assert.AreSame(value, local);
        os.Stamp++;
        content.CheckOwner();
        Assert.IsFalse(System.IO.File.Exists(path));
    }

    private sealed class Fake : Legacy, IClipboardContent, IClipboardContentLifetime
    {
        public ClipboardCapabilities Capabilities => ClipboardCapabilities.ReadData | ClipboardCapabilities.WriteData;
        public bool SupportsCombinedWrite => true;
        public bool SupportsLocalObjects => true;
        public Action? DuringRead;
        private int _version;
        private ClipboardOffer _offer = new(DataTransferPackage.Empty);

        public Task<ClipboardStatus> WriteAsync(ClipboardOffer offer, CancellationToken cancellationToken = default)
        {
            ClipboardOffer.Validate(offer);
            cancellationToken.ThrowIfCancellationRequested();
            if (offer.Files is not null) return Task.FromResult(ClipboardStatus.Unsupported);
            _offer = offer with { Image = ClipboardSnapshot.CopyImage(offer.Image) };
            _version++;
            return Task.FromResult(ClipboardStatus.Success);
        }

        public Task<ClipboardReadResult> ReadAsync(ClipboardRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var normalized = ClipboardRequest.Normalize(request);
            var version = _version;
            var package = _offer.Data.Select(normalized.Formats);
            var image = normalized.IncludeImage ? _offer.Image : null;
            var objects = (_offer.Objects ?? ClipboardObjects.Empty).Select(normalized.Objects);
            DuringRead?.Invoke();
            if (version != _version) return Task.FromResult(new ClipboardReadResult(ClipboardStatus.Changed, null));
            if (package.Formats.Count == 0 && image is null && objects.IsEmpty)
                return Task.FromResult(new ClipboardReadResult(ClipboardStatus.NoMatch, null));
            return Task.FromResult(new ClipboardReadResult(ClipboardStatus.Success, ClipboardSnapshot.Create(package, image, objects: objects)));
        }

        public void ReleaseOwnership() { _offer = new(DataTransferPackage.Empty); _version++; }
        public Task<ClipboardStatus> ClearAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReleaseOwnership();
            return Task.FromResult(ClipboardStatus.Success);
        }
    }

    [TestMethod]
    public async Task LegacyNeverPublishesPartialOffers()
    {
        var old = new Legacy();
        var content = old.AsContent();
        Assert.AreSame(content, old.AsContent());
        var text = DataTransferPackage.Empty.WithText("text");
        Assert.AreEqual(ClipboardStatus.Unsupported, await content.WriteAsync(new(text.WithText("html", DataTransferPackage.Html))));
        Assert.AreEqual(ClipboardStatus.Unsupported, await content.WriteAsync(new(text, new ClipboardImage(1, 1, new byte[4]))));
        Assert.AreEqual(0, old.Writes);
        Assert.AreEqual(ClipboardStatus.Success, await content.WriteAsync(new(text)));
        Assert.AreEqual(ClipboardStatus.Unsupported, await content.ClearAsync());
        Assert.AreEqual("text", old.Text);
        Assert.ThrowsExactly<ArgumentException>(() => { _ = content.WriteAsync(new(DataTransferPackage.Empty)); });
        Assert.ThrowsExactly<OperationCanceledException>(() => { _ = content.WriteAsync(new(text), new CancellationToken(true)); });
        Assert.ThrowsExactly<ArgumentException>(() => { _ = content.ReadAsync(new(Enumerable.Repeat("text/plain", 33).ToArray())); });
        Assert.AreEqual(1, old.Writes);
    }

    [TestMethod]
    public async Task SnapshotMatchesKeyIdentityAndNeverCombinesVersions()
    {
        var service = new ClipboardService();
        var proxy = service.AsContent();
        var native = new Fake();
        service.Attach(native);
        Assert.AreSame(native, native.AsContent());
        var key = new ClipboardObjectKey<object>();
        var value = new object();
        var image = new ClipboardImage(1, 1, new byte[] { 12, 0, 0, 255 });
        var data = DataTransferPackage.Empty.WithText("a").WithText("b", DataTransferPackage.Html);
        Assert.AreEqual(ClipboardStatus.Success, await proxy.WriteAsync(new(data, image, Objects: ClipboardObjects.Empty.With(key, value))));
        image.Rgba32[0] = 23;
        var request = new ClipboardRequest(new[] { "TEXT/PLAIN" }, IncludeImage: true, Objects: new[] { key });
        using var snapshot = (await proxy.ReadAsync(request)).Snapshot!;
        Assert.AreEqual("a", snapshot.Data.GetText());
        Assert.IsFalse(snapshot.Data.Contains(DataTransferPackage.Html));
        Assert.AreEqual((byte)12, snapshot.Image!.Rgba32[0]);
        Assert.IsTrue(snapshot.Objects.TryGet(key, out var stored));
        Assert.AreSame(value, stored);
        Assert.IsFalse(snapshot.Objects.TryGet(new ClipboardObjectKey<object>(), out _));
        native.DuringRead = native.ReleaseOwnership;
        Assert.AreEqual(ClipboardStatus.Changed, (await proxy.ReadAsync(request)).Status);
        native.DuringRead = null;
        await proxy.WriteAsync(new(data));
        Assert.AreEqual(ClipboardStatus.NoMatch, (await proxy.ReadAsync(new(Array.Empty<string>(), Objects: new[] { key }))).Status);
        native.DuringRead = () => service.Attach(new Legacy());
        Assert.AreEqual(ClipboardStatus.Changed, (await proxy.ReadAsync(request)).Status);
        Assert.IsFalse(proxy.SupportsCombinedWrite);
        Assert.AreEqual(ClipboardStatus.Unsupported, await proxy.ClearAsync());
    }

    [TestMethod]
    public void FileSnapshotOwnsAnIndependentLease()
    {
        using var files = FileImportBatch.FromUris(new[] { new Uri("file:///sample.txt") });
        using var snapshot = ClipboardSnapshot.Create(DataTransferPackage.Empty, files: files);
        files.Dispose();
        using var lease = snapshot.Files!.Retain();
        snapshot.Dispose();
        Assert.AreEqual(1, lease.Files.Count);
        Assert.ThrowsExactly<ObjectDisposedException>(() => snapshot.Files.Retain());
    }
}
