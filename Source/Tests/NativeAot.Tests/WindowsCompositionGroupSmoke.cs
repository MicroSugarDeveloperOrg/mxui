using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.NativeWindows;

namespace MicroSugar.Mxui.AotSmoke;

// Exercise raw COM/D3D/DWM through a real HWND without referencing reflection-heavy WinForms.
// Blank uploaded pixels deliberately make this an ABI/lifetime test, not visual acceptance.
internal static class WindowsCompositionGroupSmoke
{
    internal static void Verify()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) throw new NotSupportedException("A Windows DWM session is required for this dedicated smoke.");
        var window = CreateWindowExW(0, "STATIC", "Mxui DWM AOT contract", 0x80000000, 0, 0, 128, 96, 0, 0, 0, 0);
        if (window == 0) throw new InvalidOperationException("AOT test HWND creation failed: " + Marshal.GetLastWin32Error());
        try
        {
            using var host = new Host(); var callbacks = new ConcurrentQueue<Action>(); var paints = 0;
            using var feature = new WindowsIndependentCompositionFeature(host, window,
                (info, _) => { paints++; return new byte[checked(info.PixelWidth * info.PixelHeight * 4)]; }, callbacks.Enqueue);
            var request = new IndependentCompositionAnimationGroup(new[] {
                new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 12, TimeSpan.FromMilliseconds(60),
                    delay: TimeSpan.FromMilliseconds(20), iterationCount: 2, autoReverse: true, holdFinalValue: true),
                new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 0, 24, TimeSpan.FromMilliseconds(60),
                    delay: TimeSpan.FromMilliseconds(20), iterationCount: 2, autoReverse: true, holdFinalValue: true),
                new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .4, TimeSpan.FromMilliseconds(30)) }, new[] {
                new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 3),
                new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 6),
                new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .8) }, startsPaused: true);
            if (IndependentCompositionSelection.SelectExactTranslationGroup(feature, null, request.Animations).Route != IndependentCompositionRoute.Shared)
                throw new InvalidOperationException("DWM group timing wrongly advertised raster equivalence.");
            using var layer = feature.CreateLayer(new Rect(2.25, 3.5, 16, 16), _ => { });
            using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(request);
            Thread.Sleep(20);
            if (!group.IsPaused || !callbacks.IsEmpty) throw new InvalidOperationException("Initially paused DWM group advanced.");
            var completions = 0; group.Completed += (_, _) => completions++;
            group.Resume(); Thread.Sleep(95); group.Pause(); group.Resume();
            if (!SpinWait.SpinUntil(() => !callbacks.IsEmpty, 5000)) throw new InvalidOperationException("DWM completion was not posted.");
            while (callbacks.TryDequeue(out var callback)) callback();
            if (!group.IsCompleted || completions != 1 || paints != 1) throw new InvalidOperationException("DWM whole-group completion or immutable publication failed.");
            group.Pause(); group.Resume(); group.Dispose();
            if (!group.IsCanceled || layer.LastCallbackError is not null) throw new InvalidOperationException("DWM completed group cleanup failed.");
            feature.Dispose();
            if (!layer.IsDisposed || feature.AllocatedPixelBytes != 0) throw new InvalidOperationException("AOT native layer retained pixels.");
        }
        finally { DestroyWindow(window); }
    }
    private sealed class Host : IRenderSurfaceHost, IRenderSurface
    {
        public IRenderSurface Surface => this; public IPlatformView PlatformView => null!;
        public bool IsVisible { get; private set; } = true; public bool IsAvailable => IsVisible;
        public RenderSurfaceInfo Info { get; } = new(new Size(128, 96), 192, 144, 1.5, 1);
        public event EventHandler? StateChanged; public event EventHandler? Frame { add { } remove { } }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => null;
        public void SetFrame(Rect bounds) { } public void RequestFrame() { } public void CancelFrame() { }
        public void Dispose() { if (!IsVisible) return; IsVisible = false; StateChanged?.Invoke(this, EventArgs.Empty); }
    }
    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint extended, string className, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern int DestroyWindow(nint window);
}
