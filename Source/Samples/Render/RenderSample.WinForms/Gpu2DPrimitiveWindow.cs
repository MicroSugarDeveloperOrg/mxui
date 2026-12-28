using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using Forms = System.Windows.Forms;

namespace MicroSugar.Mxui.RenderSample.Winform;

internal static class Gpu2DPrimitiveWindow
{
    internal static void Run()
    {
        Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2);
        Forms.Application.EnableVisualStyles();
        using var form = new Forms.Form { Text = "Mxui GPU 2D only / click to change color / no Render3D", ClientSize = new(840, 600) };
        form.Controls.Add(new Gpu2DControl { Dock = Forms.DockStyle.Fill }); Forms.Application.Run(form);
    }
    // Low-level foundation example, not a replacement for the existing DrawingScene renderer.
    private sealed class Gpu2DControl : Forms.Control
    {
        private readonly Direct3D11Device _device = new();
        private readonly Direct2DTextureContext _context;
        private Direct3D11SwapChain? _presenter;
        private IGpuSurfaceLease? _surface;
        private Direct2DTextureContext.Target? _target;
        private bool _dirty = true, _alternate;
        public Gpu2DControl()
        { _context = new(_device); SetStyle(Forms.ControlStyles.UserPaint | Forms.ControlStyles.AllPaintingInWmPaint | Forms.ControlStyles.Opaque, true); }
        protected override void OnMouseClick(Forms.MouseEventArgs e) { base.OnMouseClick(e); _alternate = !_alternate; _dirty = true; Invalidate(); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); _dirty = true; Invalidate(); }
        protected override void OnPaintBackground(Forms.PaintEventArgs e) { }
        protected override void OnPaint(Forms.PaintEventArgs e)
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            if (_surface is null || _surface.Descriptor.PixelWidth != ClientSize.Width || _surface.Descriptor.PixelHeight != ClientSize.Height)
            {
                ReleaseTexture(); _surface = _device.CreateGpuSurface(ClientSize.Width, ClientSize.Height);
                if (!_surface.TryBeginWrite(out var setup)) return;
                using (setup) _target = _context.CreateTarget(setup!); _dirty = true;
            }
            if (_dirty && _surface.TryBeginWrite(out var writing))
            {
                using (writing)
                {
                    using (var drawing = _context.BeginDraw(_target!, writing!))
                    {
                        drawing.Clear(new(.06f, .07f, .1f, 1));
                        drawing.FillRectangle(new Rect(ClientSize.Width * .1, ClientSize.Height * .15, ClientSize.Width * .6, ClientSize.Height * .6),
                            _alternate ? new(.2f, .7f, .4f, 1) : new(.1f, .45f, 1, 1));
                        drawing.FillRectangle(new Rect(ClientSize.Width * .45, ClientSize.Height * .45, ClientSize.Width * .4, ClientSize.Height * .4), new(1, .6f, .1f, .85f));
                    }
                    writing!.Publish(); _dirty = false;
                }
            }
            _presenter ??= new(_device, Handle, ClientSize.Width, ClientSize.Height);
            _presenter.Resize(ClientSize.Width, ClientSize.Height); _presenter.TryPresent(_surface);
        }
        private void ReleaseTexture() { _target?.Dispose(); _target = null; _surface?.Dispose(); _surface = null; }
        protected override void OnHandleDestroyed(EventArgs e) { ReleaseTexture(); _presenter?.Dispose(); _presenter = null; base.OnHandleDestroyed(e); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { ReleaseTexture(); _presenter?.Dispose(); _presenter = null; _context.Dispose(); _device.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
