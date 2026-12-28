using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.Tests;

[TestClass, DoNotParallelize]
public sealed unsafe class HarmonyOSImageTests
{
    public class Backend : DispatchProxy
    {
        private int _next = 100;
        internal List<nint> Shown { get; } = [];
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == nameof(IOhosArkUINodeBackend.CreateNode)) return (nint)_next++;
            if (method.Name == nameof(IOhosArkUINodeBackend.SetImage)) Shown.Add((nint)args![1]!);
            return method.ReturnType == typeof(bool) ? false : null;
        }
    }

    private sealed class ForwardStream(byte[] data) : MemoryStream(data) { public override bool CanSeek => false; }

    // The host's event loop.
    private static readonly ConcurrentQueue<(nint Callback, nint Data)> Posted = new();
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Post(delegate* unmanaged[Cdecl]<void*, void> callback, void* data) => Posted.Enqueue(((nint)callback, (nint)data));
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int IsUiThread() => 1;

    private readonly ConcurrentQueue<nint> _released = new();
    private Backend _backend = null!;
    private Func<byte[], OhosPixelMap> _decode = null!;
    private int _decodeThread;

    [TestInitialize]
    public void Start()
    {
        if (MxuiApplication.SharedApplication is null)
            ApplicationBuilder.UseMxuiApp<HarmonyOSBridgeContractTests.TestHarmonyOSApp>().UseHarmonyOS().Build();
        HarmonyOSContext.ResetForTests(); Posted.Clear();
        HarmonyOSContext.SetHostApi(new MxuiOhosHostApiV1
        {
            AbiVersion = HarmonyOSAbiConstants.AbiVersion, StructSize = (uint)sizeof(MxuiOhosHostApiV1), PostToUiThread = &Post, IsUiThread = &IsUiThread
        });
        var proxy = DispatchProxy.Create<IOhosArkUINodeBackend, Backend>();
        _backend = (Backend)(object)proxy; HarmonyOSArkUI.Backend = proxy;
        _decode = HarmonyOSArkUI.DecodeImage;
        // The first byte is the handle, the second and third are the size.
        HarmonyOSArkUI.DecodeImage = bytes =>
        {
            _decodeThread = Environment.CurrentManagedThreadId;
            return bytes[0] == 0 ? throw new InvalidDataException("damaged") : new(bytes[0], bytes[1], bytes[2], _released.Enqueue);
        };
    }

    [TestCleanup]
    public void Stop()
    {
        HarmonyOSArkUI.DecodeImage = _decode; HarmonyOSArkUI.Backend = null;
        HarmonyOSContext.ResetForTests();
    }

    private static void Pump(Func<bool> done)
    {
        for (var i = 0; i < 500; i++)
        {
            while (Posted.TryDequeue(out var work)) ((delegate* unmanaged[Cdecl]<void*, void>)work.Callback)((void*)work.Data);
            if (done()) return;
            Thread.Sleep(10);
        }
        Assert.Fail("The image did not finish.");
    }

    [TestMethod]
    public void SmallPicturesAppearAtOnceAndReplacedPicturesAreReleased()
    {
        HarmonyOSContext.Windows.Register(new HarmonyOSWindow(1, 0, 1000, 1000, 2), makePrimary: true);
        using var view = new Image { Source = ImageSource.FromBytes([7, 40, 20]) };
        CollectionAssert.AreEqual(new nint[] { 7 }, _backend.Shown);
        view.Measure(500, 500); Assert.AreEqual(new Size(20, 10), view.DesiredSize);
        view.Source = ImageSource.FromBytes([8, 10, 10]);
        CollectionAssert.AreEqual(new nint[] { 7, 8 }, _backend.Shown);
        CollectionAssert.AreEqual(new nint[] { 7 }, _released.ToArray());
        view.Handler!.DisconnectHandler();
        CollectionAssert.AreEqual(new nint[] { 7, 8, 0 }, _backend.Shown);
        CollectionAssert.AreEqual(new nint[] { 7, 8 }, _released.ToArray());
    }

    [TestMethod]
    public void LargePicturesDecodeInTheBackgroundAndLateResultsAreDropped()
    {
        byte[] Large(byte handle) { var data = new byte[64 * 1024 + 1]; data[0] = handle; data[1] = data[2] = 9; return data; }
        using var view = new Image { Source = ImageSource.FromBytes(Large(1)) };
        view.Source = ImageSource.FromBytes(Large(2));
        Pump(() => _backend.Shown.LastOrDefault() == 2);
        Assert.AreNotEqual(Environment.CurrentManagedThreadId, _decodeThread);
        CollectionAssert.DoesNotContain(_backend.Shown, (nint)1);
        Assert.IsFalse(_released.Contains(2));
    }

    [TestMethod]
    public void MissingAndDamagedPicturesRaiseImageFailedOnce()
    {
        var errors = new List<Exception>();
        using var view = new Image();
        view.ImageFailed += (_, args) => errors.Add(args.Error);
        view.Source = ImageSource.FromAsset("assets/missing.png"); Pump(() => errors.Count == 1);
        view.Source = ImageSource.FromBytes([0, 1, 1]); Pump(() => errors.Count == 2);
        view.Source = ImageSource.FromFile("Z:/definitely/missing/ohos.png"); Pump(() => errors.Count == 3);
        view.Source = ImageSource.FromAsset("../escape.png"); Pump(() => errors.Count == 4);
        Assert.IsInstanceOfType<FileNotFoundException>(errors[0]);
        Assert.IsInstanceOfType<InvalidDataException>(errors[1]);
        Assert.IsInstanceOfType<IOException>(errors[2]);
        Assert.IsTrue(_backend.Shown.All(static handle => handle == 0));
    }

    [TestMethod]
    public void AssetsAndStreamsAreSharedByMeasuringAndShowing()
    {
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        using var forward = new ForwardStream(png); var source = ImageSource.FromStream(forward);
        Assert.IsTrue(OhosImageMeasurer.TryGetPixelDimensions(source, out var width, out var height)); Assert.AreEqual((1, 1), (width, height));
        using (var view = new Image { Source = source }) Assert.AreEqual((nint)png[0], _backend.Shown[^1]);
        Assert.IsTrue(forward.CanRead);

        MemoryStream? opened = null;
        HarmonyOSArkUI.OpenImageAsset = name => name == "assets/image.png" ? opened = new(png) : null;
        var asset = ImageSource.FromAsset("assets/image.png");
        Assert.IsTrue(OhosImageMeasurer.TryGetPixelDimensions(asset, out _, out _)); Assert.IsFalse(opened!.CanRead);
        using (var view = new Image { Source = asset }) Assert.AreEqual((nint)png[0], _backend.Shown[^1]);
        Assert.IsFalse(opened.CanRead);
        using var file = OhosImageData.Open(asset); Assert.AreEqual(png.Length, file.Length);
    }

    [TestMethod]
    public void DecodedPixelsBecomeStraightRgba()
    {
        byte[] pixels = [60, 30, 0, 120, 9, 9, 9, 0, 1, 2, 3, 255];
        OhosPixelMap.ToStraightRgba(pixels, swapRedAndBlue: true, premultiplied: true);
        CollectionAssert.AreEqual(new byte[] { 0, 64, 128, 120, 9, 9, 9, 0, 3, 2, 1, 255 }, pixels);

        byte[] jpeg = [0xFF, 0xD8, 0xFF], webp = "RIFF"u8.ToArray();
        Assert.AreEqual(8, OhosPixelMap.GetSample(jpeg, 8000, 4000, (100, 50)));
        Assert.AreEqual(4, OhosPixelMap.GetSample(jpeg, 512, 256, (127, 64)));
        Assert.AreEqual(1, OhosPixelMap.GetSample(jpeg, 100, 50, (100, 50)));
        Assert.AreEqual(1, OhosPixelMap.GetSample(webp, 8000, 4000, (100, 50)));
        Assert.IsTrue(OhosPixelMap.DependsOnDevice([0, 0, 0, 24, .. "ftypheic"u8])); Assert.IsFalse(OhosPixelMap.DependsOnDevice([1, 2]));
    }
}
