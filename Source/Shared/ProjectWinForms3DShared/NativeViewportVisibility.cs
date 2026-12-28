using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms.Rendering.ThreeD;

// Parent VisibleChanged is not guaranteed to reach a nested control's override.
// Track the actual ancestry, including minimization, without a polling timer.
internal sealed class NativeViewportVisibility(Control view, Action changed) : IDisposable
{
    private readonly List<Control> _ancestors = new();
    private bool _disposed;
    internal bool IsVisible => view.Visible && view.FindForm()?.WindowState != FormWindowState.Minimized;
    internal void Start() { view.ParentChanged += ParentChanged; Rebind(); }
    private void ParentChanged(object? sender, EventArgs e) { Rebind(); changed(); }
    private void Changed(object? sender, EventArgs e) => changed();
    private void Rebind()
    {
        Unbind();
        for (var parent = view.Parent; parent is not null; parent = parent.Parent)
        {
            _ancestors.Add(parent);
            parent.ParentChanged += ParentChanged;
            parent.VisibleChanged += Changed;
            if (parent is Form) parent.Resize += Changed;
        }
    }
    private void Unbind()
    {
        foreach (var parent in _ancestors)
        {
            parent.ParentChanged -= ParentChanged;
            parent.VisibleChanged -= Changed;
            if (parent is Form) parent.Resize -= Changed;
        }
        _ancestors.Clear();
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; view.ParentChanged -= ParentChanged; Unbind();
    }
}
