using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui;

namespace WinForms.ContractTests;

/// <summary>Content is on the clipboard as soon as it is published; keeping it after exit is a separate step that may have to wait.</summary>
[TestClass, DoNotParallelize]
public sealed class ClipboardPersistenceTests
{
    [DllImport("ole32.dll")] private static extern int OleFlushClipboard();

    [TestMethod]
    public void ABusyClipboardDelaysPersistenceWithoutLosingTheContent() => WithClipboard(() =>
    {
        var available = false; var saved = 0;
        Action? retry = null;
        using var resource = new Resource(); using var timer = new Resource();
        using var persistence = new ClipboardPersistence(() => available && OleFlushClipboard() >= 0, (action, _) => { retry = action; return timer; }, () => saved++);

        persistence.Commit(() => Publish("waiting"), [resource]);
        Assert.IsTrue(persistence.IsPending);
        Assert.AreEqual("waiting", Text("waiting"));
        retry!();
        Assert.IsTrue(persistence.IsPending && !resource.Disposed && !timer.Disposed && saved == 0, "Still busy: keep the data and keep trying.");
        available = true;
        Until(() => { retry(); return !persistence.IsPending; });
        Assert.IsTrue(!persistence.IsPending && resource.Disposed && timer.Disposed && saved == 1);
        Assert.AreEqual("waiting", Text("waiting"));
    });

    [TestMethod]
    public void NewContentReleasesWhatWasWaiting() => WithClipboard(() =>
    {
        var available = false;
        Action? retry = null;
        using var first = new Resource(); using var second = new Resource(); using var timer = new Resource();
        using var persistence = new ClipboardPersistence(() => available && OleFlushClipboard() >= 0, (action, _) => { retry = action; return timer; }, () => { });
        persistence.Commit(() => Publish("first"), [first]);
        Assert.AreEqual("first", Text("first"));
        available = true;
        persistence.Commit(() => Publish("second"), [second]);
        Assert.IsTrue(first.Disposed && timer.Disposed);
        Until(() => { retry!(); return second.Disposed; });
        Assert.AreEqual("second", Text("second"));
    });

    [TestMethod]
    public void AFailedPublicationLeavesResourcesAndEarlierContentAlone() => WithClipboard(() =>
    {
        using var first = new Resource(); using var second = new Resource();
        using var persistence = new ClipboardPersistence(() => false, (_, _) => null, () => { });
        persistence.Commit(() => Publish("first"), [first]);
        Assert.ThrowsExactly<InvalidOperationException>(() => persistence.Commit(() => throw new InvalidOperationException(), [second]));
        Assert.IsTrue(persistence.IsPending && !first.Disposed && !second.Disposed);
        Assert.AreEqual("first", Text("first"));
    });

