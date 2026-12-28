using System.Runtime.InteropServices;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

public sealed unsafe partial class Direct3D11SwapChain
{
    private sealed class CompositionTarget
    {
        [ThreadStatic] private static Dictionary<nint, CompositionTarget>? _windows;
        private readonly nint _window;
        private nint _device, _target, _root, _opacity;
        private double _opacityValue = double.NaN;
        private readonly List<Layer> _layers = new();
        private int _leases;
        private sealed class Layer(nint visual) { internal readonly nint Visual = visual; internal int Z; internal Rect Bounds, Clip; internal bool Positioned; }
        internal static CompositionTarget Acquire(nint dxgi, nint window)
        {
            var windows = _windows ??= new();
            if (!windows.TryGetValue(window, out var value)) { value = new(dxgi, window); windows.Add(window, value); }
            value._leases++; return value;
        }
        private CompositionTarget(nint dxgi, nint window)
        {
            _window = window;
            try
            {
                HR(DCompositionCreateDevice(dxgi, new("c37ea93a-e7aa-450d-b16f-9746cb0407f3"), out _device));
                nint target = 0, root = 0, opacity = 0;
                HR(((delegate* unmanaged[Stdcall]<nint, nint, int, nint*, int>)Table(_device)[6])(_device, window, 1, &target)); _target = target;
                HR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Table(_device)[7])(_device, &root)); _root = root;
                HR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Table(_device)[23])(_device, &opacity)); _opacity = opacity;
                SetObject(_root, 10, _opacity); SetObject(_target, 3, _root);
            }
            catch { ReleaseResources(); throw; }
        }
        internal nint Add(nint swapChain)
        {
            nint visual = 0; var added = false;
            try
            {
                HR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Table(_device)[7])(_device, &visual));
                SetObject(visual, 15, swapChain);
                var empty = new NativeClip(0, 0, 0, 0);
                HR(((delegate* unmanaged[Stdcall]<nint, NativeClip*, int>)Table(visual)[14])(visual, &empty));
                HR(((delegate* unmanaged[Stdcall]<nint, nint, int, nint, int>)Table(_root)[16])(_root, visual, 1, 0));
                added = true;
                _layers.Add(new(visual)); Commit(); return visual;
            }
            catch (Exception error)
            {
                var failed = visual; _layers.RemoveAll(l => l.Visual == failed);
                try { if (added) { SetObject(_root, 17, visual); Commit(); } }
                catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                finally { Release(ref visual); }
                throw;
            }
        }
        internal void SetOpacity(double value)
        {
            if (_opacityValue == value) return;
            HR(((delegate* unmanaged[Stdcall]<nint, float, int>)Table(_opacity)[4])(_opacity, (float)value));
            _opacityValue = value; Commit();
        }
        internal void Layout(nint visual, Rect bounds, Rect clip, int z)
        {
            if (!Valid(bounds) || !Valid(clip))
                throw new ArgumentOutOfRangeException(nameof(bounds));
            var layer = _layers.Single(l => l.Visual == visual);
            if (layer.Positioned && layer.Bounds.Equals(bounds) && layer.Clip.Equals(clip) && layer.Z == z) return;
            var reorder = !layer.Positioned || layer.Z != z;
            layer.Bounds = bounds; layer.Clip = clip; layer.Z = z; layer.Positioned = true;
            // MSVC places the animation/object overload before the scalar/rectangle
            // overload in these COM vtables, regardless of declaration order.
            HR(((delegate* unmanaged[Stdcall]<nint, float, int>)Table(visual)[4])(visual, (float)bounds.X));
            HR(((delegate* unmanaged[Stdcall]<nint, float, int>)Table(visual)[6])(visual, (float)bounds.Y));
            var local = new NativeClip((float)(clip.X - bounds.X), (float)(clip.Y - bounds.Y), (float)(clip.Right - bounds.X), (float)(clip.Bottom - bounds.Y));
            HR(((delegate* unmanaged[Stdcall]<nint, NativeClip*, int>)Table(visual)[14])(visual, &local));
            if (reorder)
            {
                HR(((delegate* unmanaged[Stdcall]<nint, int>)Table(_root)[18])(_root));
                foreach (var item in _layers.OrderBy(l => l.Z))
                    HR(((delegate* unmanaged[Stdcall]<nint, nint, int, nint, int>)Table(_root)[16])(_root, item.Visual, 1, 0));
            }
            Commit();
        }
        internal void Remove(nint visual)
        {
            try
            {
                if (visual != 0 && _layers.RemoveAll(l => l.Visual == visual) != 0)
                { SetObject(_root, 17, visual); Commit(); }
            }
            finally
            {
                if (--_leases == 0) { _windows?.Remove(_window); ReleaseResources(); }
            }
        }
        private void Commit() => HR(((delegate* unmanaged[Stdcall]<nint, int>)Table(_device)[3])(_device));
        private static bool Valid(Rect r) => WindowTitleBarLayout.Finite(r.X) && WindowTitleBarLayout.Finite(r.Y) &&
            WindowTitleBarLayout.Finite(r.Right) && WindowTitleBarLayout.Finite(r.Bottom) && r.Width >= 0 && r.Height >= 0;
        private void ReleaseResources()
        {
            try { if (_target != 0) { SetObject(_target, 3, 0); Commit(); } }
            finally { Release(ref _root); Release(ref _opacity); Release(ref _target); Release(ref _device); }
        }
        [StructLayout(LayoutKind.Sequential)] private struct NativeClip(float left, float top, float right, float bottom)
        { internal float Left = left, Top = top, Right = right, Bottom = bottom; }
    }
}
