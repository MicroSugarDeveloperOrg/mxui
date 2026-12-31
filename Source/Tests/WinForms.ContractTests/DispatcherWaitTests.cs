using System.Diagnostics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.WinForms;

namespace WinForms.ContractTests;

[TestClass]
public sealed class DispatcherWaitTests
{
    [TestMethod]
    [Timeout(10000)]
    public void QuitCheckDoesNotHideAnAlreadyQueuedPost()
    {
        // A dedicated thread has no windows, timers or unrelated test runner messages.
        const uint WM_APP = 0x8000, WM_QUIT = 0x12;
        bool posted = false, quit = false, pending = false;
        long elapsed = -1;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var id = GetCurrentThreadId();
                PeekMessageW(out _, 0, 0, 0, 0); // Create the thread queue.
                posted = PostThreadMessageW(id, WM_APP, 0, 0);
                quit = PeekMessageW(out _, 0, WM_QUIT, WM_QUIT, 0);
                using var watchdog = new System.Threading.Timer(_ => PostThreadMessageW(id, 0, 0, 0),
                    null, 2000, Timeout.Infinite);
                var watch = Stopwatch.StartNew();
                MxuiDispatcher.WaitForInput();
                elapsed = watch.ElapsedMilliseconds;
                pending = PeekMessageW(out _, 0, WM_APP, WM_APP, 1);
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.Start();
        Assert.IsTrue(thread.Join(5000), "Watchdog did not wake the wait.");
        Assert.IsNull(failure);
        Assert.IsTrue(posted);
        Assert.IsFalse(quit);
        Assert.IsTrue(pending, "Waiting must not consume the posted message.");
        Assert.IsTrue(elapsed < 1000, $"Wait returned after {elapsed} ms with a message already queued.");
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessageW(uint id, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool PeekMessageW(out NativeMessage message, nint window, uint first, uint last, uint remove);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public nint Window;
        public uint Id;
        public nint WParam, LParam;
        public uint Time;
        public int X, Y, Private;
    }
}
