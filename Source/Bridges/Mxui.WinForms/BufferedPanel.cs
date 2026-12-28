using System.Windows.Forms;

using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// 开了双缓冲、并在尺寸变化时自动重绘的 <see cref="Panel"/>。
/// 同时承载鼠标事件到 Core 的上报（见 <see cref="Owner"/>）。
/// </summary>
internal sealed class BufferedPanel : Panel
{
    /// <summary>对应的虚拟视图，鼠标事件到达时向它上报。</summary>
    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public IPointerTarget? Owner
    {
        get => _owner;
        set
        {
            if (ReferenceEquals(_owner, value)) return;
            _native?.Dispose(); _native = null; _owner = value;
            if (value is not null) _native = new(this, ReportNative);
        }
    }
    private IPointerTarget? _owner;
    private WinFormsPointerInput? _native;
    private void ReportNative(PointerEventArgs args)
    {
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        switch (args.Phase)
        {
            case PointerPhase.Pressed: Owner?.OnPointerPressed(args); break;
            case PointerPhase.Moved: Owner?.OnPointerMoved(args); break;
            case PointerPhase.Released: Owner?.OnPointerReleased(args); break;
            case PointerPhase.Entered: Owner?.OnPointerEntered(args); break;
            case PointerPhase.Exited: Owner?.OnPointerExited(args); break;
            case PointerPhase.WheelChanged: Owner?.OnPointerWheelChanged(args); break;
            case PointerPhase.Cancelled: Owner?.OnPointerCancelled(args); break;
        }
    }

    public BufferedPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var args = MakeArgs(e, PointerPhase.Pressed);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerPressed(args);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var args = MakeArgs(e, PointerPhase.Released);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerReleased(args);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var args = MakeArgs(e, PointerPhase.Moved);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerMoved(args);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        var enterArgs = new PointerEventArgs(PointerPhase.Entered, PointerDeviceType.Mouse);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(enterArgs);
        Owner?.OnPointerEntered(enterArgs);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        var exitArgs = new PointerEventArgs(PointerPhase.Exited, PointerDeviceType.Mouse);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(exitArgs);
        Owner?.OnPointerExited(exitArgs);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        var args = MakeArgs(e, PointerPhase.WheelChanged);
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        Owner?.OnPointerWheelChanged(args);
    }

    /// <summary>把 <see cref="MouseEventArgs"/> 转成 <see cref="PointerEventArgs"/>。坐标转 DIP。</summary>
    PointerEventArgs MakeArgs(MouseEventArgs e, PointerPhase phase)
    {
        var scale = Dpi.Scale(this);
        return new PointerEventArgs(phase, PointerDeviceType.Mouse)
        {
            Button = phase is PointerPhase.Moved or PointerPhase.WheelChanged ? MouseButton.None : MapButton(e.Button),
            Modifiers = MapModifiers(),
            X = e.X / scale,
            Y = e.Y / scale,
            DeltaX = phase == PointerPhase.WheelChanged ? e.Delta : null,
            DeltaY = phase == PointerPhase.WheelChanged ? e.Delta : null,
        };
    }

    static MouseButton MapButton(MouseButtons button) => button switch
    {
        MouseButtons.Left => MouseButton.Left,
        MouseButtons.Right => MouseButton.Right,
        MouseButtons.Middle => MouseButton.Middle,
        MouseButtons.XButton1 => MouseButton.X1,
        MouseButtons.XButton2 => MouseButton.X2,
        _ => MouseButton.None,
    };

    static ModifierKeys MapModifiers()
    {
        var keys = Control.ModifierKeys;
        var mods = MicroSugar.Mxui.Input.ModifierKeys.None;
        if ((keys & System.Windows.Forms.Keys.Control) != 0) mods |= MicroSugar.Mxui.Input.ModifierKeys.Ctrl;
        if ((keys & System.Windows.Forms.Keys.Shift) != 0) mods |= MicroSugar.Mxui.Input.ModifierKeys.Shift;
        if ((keys & System.Windows.Forms.Keys.Alt) != 0) mods |= MicroSugar.Mxui.Input.ModifierKeys.Alt;
        return mods;
    }
}
