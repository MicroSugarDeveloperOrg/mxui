using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Platform;

namespace MicroSugar.Mxui.ContractTests;

// Fake ABI objects, no HWND, native window, system keyboard or message pump is created.
[TestClass, DoNotParallelize]
public unsafe sealed class WindowsInputPaneTests
{
    private static nint _pane, _returnedPane, _hwnd;
    private static Guid _iid;
    private static int _getHr, _requestHr, _shows, _hides, _releases;
    private static byte _accepted;
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int Get(nint self, nint hwnd, Guid* iid, nint* pane)
    { _hwnd = hwnd; _iid = *iid; *pane = _returnedPane; return _getHr; }
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int Show(nint self, byte* accepted) { _shows++; *accepted = _accepted; return _requestHr; }
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int Hide(nint self, byte* accepted) { _hides++; *accepted = _accepted; return _requestHr; }
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static uint Release(nint self) { _releases++; return 0; }
    private sealed class Objects : IDisposable
    {
        private readonly nint* _factoryTable = (nint*)NativeMemory.AllocZeroed(8, (nuint)sizeof(nint));
        private readonly nint* _paneTable = (nint*)NativeMemory.AllocZeroed(8, (nuint)sizeof(nint));
        private readonly nint* _factoryObject = (nint*)NativeMemory.AllocZeroed(1, (nuint)sizeof(nint));
        private readonly nint* _paneObject = (nint*)NativeMemory.AllocZeroed(1, (nuint)sizeof(nint));
        public nint Factory => (nint)_factoryObject;
        public Objects()
        {
            _getHr = _requestHr = _shows = _hides = _releases = 0; _accepted = 1;
            _factoryTable[6] = (nint)(delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)&Get;
            _paneTable[2] = (nint)(delegate* unmanaged[Stdcall]<nint, uint>)&Release;
            _paneTable[6] = (nint)(delegate* unmanaged[Stdcall]<nint, byte*, int>)&Show;
            _paneTable[7] = (nint)(delegate* unmanaged[Stdcall]<nint, byte*, int>)&Hide;
            *_factoryObject = (nint)_factoryTable; *_paneObject = (nint)_paneTable;
            _returnedPane = _pane = (nint)_paneObject;
        }
        public void Dispose() { NativeMemory.Free(_factoryTable); NativeMemory.Free(_paneTable); NativeMemory.Free(_factoryObject); NativeMemory.Free(_paneObject); _pane = _returnedPane = 0; }
    }
    [TestMethod]
    public void HwndInterfaceAndOneByteResultUseDistinctShowHideSlots()
    {
        using var objects = new Objects();
        Assert.AreEqual(SoftKeyboardResult.Submitted, WindowsInputPane.Submit(objects.Factory, 123, true));
        Assert.AreEqual((nint)123, _hwnd); Assert.AreEqual(new Guid("8A6B3F26-7090-4793-944C-C3F2CDE26276"), _iid);
        Assert.AreEqual(1, _shows); Assert.AreEqual(0, _hides); Assert.AreEqual(1, _releases);
        Assert.AreEqual(SoftKeyboardResult.Submitted, WindowsInputPane.Submit(objects.Factory, 123, false));
        Assert.AreEqual(1, _shows); Assert.AreEqual(1, _hides); Assert.AreEqual(2, _releases);
    }
    [TestMethod]
    public void UnsupportedRejectedAndFailedRequestsReleaseReturnedReferences()
    {
        using var objects = new Objects(); _getHr = unchecked((int)0x80004002);
        Assert.AreEqual(SoftKeyboardResult.Unsupported, WindowsInputPane.Submit(objects.Factory, 123, true)); Assert.AreEqual(1, _releases); Assert.AreEqual(0, _shows);
        _getHr = 0; _accepted = 0;
        Assert.AreEqual(SoftKeyboardResult.Rejected, WindowsInputPane.Submit(objects.Factory, 123, false)); Assert.AreEqual(2, _releases);
        _accepted = 1; _requestHr = unchecked((int)0x80004005);
        Assert.AreEqual(SoftKeyboardResult.Rejected, WindowsInputPane.Submit(objects.Factory, 123, true)); Assert.AreEqual(3, _releases);
        _returnedPane = 0;
        Assert.AreEqual(SoftKeyboardResult.Unsupported, WindowsInputPane.Submit(objects.Factory, 123, true)); Assert.AreEqual(3, _releases);
        Assert.AreEqual(SoftKeyboardResult.Unsupported, WindowsInputPane.Request(0, true));
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void AbiDispatchBudget()
    {
        using var objects = new Objects(); var bytes = GC.GetAllocatedBytesForCurrentThread(); var timer = Stopwatch.StartNew();
        for (var i = 0; i < 2000; i++) WindowsInputPane.Submit(objects.Factory, 123, (i & 1) == 0);
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"Windows InputPane 2000 fake ABI requests, no native window/keyboard: {timer.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.AreEqual(2000, _releases); Assert.IsLessThan(1000d, timer.Elapsed.TotalMilliseconds); Assert.IsLessThan(1024L * 1024, bytes);
    }
}
