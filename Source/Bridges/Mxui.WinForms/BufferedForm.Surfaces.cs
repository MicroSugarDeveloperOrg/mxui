using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MicroSugar.Mxui.WinForms;

internal sealed partial class BufferedForm
{
    private sealed class AlphaSurface(bool gpu) { internal readonly bool Gpu = gpu; internal Bitmap? Bitmap; }
    private readonly Dictionary<Control, AlphaSurface> _alphaSurfaces = new();
    private Bitmap? _softwareComposite;
    private bool _composingSoftware;
    void IWinFormsWindowAlphaHost.RegisterSurface(Control surface, bool gpu)
    {
        if (_alphaSurfaces.ContainsKey(surface)) return;
        if (_perPixelAlpha && _alphaSurfaces.Values.Any(s => s.Gpu != gpu))
            throw new NotSupportedException("A transparent window cannot mix software and GPU surface modes.");
        var previous = UsesGpuComposition;
        _alphaSurfaces.Add(surface, new(gpu)); surface.Disposed += SurfaceDisposed;
        if (previous != UsesGpuComposition) SwitchSurfaceMode();
    }
    void IWinFormsWindowAlphaHost.UnregisterSurface(Control surface) => RemoveSurface(surface);
    private void SurfaceDisposed(object? sender, EventArgs args) { if (sender is Control control) RemoveSurface(control); }
    private void RemoveSurface(Control surface)
    {
        var previous = UsesGpuComposition;
        if (!_alphaSurfaces.Remove(surface, out var state)) return;
        surface.Disposed -= SurfaceDisposed; state.Bitmap?.Dispose();
        if (previous != UsesGpuComposition) SwitchSurfaceMode();
        ComposeSoftware();
    }
    private void SwitchSurfaceMode()
    {
        if (UsesGpuComposition) { Opacity = 1; AllowTransparency = false; _softwareComposite?.Dispose(); _softwareComposite = null; }
        if (IsHandleCreated && !Disposing && !IsDisposed) RecreateHandle();
    }
    WindowSurfacePlacement IWinFormsWindowAlphaHost.GetSurfacePlacement(Control surface) => WindowSurfacePlacement.Get(this, surface);
    void IWinFormsWindowAlphaHost.RefreshSurface(Control surface) => ComposeSoftware();
    private void StoreAlpha(Bitmap bitmap, Control surface)
    {
        if (!_alphaSurfaces.TryGetValue(surface, out var state))
        { ((IWinFormsWindowAlphaHost)this).RegisterSurface(surface, false); state = _alphaSurfaces[surface]; }
        var copy = bitmap.Clone(new Rectangle(System.Drawing.Point.Empty, bitmap.Size), PixelFormat.Format32bppPArgb);
        var old = state.Bitmap; state.Bitmap = copy; old?.Dispose(); ComposeSoftware();
    }
    private void ComposeSoftware()
    {
        if (_composingSoftware) return;
        _composingSoftware = true;
        try { ComposeSoftwareCore(); } finally { _composingSoftware = false; }
    }
    private void ComposeSoftwareCore()
    {
        if (!_perPixelAlpha || UsesGpuComposition || !_alphaPresented || !IsHandleCreated || Disposing || IsDisposed || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        if (_softwareComposite?.Size != ClientSize)
        { _softwareComposite?.Dispose(); _softwareComposite = new(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppPArgb); }
        using (var graphics = Graphics.FromImage(_softwareComposite))
        {
            graphics.Clear(System.Drawing.Color.Transparent); graphics.CompositingMode = CompositingMode.SourceOver;
            var layers = _alphaSurfaces.Where(s => s.Value.Bitmap is not null && !s.Key.IsDisposed && s.Key.FindForm() == this)
                .Select(s => (State: s.Value, Placement: WindowSurfacePlacement.Get(this, s.Key))).OrderBy(s => s.Placement.ZOrder);
            foreach (var layer in layers)
            {
                var placement = layer.Placement;
                if (placement.Clip.IsEmpty) continue;
                var saved = graphics.Save();
                try { graphics.SetClip(placement.Clip); graphics.DrawImageUnscaled(layer.State.Bitmap!, placement.Bounds.Location); }
                finally { graphics.Restore(saved); }
            }
            // These are framework-owned native chrome controls, not arbitrary user HWNDs.
            // Only the explicitly software route renders them into the layered bitmap.
            IEnumerable<Control> Captions(Control parent)
            {
                foreach (Control child in parent.Controls)
                { if (child is IWindowCaptionControl) yield return child; else foreach (var item in Captions(child)) yield return item; }
            }
            foreach (var caption in Captions(this))
            {
                var p = WindowSurfacePlacement.Get(this, caption);
                if (p.Clip.IsEmpty || p.Bounds.Width <= 0 || p.Bounds.Height <= 0) continue;
                using var image = new Bitmap(p.Bounds.Width, p.Bounds.Height, PixelFormat.Format32bppPArgb);
                caption.DrawToBitmap(image, new Rectangle(System.Drawing.Point.Empty, image.Size));
                var saved = graphics.Save();
                try { graphics.SetClip(p.Clip); graphics.DrawImageUnscaled(image, p.Bounds.Location); }
                finally { graphics.Restore(saved); }
            }
        }
        var target = Handle;
        if (UsesIndependentSoftwareInput) { ApplyInputTransparent(); target = _independentInput!.PresentationWindow; }
        LayeredWindowPresentation.Present(target, _softwareComposite, (byte)Math.Round(_alphaOpacity * 255));
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var pair in _alphaSurfaces) { pair.Key.Disposed -= SurfaceDisposed; pair.Value.Bitmap?.Dispose(); }
            _alphaSurfaces.Clear(); _softwareComposite?.Dispose(); _softwareComposite = null;
        }
        base.Dispose(disposing);
    }
}
