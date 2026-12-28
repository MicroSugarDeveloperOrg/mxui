using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Content;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Windows.Graphics;

namespace MicroSugar.Mxui.WinUI;

/// <summary>Copies the XAML composition subtree on the GPU into a visual-only
/// ContentIsland. The source HWND retains focus, IME and pointer routing, while
/// its native region can change without clipping the presented GPU subtree.</summary>
internal sealed class WinUiGpuWindowPresentation : IDisposable
{
    private readonly FrameworkElement _root;
    private readonly PlatformInput.WindowsIndependentInputRegion _input;
    private CompositionVisualSurface? _surface;
    private CompositionSurfaceBrush? _brush;
    private SpriteVisual? _sprite;
    private ContentIsland? _island;
    private DesktopChildSiteBridge? _site;
    private ContainerVisual? _sourceParent;
    private float _originalOpacity;
    private WindowInputRegion? _region;
    private WindowShape? _shape;
    private bool _whole, _disposed;

    internal WinUiGpuWindowPresentation(nint window, FrameworkElement root)
    {
        _root = root;
        _input = new(window);
        _root.Loaded += Loaded;
        _root.SizeChanged += SizeChanged;
        _input.GeometryChanged += Resize;
        try { if (root.IsLoaded) Attach(); }
        catch { Dispose(); throw; }
    }

    internal bool HasRoot(FrameworkElement root) => ReferenceEquals(root, _root);
    internal void Configure(WindowInputRegion? region, bool whole, WindowShape? shape)
    {
        _region = region; _whole = whole; _shape = shape;
        if (_site is not null) _input.Configure(region, whole, shape);
    }
    private void Loaded(object sender, RoutedEventArgs args) => Attach();
    private void SizeChanged(object sender, SizeChangedEventArgs args) { Attach(); Resize(); }
    private void Attach()
    {
        if (_disposed || _site is not null) return;
        var source = ElementCompositionPreview.GetElementVisual(_root);
        // Capture the root below its XAML window ancestor. Hiding that ancestor
        // suppresses the duplicate source HWND, without hiding the captured root.
        var parent = source.Parent ?? throw new NotSupportedException("The WinUI composition root has no window ancestor.");
        var compositor = source.Compositor; // borrowed; XAML owns it
        try
        {
            _surface = compositor.CreateVisualSurface();
            _surface.SourceVisual = source;
            _brush = compositor.CreateSurfaceBrush(_surface);
            _brush.Stretch = CompositionStretch.Fill;
            _sprite = compositor.CreateSpriteVisual();
            _sprite.Brush = _brush;
            _sprite.RelativeSizeAdjustment = Vector2.One;
            _island = ContentIsland.Create(_sprite);
            _site = DesktopChildSiteBridge.Create(compositor, Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_input.PresentationWindow));
            _site.ResizePolicy = ContentSizePolicy.ResizeContentToParentWindow;
            _site.Connect(_island);
            _site.Disable(); // this site never owns focus or receives touch/pen
            Resize();
            _site.Show();
            _sourceParent = parent; _originalOpacity = parent.Opacity;
            parent.Opacity = 0;
            _input.Configure(_region, _whole, _shape);
        }
        catch { Dispose(); throw; } // no bitmap/software fallback
    }
    private void Resize()
    {
        if (_disposed || _site is null || _surface is null) return;
        var scale = _root.XamlRoot?.RasterizationScale ?? 1;
        _surface.SourceSize = new((float)_root.ActualWidth, (float)_root.ActualHeight);
        _site.OverrideScale = (float)scale;
        _site.MoveAndResize(new RectInt32(0, 0,
            Math.Max(1, (int)Math.Ceiling(_root.ActualWidth * scale)),
            Math.Max(1, (int)Math.Ceiling(_root.ActualHeight * scale))));
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Exception? failure = null;
        void Release(Action step)
        {
            try { step(); }
            catch (ObjectDisposedException) { } // XAML can retire its subtree before Window.Closed.
            catch (COMException error) when (error.HResult == unchecked((int)0x80000013)) { } // RO_E_CLOSED
            catch (Exception error) { failure ??= error; }
        }
        Release(() => { _root.Loaded -= Loaded; _root.SizeChanged -= SizeChanged; });
        Release(() => { if (_sourceParent is { Opacity: 0 } parent) parent.Opacity = _originalOpacity; });
        _sourceParent = null;
        _input.GeometryChanged -= Resize;
        // Detach the site before releasing its visuals or destroying its HWND.
        Release(() => _site?.Dispose()); _site = null;
        Release(() => _island?.Dispose()); _island = null;
        Release(() => _sprite?.Dispose()); _sprite = null;
        Release(() => _brush?.Dispose()); _brush = null;
        Release(() => _surface?.Dispose()); _surface = null;
        Release(_input.Dispose);
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
