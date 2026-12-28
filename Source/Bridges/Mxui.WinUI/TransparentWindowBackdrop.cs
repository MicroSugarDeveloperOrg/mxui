using System.Runtime.InteropServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace MicroSugar.Mxui.WinUI;

/// <summary>Desktop alpha beneath XAML/SwapChainPanel content, with no bitmap or color key.
/// A backdrop instance belongs to exactly one native Window.</summary>
internal sealed class TransparentWindowBackdrop(nint window) : SystemBackdrop
{
    private Windows.UI.Composition.Compositor? _compositor;
    private Windows.UI.Composition.CompositionColorBrush? _brush;
    // Windows Composition uses the OS dispatcher, independently of WinUI's dispatcher.
    // Hold a lazily created controller for this UI thread's lifetime, shared by its windows.
    [ThreadStatic] private static Windows.System.DispatcherQueueController? _queue;
    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        base.OnTargetConnected(target, root);
        EnsureQueue();
        var compositor = _compositor = new Windows.UI.Composition.Compositor();
        var brush = compositor.CreateColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
        try
        {
            SetDesktopAlpha(true);
            target.SystemBackdrop = brush;
            _brush = brush;
        }
        catch { brush.Dispose(); _compositor.Dispose(); _compositor = null; SetDesktopAlpha(false); throw; }
    }
    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        try { target.SystemBackdrop = null; }
        finally
        {
            try { _brush?.Dispose(); _brush = null; _compositor?.Dispose(); _compositor = null; SetDesktopAlpha(false); }
            finally { base.OnTargetDisconnected(target); }
        }
    }
    private static void EnsureQueue()
    {
        if (Windows.System.DispatcherQueue.GetForCurrentThread() is not null) return;
        var options = new QueueOptions { Size = Marshal.SizeOf<QueueOptions>(), ThreadType = 2, Apartment = 2 };
        Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out var native));
        try { _queue = WinRT.MarshalInspectable<Windows.System.DispatcherQueueController>.FromAbi(native); }
        finally { Marshal.Release(native); }
    }
    internal static void ShutdownQueue()
    {
        var queue = _queue; _queue = null;
        if (queue is not null) _ = queue.ShutdownQueueAsync();
    }
    [StructLayout(LayoutKind.Sequential)] private struct QueueOptions { public int Size, ThreadType, Apartment; }
    [DllImport("CoreMessaging.dll", ExactSpelling = true)] private static extern int CreateDispatcherQueueController(QueueOptions options, out nint controller);
    private void SetDesktopAlpha(bool enabled)
    {
        // On Windows 8+ this API enables desktop alpha, not a blur material.
        // An empty blur region keeps every desktop pixel sharp.
        var region = enabled ? CreateRectRgn(-1, -1, 0, 0) : 0;
        if (enabled && region == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var options = new BlurBehind { Flags = enabled ? 3u : 1u, Enabled = enabled ? 1 : 0, Region = region };
            var hr = DwmEnableBlurBehindWindow(window, in options);
            if (enabled) Marshal.ThrowExceptionForHR(hr);
        }
        finally { if (region != 0) DeleteObject(region); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct BlurBehind
    { public uint Flags; public int Enabled; public nint Region; public int TransitionOnMaximized; }
    [DllImport("dwmapi.dll", ExactSpelling = true)] private static extern int DwmEnableBlurBehindWindow(nint hwnd, in BlurBehind options);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(nint value);
}
