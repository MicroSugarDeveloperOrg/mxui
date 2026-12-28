using System.Drawing;
using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

// Own the preview for exactly the OLE loop. The shell drag-image overload can leave
// its image window alive after an in-process drop rebuilds the target hierarchy.
internal sealed class WinFormsDragPreview : Form
{
    private readonly Bitmap _image;
    internal WinFormsDragPreview(SystemDragPreview preview, double scale)
    {
        _image = WindowsDragPreview.Create(preview, scale);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        ClientSize = _image.Size; TopMost = true; Opacity = .9;
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var value = base.CreateParams; value.ExStyle |= 0x08000000 | 0x20 | 0x80; return value; }
    }
    internal void FollowPointer()
    {
        if (IsDisposed) return;
        var point = Cursor.Position; Location = new System.Drawing.Point(point.X + 14, point.Y + 18);
    }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x84) { message.Result = -1; return; } // HTTRANSPARENT: never intercept a drop.
        base.WndProc(ref message);
    }
    protected override void OnPaint(PaintEventArgs args) => args.Graphics.DrawImageUnscaled(_image, 0, 0);
    protected override void Dispose(bool disposing)
    {
        if (disposing) _image.Dispose();
        base.Dispose(disposing);
    }
}
