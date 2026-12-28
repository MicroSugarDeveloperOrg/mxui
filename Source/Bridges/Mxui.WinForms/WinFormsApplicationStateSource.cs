using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

/// <summary>WM_ACTIVATEAPP 是应用级激活；Form.Activated/LostFocus 仅描述单窗口。</summary>
internal sealed class WinFormsApplicationStateSource : ApplicationStateSourceBase
{
    Form? _form;
    Hook? _hook;
    long _version;
    public override ApplicationStateCapabilities Capabilities => ApplicationStateCapabilities.Activity;
    protected override void StartCore(long version) { _version = version; BindHandle(); }
    internal void Attach(Form form)
    {
        Detach(); _form = form;
        form.HandleCreated += HandleCreated;
        form.HandleDestroyed += HandleDestroyed;
        BindHandle();
    }
    internal void Detach()
    {
        var form = _form; _form = null;
        if (form is not null) { form.HandleCreated -= HandleCreated; form.HandleDestroyed -= HandleDestroyed; }
        ReleaseHandle();
    }
    void HandleCreated(object? sender, EventArgs args) => BindHandle();
    void HandleDestroyed(object? sender, EventArgs args) => ReleaseHandle();
    void BindHandle()
    {
        if (!IsCurrent(_version) || _hook is not null || _form?.IsHandleCreated != true) return;
        var version = _version;
        _hook = new Hook(active => Publish(version, new(activity: active ? ApplicationActivity.Active : ApplicationActivity.Inactive)));
        _hook.AssignHandle(_form.Handle);
        var foreground = GetForegroundWindow();
        GetWindowThreadProcessId(foreground, out var process);
        Publish(version, new(activity: foreground != 0 && process == Environment.ProcessId ? ApplicationActivity.Active : ApplicationActivity.Inactive));
    }
    void ReleaseHandle() { var hook = _hook; _hook = null; hook?.ReleaseHandle(); }
    protected override void StopCore() => Detach();
    sealed class Hook(Action<bool> changed) : NativeWindow
    {
        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg == 0x001C) changed(message.WParam != 0);
        }
    }
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint processId);
}
