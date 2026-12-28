using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>A second, transparent XComponent directly above the drawing surface and below hosted native views.
/// It takes no input. The system creates its window some time after the node is mounted.</summary>
internal sealed unsafe class OhosCompositionLayer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Callbacks
    {
        public delegate* unmanaged[Cdecl]<nint, nint, void> Created, Changed, Destroyed, Touched;
    }

    private static readonly ConcurrentDictionary<nint, OhosCompositionLayer> Layers = new();
    private static readonly Callbacks* Native = CreateCallbacks();
    private static int _nextId;
    private readonly OhosArkUINode _root;
    private readonly OhosArkUINode _node = new(OhosArkUINodeType.XComponent);
    private readonly Action _changed;
    private nint _component;

    /// <summary>Zero until the system has created the window, and after it took it away.</summary>
    internal nint Window { get; private set; }

    internal OhosCompositionLayer(OhosArkUINode root, Action changed)
    {
        _root = root;
        _changed = changed;
        _node.ConfigureXComponent($"mxui_ic_{Interlocked.Increment(ref _nextId)}");
        _node.SetBackgroundColor(Media.Color.FromArgb(0, 0, 0, 0));
        _node.SetDecorative();
        if (_node.NativeHandle != 0)
        {
            try
            {
                _component = Abi.OH_NativeXComponent_GetNativeXComponent(_node.NativeHandle);
                if (_component != 0)
                {
                    Layers[_component] = this;
                    _ = Abi.OH_NativeXComponent_RegisterCallback(_component, (nint)Native);
                }
            }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { }
        }
        root.InsertChild(_node, 1);
        root.FrameChanged += Follow;
        Follow();
    }

    // The registration keeps the pointer.
    private static Callbacks* CreateCallbacks()
    {
        var callbacks = (Callbacks*)NativeMemory.Alloc((nuint)sizeof(Callbacks));
        *callbacks = new() { Created = &OnCreated, Changed = &OnChanged, Destroyed = &OnDestroyed, Touched = &OnTouched };
        return callbacks;
    }

    private void Follow() => _node.SetFrame(new Rect(0, 0, _root.LastLogicalFrame.Width, _root.LastLogicalFrame.Height),
        0, 0, _root.WidthPx, _root.HeightPx);

    internal void SetWindow(nint window)
    {
        if (Window == window) return;
        Window = window;
        _changed();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnCreated(nint component, nint window)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try { if (Layers.TryGetValue(component, out var layer)) layer.SetWindow(window); }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnChanged(nint component, nint window)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try { if (Layers.TryGetValue(component, out var layer)) layer.SetWindow(window); }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDestroyed(nint component, nint window)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try { if (Layers.TryGetValue(component, out var layer)) layer.SetWindow(0); }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnTouched(nint component, nint window) { }

    public void Dispose()
    {
        if (_component != 0) Layers.TryRemove(_component, out _);
        _component = 0;
        Window = 0;
        _root.FrameChanged -= Follow;
        _node.Dispose();
    }

    /// <summary>The presentation thread owns this lease. The window outlives the node until it is returned.</summary>
    internal sealed class Lease(nint window) : IEglCompositionWindow, IEglLibraryCompositionWindow
    {
        private readonly OhosNativeWindowRef _window = new(window);
        // Selects the unversioned EGL library names and the shared default display.
        public bool IsAndroid => true;
        public string GlesLibrary => "libGLESv3.so";
        public nint OpenDisplay() => 0;
        public nint CreateWindow(int nativeVisualId, RenderSurfaceInfo info)
        {
            OhosWindowBuffer.ConfigureTranslucent(_window.Handle, info.PixelWidth, info.PixelHeight);
            return _window.Handle;
        }
        // The host replaces the whole presenter when the size changes.
        public void Resize(RenderSurfaceInfo info) { }
        public void Dispose() => _window.Dispose();
    }
}
