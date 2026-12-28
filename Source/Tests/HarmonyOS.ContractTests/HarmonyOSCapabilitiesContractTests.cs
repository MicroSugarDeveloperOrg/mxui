using System.Buffers.Binary;
using MicroSugar.Mxui.Input;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.HarmonyOS;

namespace MicroSugar.Mxui.HarmonyOS.Tests;

[TestClass]
public sealed unsafe class HarmonyOSCapabilitiesContractTests
{
    private static string? _lastOpenUri;
    private static int _openUriReturnCode;

    [TestInitialize]
    public void Init()
    {
        HarmonyOSContext.ResetForTests();
        HarmonyOSClipboard.Backend = null;
        _lastOpenUri = null;
        _openUriReturnCode = 0;
    }

    [TestCleanup]
    public void Cleanup()
    {
        HarmonyOSContext.ResetForTests();
        HarmonyOSClipboard.Backend = null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int StubExternalOpenUri(byte* uriUtf8)
    {
        _lastOpenUri = uriUtf8 is null ? null : Marshal.PtrToStringUTF8((nint)uriUtf8);
        return _openUriReturnCode;
    }

    private sealed class FakeClipboardBackend : IOhosClipboardBackend
    {
        private string? _text;
        private Action? _changed;
        public bool IsTextSupported => true;
        public bool IsImageSupported => true;
        public string? Payload;
        public int SendImageRequest(bool write, long id, string payload)
        {
            if (write) Payload = payload;
            HarmonyOSAsyncRequests.Complete(id, 0, write ? "" : Payload);
            return 0;
        }
        public bool IsChangedNotificationSupported => true;
        public bool SetText(string? text) { _text = text; _changed?.Invoke(); return true; }
        public string? GetText() => _text;
        public void StartWatching(Action changed) => _changed = changed;
        public void StopWatching() => _changed = null;
    }

    [TestMethod]
    public void TextScaleOnlyReportsFiniteChangesAndStopsWithWatcher()
    {
        var preferences = new SystemUiPreferencesProvider();
        preferences.StartWatching();
        int count = 0;
        preferences.Changed += (_, _) => count++;
        try
        {
            Assert.AreEqual(SystemUiPreferenceCapabilities.TextScale, preferences.Capabilities);
            HarmonyOSContext.SystemFontScale = 1.25f;
            HarmonyOSContext.SystemFontScale = 1.25f;
            HarmonyOSContext.SystemFontScale = float.PositiveInfinity;
            HarmonyOSContext.SystemFontScale = 0;
            Assert.AreEqual(1.25, preferences.Current.TextScaleFactor);
            Assert.AreEqual(1, count);
            HarmonyOSContext.NotifyDeviceChanged(HarmonyOSDeviceFormFactor.Phone, 360, 0, false, true);
            Assert.AreEqual(true, preferences.Current.ReducedMotion);
            Assert.IsTrue(preferences.Capabilities.HasFlag(SystemUiPreferenceCapabilities.ReducedMotion));
            Assert.AreEqual(2, count);
        }
        finally { preferences.StopWatching(); }
        HarmonyOSContext.SystemFontScale = 1.5f;
        Assert.AreEqual(2, count);
        Assert.IsNull(preferences.Current.TextScaleFactor);
    }

    [TestMethod, TestCategory("Performance")]
    public void FoldAndPointerChangesAreDeduplicated()
    {
        int count = 0;
        void Observe(AdaptiveEnvironmentSnapshot _) => count++;
        HarmonyOSContext.DeviceChanged += Observe;
        try
        {
            HarmonyOSContext.NotifyDeviceChanged(HarmonyOSDeviceFormFactor.Phone, 380, 0, false);
            Assert.AreEqual(AdaptiveIdiom.Phone, HarmonyOSContext.Device.Idiom);
            HarmonyOSContext.NotifyDeviceChanged(HarmonyOSDeviceFormFactor.Phone, 380, 1, true);
            Assert.AreEqual(AdaptiveIdiom.Tablet, HarmonyOSContext.Device.Idiom);
            Assert.AreEqual(AdaptiveInteraction.Pointer, HarmonyOSContext.Device.Interaction);
            // The runtime itself allocates while it recompiles the loop. A leak per call shows in every round.
            long least = long.MaxValue;
            for (int round = 0; round < 5 && least >= 1024; round++)
            {
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 20000; i++)
                    HarmonyOSContext.NotifyDeviceChanged(HarmonyOSDeviceFormFactor.Phone, 380, 1, true);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - allocated);
            }
            Assert.IsTrue(least < 1024, $"{least} bytes");
            Assert.AreEqual(2, count);
            HarmonyOSContext.NotifyDeviceChanged(HarmonyOSDeviceFormFactor.Phone, 380, 0, false);
            Assert.AreEqual(AdaptiveInteraction.Touch, HarmonyOSContext.Device.Interaction);
        }
        finally { HarmonyOSContext.DeviceChanged -= Observe; }
    }

    [TestMethod]
    public void HardwareStateUsesTheInputMapIncludingAlternateKeys()
    {
        Assert.IsTrue(KeyboardProvider.IsPressed(Key.Enter, code => code == 2119));
        Assert.IsTrue(KeyboardProvider.IsPressed(Key.A, code => code == 2017));
        Assert.IsFalse(KeyboardProvider.IsPressed(Key.RightCtrl, code => code == 2072));
        Assert.IsFalse(KeyboardProvider.IsPressed(Key.None, _ => true));
        Assert.IsTrue(KeyboardProvider.IsPressed(Key.ControlKey, code => code == 2073));
        Assert.IsTrue(KeyboardProvider.IsPressed(Key.ShiftKey, code => code == 2047));
        Assert.IsTrue(KeyboardProvider.IsPressed(Key.Menu, code => code == 2046));
        var provider = new KeyboardProvider();
        HarmonyOSContext.NotifyDeviceChanged(HarmonyOSDeviceFormFactor.TwoInOne, 1000, 0, true);
        Assert.AreEqual(HardwareKeyboardPresence.Unknown, provider.HardwareKeyboard);
        HarmonyOSContext.NotifyDeviceChanged(HarmonyOSDeviceFormFactor.Phone, 380, 0, false, keyboard: HardwareKeyboardPresence.Present);
        Assert.AreEqual(HardwareKeyboardPresence.Present, provider.HardwareKeyboard);
    }

    [TestMethod]
    public async Task ClipboardImagePreservesChannelsAndRejectsMalformedReplies()
    {
        var backend = new FakeClipboardBackend();
        using var provider = new HarmonyOSClipboardPlatform(backend);
        Assert.IsTrue(provider.IsImageSupported);
        Assert.IsTrue(await provider.SetImageAsync(new ClipboardImage(1, 1, [1, 2, 3, 255])));
        Assert.AreEqual("1,1,AQID/w==", backend.Payload);
        backend.Payload = "1,1,bgra-pre," + Convert.ToBase64String([0, 32, 64, 128]);
        CollectionAssert.AreEqual(new byte[] { 128, 64, 0, 128 }, (await provider.GetImageAsync())!.Rgba32);
        backend.Payload = "1,1,rgba,AQID/w==";
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 255 }, (await provider.GetImageAsync())!.Rgba32);
        foreach (var invalid in new[] { "2,1,rgba,AQID/w==", "1,1,rgba,?", "1,1,unknown,AQID/w==", "2147483647,2,rgba," })
        {
            backend.Payload = invalid;
            Assert.IsNull(await provider.GetImageAsync());
        }
    }

    [TestMethod]
    public async Task BookmarkOnlyAcceptsSystemDocumentReadGrants()
    {
        const string uri = "file://docs/storage/Users/currentUser/Documents/test%20file.txt";
        Assert.IsTrue(PickedFileBookmarkProvider.IsDocument(uri));
        Assert.IsFalse(PickedFileBookmarkProvider.IsDocument("file:///data/local/tmp/a"));
        Assert.IsFalse(PickedFileBookmarkProvider.IsDocument("file://docs/a%00b"));
        Assert.IsFalse(PickedFileBookmarkProvider.IsDocument("https://docs/a"));
        var file = PickedFileBookmarkProvider.Create(uri, false);
        Assert.AreEqual("test file.txt", file.Name);
        Assert.IsNull(file.StorageAccess);
        var provider = new PickedFileBookmarkProvider();
        Assert.IsNull(await provider.RestoreAsync(new("Android", uri)));
        Assert.IsNull(await provider.RestoreAsync(new(provider.ProviderId, uri), new CancellationToken(true)));
    }

    [TestMethod]
    public async Task ExternalOpenProviderMapsHostCodesAndDegradesGracefully()
    {
        var provider = new ExternalOpenProvider();
        Assert.AreEqual(ExternalOpenCapabilities.Uri, provider.Capabilities);

        var uriReq = new ExternalOpenRequest(ExternalOpenKind.Uri, "https://example.com/docs");
        Assert.AreEqual(ExternalOpenStatus.Unavailable, (await provider.OpenAsync(uriReq)).Status);

        var fileReq = new ExternalOpenRequest(ExternalOpenKind.File, "/data/test.txt");
        Assert.AreEqual(ExternalOpenStatus.Unsupported, (await provider.OpenAsync(fileReq)).Status);

        var api = new MxuiOhosHostApiV1
        {
            AbiVersion = HarmonyOSAbiConstants.AbiVersion,
            StructSize = (uint)sizeof(MxuiOhosHostApiV1),
            ExternalOpenUri = &StubExternalOpenUri,
        };
        HarmonyOSContext.SetHostApi(in api);

        _openUriReturnCode = 0;
        Assert.IsTrue((await provider.OpenAsync(uriReq)).IsAccepted);
        Assert.AreEqual("https://example.com/docs", _lastOpenUri);

        _openUriReturnCode = -2;
        Assert.AreEqual(ExternalOpenStatus.NoHandler, (await provider.OpenAsync(uriReq)).Status);

        _openUriReturnCode = -3;
        Assert.AreEqual(ExternalOpenStatus.Denied, (await provider.OpenAsync(uriReq)).Status);

        _openUriReturnCode = -1;
        Assert.AreEqual(ExternalOpenStatus.Unavailable, (await provider.OpenAsync(uriReq)).Status);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.AreEqual(ExternalOpenStatus.Cancelled, (await provider.OpenAsync(uriReq, cts.Token)).Status);
    }

    [TestMethod]
    public void ImageMeasurerParsesPngGifBmpAndWebpHeadersAndAppliesDensity()
    {
        // PNG 120x60
        byte[] png = new byte[24];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(png, 0);
        png[12] = (byte)'I'; png[13] = (byte)'H'; png[14] = (byte)'D'; png[15] = (byte)'R';
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16, 4), 120);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20, 4), 60);

        Assert.IsTrue(OhosImageMeasurer.TryParseHeader(png, out int pw, out int ph));
        Assert.AreEqual(120, pw);
        Assert.AreEqual(60, ph);

        var win = new HarmonyOSWindow(windowId: 1, nodeContentHandle: 0, widthPx: 1080, heightPx: 2400, density: 2.0f);
        HarmonyOSContext.Windows.Register(win, makePrimary: true);

        var measurer = new OhosImageMeasurer();
        var size = measurer.Measure(ImageSource.FromBytes(png));
        Assert.AreEqual(60.0, size.Width, 0.001);
        Assert.AreEqual(30.0, size.Height, 0.001);

        // GIF 320x240
        byte[] gif = new byte[10];
        "GIF89a"u8.CopyTo(gif);
        BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(6, 2), 320);
        BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(8, 2), 240);
        Assert.IsTrue(OhosImageMeasurer.TryParseHeader(gif, out int gw, out int gh));
        Assert.AreEqual((320, 240), (gw, gh));

        // BMP 64x48
        byte[] bmp = new byte[26];
        bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(bmp.AsSpan(14, 4), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18, 4), 64);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22, 4), -48); // top-down DIB
        Assert.IsTrue(OhosImageMeasurer.TryParseHeader(bmp, out int bw, out int bh));
        Assert.AreEqual((64, 48), (bw, bh));

        // WebP VP8L 200x100
        byte[] webp = new byte[30];
        "RIFF"u8.CopyTo(webp.AsSpan(0, 4));
        "WEBP"u8.CopyTo(webp.AsSpan(8, 4));
        "VP8L"u8.CopyTo(webp.AsSpan(12, 4));
        webp[20] = 0x2F;
        uint packed = (200u - 1u) | ((100u - 1u) << 14);
        BinaryPrimitives.WriteUInt32LittleEndian(webp.AsSpan(21, 4), packed);
        Assert.IsTrue(OhosImageMeasurer.TryParseHeader(webp, out int ww, out int wh));
        Assert.AreEqual((200, 100), (ww, wh));

        // A stream is read once and stays open
        using var ms = new MemoryStream(png);
        ms.Position = 0;
        Assert.AreEqual(60.0, measurer.Measure(ImageSource.FromStream(ms)).Width, 0.001);
        Assert.AreEqual(60.0, measurer.Measure(ImageSource.FromStream(ms)).Width, 0.001);
        Assert.IsTrue(ms.CanRead);

        // Missing file returns Size.Zero without throwing
        Assert.AreEqual(Size.Zero, measurer.Measure(ImageSource.FromFile("Z:/definitely/missing/ohos.png")));
    }

    [TestMethod]
    public async Task ClipboardUsesProcessLevelBackendHookWhenRegistered()
    {
        using var clipboard = new HarmonyOSClipboardPlatform();
        Assert.IsFalse(clipboard.IsTextSupported);

        HarmonyOSClipboard.Backend = new FakeClipboardBackend();
        int changed = 0;
        clipboard.Changed += (_, _) => changed++;

        Assert.IsTrue(clipboard.IsTextSupported);
        Assert.IsTrue(await clipboard.SetTextAsync("mxui-ohos"));
        Assert.AreEqual("mxui-ohos", await clipboard.GetTextAsync());
        Assert.AreEqual(1, changed);
    }
}
