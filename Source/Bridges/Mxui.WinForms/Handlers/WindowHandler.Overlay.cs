using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

public partial class WindowHandler
{
    public IDisposable ShowOverlay(IView content, Rect clientBounds)
    {
        var owner = PlatformView?.View ?? throw new InvalidOperationException("The owner has no native window.");
        if (content is not IVirtualView { Handler.PlatformView.View: Control native }) throw new InvalidOperationException("The overlay content has no native presenter.");
        var origin = owner.PointToScreen(new System.Drawing.Point(Dpi.ToDevice(owner, clientBounds.X), Dpi.ToDevice(owner, clientBounds.Y)));
        var overlay = new OverlayForm { Location = origin,
            ClientSize = new System.Drawing.Size(Dpi.ToDevice(owner, clientBounds.Width), Dpi.ToDevice(owner, clientBounds.Height)) };
        try
        {
            overlay.Controls.Add(native);
            content.Measure(clientBounds.Width, clientBounds.Height); content.Arrange(new Rect(0, 0, clientBounds.Width, clientBounds.Height));
            native.Dock = DockStyle.Fill;
            overlay.Owner = owner; overlay.Show();
            // Form.TopMost during handle creation can activate even a ShowWithoutActivation form.
            // Raise only after creation, with an explicit SWP_NOACTIVATE and no owner reordering.
            if (!SetWindowPos(overlay.Handle, new nint(-1), 0, 0, 0, 0, 0x213))
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            content.OnLoaded();
            return new OverlayLease(overlay, native, content);
        }
        catch { overlay.Controls.Remove(native); overlay.Dispose(); throw; }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);

    private sealed class OverlayForm : Form
    {
        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; Enabled = false;
            SetStyle(ControlStyles.Selectable, false);
        }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var value=base.CreateParams; value.ExStyle |= 0x08000000 | 0x20 | 0x80; return value; }
        }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x21) { message.Result = 3; return; } // MA_NOACTIVATE
            if (message.Msg == 0x84) { message.Result = -1; return; }
            base.WndProc(ref message);
        }
    }
    private sealed class OverlayLease(OverlayForm form, Control native, IView content) : IDisposable
    {
        private OverlayForm? _form = form;
        public void Dispose()
        {
            var value = _form; _form = null;
            if (value is null) return;
            content.OnUnloaded(); value.Controls.Remove(native); native.Dock = DockStyle.None;
            value.Close(); value.Dispose();
        }
    }
}