    [TestMethod]
    public void CombinedTextImageAndFilesStayReadable() => WithClipboard(() =>
    {
        const string format = "application/x-mxui-test";
        var path = Path.GetTempFileName();
        try
        {
            using var platform = new MicroSugar.Mxui.WinForms.ClipboardPlatform();
            using var files = FileExportBatch.FromPaths([path]);
            var content = platform.AsContent();
            var image = new ClipboardImage(2, 1, [255, 0, 0, 255, 0, 0, 255, 255]);
            var offer = new ClipboardOffer(DataTransferPackage.Empty.WithText("text").WithBytes(format, [1, 2, 3]), image, files);
            Until(() => content.WriteAsync(offer).Result == ClipboardStatus.Success);
            for (var pass = 0; pass < 2; pass++) // The second pass reads after any delayed persistence.
            {
                ClipboardReadResult? read = null;
                Until(() => (read = content.ReadAsync(new ClipboardRequest([DataTransferPackage.Text, format], true, true)).Result).Status == ClipboardStatus.Success);
                using var snapshot = read!.Snapshot!;
                Assert.AreEqual("text", snapshot.Data.GetText(DataTransferPackage.Text));
                CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, snapshot.Data.GetBytes(format));
                CollectionAssert.AreEqual(image.Rgba32, snapshot.Image!.Rgba32);
                Until(() => { using var bitmap = System.Windows.Forms.Clipboard.GetImage() as System.Drawing.Bitmap; return bitmap?.GetPixel(1, 0).ToArgb() == System.Drawing.Color.Blue.ToArgb(); });
                Assert.AreEqual(path, snapshot.Files!.Files.Single().LocalPath);
                var wait = System.Diagnostics.Stopwatch.StartNew();
                Until(() => wait.ElapsedMilliseconds > 600);
            }
        }
        finally { File.Delete(path); }
    });

    [TestMethod]
    [DataRow(System.Drawing.Imaging.PixelFormat.Format32bppRgb)]
    [DataRow(System.Drawing.Imaging.PixelFormat.Format24bppRgb)]
    [DataRow(System.Drawing.Imaging.PixelFormat.Format16bppRgb565)]
    [DataRow(System.Drawing.Imaging.PixelFormat.Format8bppIndexed)]
    [DataRow(System.Drawing.Imaging.PixelFormat.Format1bppIndexed)]
    public void ImagesFromOtherProgramsDecodeAtEveryDepth(System.Drawing.Imaging.PixelFormat format)
    {
        using var source = new System.Drawing.Bitmap(3, 2);
        for (var i = 0; i < 6; i++) source.SetPixel(i % 3, i / 3, i % 2 == 0 ? System.Drawing.Color.White : System.Drawing.Color.Black);
        using var converted = source.Clone(new System.Drawing.Rectangle(0, 0, 3, 2), format);
        using var file = new MemoryStream();
        converted.Save(file, System.Drawing.Imaging.ImageFormat.Bmp);
        var image = MicroSugar.Mxui.WinForms.ClipboardPlatform.FromDib(file.ToArray()[14..])!; // A DIB is a BMP file without its file header.
        Assert.AreEqual((3, 2), (image.PixelWidth, image.PixelHeight));
        for (var i = 0; i < 6; i++) Assert.AreEqual(i % 2 == 0 ? 255 : 0, (int)image.Rgba32[i * 4], $"{format} pixel {i}");
    }

    /// <summary>Screenshots and WinRT publish a bitmap with colour masks. The CF_DIB that Windows derives from it repeats the masks and lacks three pixels.</summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void ABitmapWithColourMasksKeepsEveryPixelInPlace(bool repeated, bool handle) => WithClipboard(() =>
    {
        const int width = 7, height = 5, header = 124;
        var dib = new byte[header + (repeated ? 12 : 0) + width * height * 4];
        foreach (var (offset, value) in new[] { (0, header), (4, width), (8, height), (12, 1 | 32 << 16), (16, 3), (20, width * height * 4), (40, 0xFF0000), (44, 0xFF00), (48, 0xFF), (52, unchecked((int)0xFF000000)), (56, 0x73524742) })
            BitConverter.TryWriteBytes(dib.AsSpan(offset), value);
        if (repeated) dib.AsSpan(40, 12).CopyTo(dib.AsSpan(header));
        var expected = new byte[width * height * 4];
        using var owner = new System.Windows.Forms.Control();
        for (var i = 0; i < width * height; i++)
        {
            var to = dib.Length - width * height * 4 + ((height - 1 - i / width) * width + i % width) * 4;
            (expected[i * 4], expected[i * 4 + 1], expected[i * 4 + 2], expected[i * 4 + 3]) = ((byte)(i * 7), (byte)(200 - i), (byte)i, 255);
            (dib[to], dib[to + 1], dib[to + 2], dib[to + 3]) = ((byte)i, (byte)(200 - i), (byte)(i * 7), 255);
        }
        Until(() => { if (!OpenClipboard(owner.Handle)) return false; try { EmptyClipboard(); if (handle) PutBitmap(dib, header); else Put(17, dib); return true; } finally { CloseClipboard(); } });
        using var platform = new MicroSugar.Mxui.WinForms.ClipboardPlatform();
        ClipboardReadResult? read = null;
        Until(() => (read = platform.AsContent().ReadAsync(new ClipboardRequest([], IncludeImage: true)).Result).Status == ClipboardStatus.Success);
        using var snapshot = read!.Snapshot!;
        Assert.AreEqual((width, height), (snapshot.Image!.PixelWidth, snapshot.Image.PixelHeight));
        CollectionAssert.AreEqual(expected, snapshot.Image.Rgba32);
    });

    // Reuse the real provider's retry timer and ThreadExit hook. The public
    // write call has no synchronization point between OleSet and OleFlush.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_persistence")]
    private static extern ref ClipboardPersistence? Persistence(MicroSugar.Mxui.WinForms.ClipboardPlatform platform);

    [TestMethod]
    public void ContentThatIsStillWaitingIsKeptWhenTheThreadEnds()
    {
        WithClipboard(() =>
        {
            const string format = "application/x-mxui-test";
            using var published = new ManualResetEventSlim();
            using var taken = new ManualResetEventSlim();
            using var closing = new ManualResetEventSlim();
            var pending = false;
            nint rendered = 0;
            Exception? failure = null;
            var other = new Thread(() =>
            {
                using var window = new System.Windows.Forms.Control();
                if (!published.Wait(5000)) return;
                var handle = window.Handle;
                if (!SpinWait.SpinUntil(() => OpenClipboard(handle), 4000)) return;
                try
                {
                    taken.Set();
                    if (closing.Wait(3000)) rendered = GetClipboardData(FormatId(format));
                }
                finally { CloseClipboard(); }
            });
            other.SetApartmentState(ApartmentState.STA);
            var source = new Thread(() =>
            {
                using var form = new System.Windows.Forms.Form { ShowInTaskbar = false, Opacity = 0, FormBorderStyle = System.Windows.Forms.FormBorderStyle.None };
                form.Shown += (_, _) =>
                {
                    try
                    {
                        // Register before the provider subscribes. The reader must still
                        // have the clipboard open when ThreadExit starts.
                        var thread = Environment.CurrentManagedThreadId;
                        void OnExit(object? sender, EventArgs args)
                        {
                            if (Environment.CurrentManagedThreadId != thread) return;
                            System.Windows.Forms.Application.ThreadExit -= OnExit;
                            closing.Set();
                        }
                        System.Windows.Forms.Application.ThreadExit += OnExit;
                        var platform = new MicroSugar.Mxui.WinForms.ClipboardPlatform();
                        Until(() => platform.SetText("prepare"));
                        var store = Persistence(platform)!;
                        var data = MicroSugar.Mxui.WinForms.ClipboardPlatform.CreateDataObject(
                            DataTransferPackage.Empty.WithText("kept").WithBytes(format, [1, 2, 3]));
                        store.Commit(() =>
                        {
                            System.Windows.Forms.Clipboard.SetDataObject(data, false);
                            published.Set();
                            if (!taken.Wait(4000)) throw new TimeoutException("Reader did not acquire the clipboard.");
                        }, []);
                        pending = store.IsPending;
                    }
                    catch (Exception error) { failure = error; }
                    finally { form.Close(); }
                };
                System.Windows.Forms.Application.Run(form);
            });
            source.SetApartmentState(ApartmentState.STA);
            other.Start(); source.Start();
            Until(() => !source.IsAlive && !other.IsAlive, 12);
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
            Assert.IsTrue(pending, "Content must still be waiting when the source loop exits.");
            Assert.AreNotEqual((nint)0, rendered, "The source did not render the requested format on exit.");
            using var reader = new MicroSugar.Mxui.WinForms.ClipboardPlatform();
            ClipboardReadResult? read = null;
            Until(() => (read = reader.AsContent().ReadAsync(new ClipboardRequest([DataTransferPackage.Text, format])).Result).Status != ClipboardStatus.Busy);
            using var snapshot = read!.Snapshot;
            Assert.AreEqual("kept", snapshot?.Data.GetText());
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, snapshot!.Data.GetBytes(format));
        });
    }

    [DllImport("user32.dll")] private static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll")] private static extern nint SetClipboardData(uint format, nint data);
    private static uint FormatId(string format) => (uint)System.Windows.Forms.DataFormats.GetFormat(format).Id;
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, byte[] info, uint usage, out nint bits, nint section, uint offset);
    private static void PutBitmap(byte[] dib, int header)
    {
        var bitmap = CreateDIBSection(0, dib, 0, out var bits, 0, 0);
        Assert.AreNotEqual(0, bitmap);
        Marshal.Copy(dib, header, bits, dib.Length - header);
        Assert.AreNotEqual(0, SetClipboardData(2, bitmap));
    }
    private static void Put(uint format, byte[] bytes)
    {
        var data = Marshal.AllocHGlobal(bytes.Length); // GMEM_FIXED memory is a valid handle; the clipboard takes it over.
        Marshal.Copy(bytes, 0, data, bytes.Length);
        Assert.AreNotEqual(0, SetClipboardData(format, data));
    }

    // Waiting must pump messages: a program that holds the clipboard may be waiting for this thread to render the data.
    // Another program (clipboard history, remote desktop, a sync tool) may hold the clipboard at any moment.
    private static void Until(Func<bool> done, int seconds = 5)
    {
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while (!done()) { Assert.IsTrue(wait.Elapsed.TotalSeconds < seconds, "The clipboard stayed busy."); System.Windows.Forms.Application.DoEvents(); Thread.Sleep(5); }
    }
    private static string Text(string expected)
    {
        var text = "";
        Until(() => { try { text = System.Windows.Forms.Clipboard.GetText(); } catch (ExternalException) { return false; } return text == expected; });
        return text;
    }
    private static void Publish(string text)
    {
        var data = new System.Windows.Forms.DataObject();
        data.SetText(text);
        System.Windows.Forms.Clipboard.SetDataObject(data, false);
    }

    // These tests need the real clipboard. Put the user's text back afterwards.
    private static void WithClipboard(Action body)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var before = "";
            try { before = System.Windows.Forms.Clipboard.GetText(); body(); }
            catch (Exception error) { failure = error; }
            try { Until(() => { try { System.Windows.Forms.Clipboard.Clear(); return true; } catch (ExternalException) { return false; } }); if (before.Length > 0) { Publish(before); Until(() => OleFlushClipboard() >= 0); } }
            catch (Exception error) { failure ??= error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class Resource : IDisposable
    {
        internal bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }
}
