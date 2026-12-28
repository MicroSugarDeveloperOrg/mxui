// Native event/capture doubles for the exact production XAML lease; no desktop
// injection, hardware claim or replacement for the real WinUI SDK build.
namespace Windows.System
{
    [global::System.Flags] public enum VirtualKeyModifiers { None = 0, Control = 1, Menu = 2, Shift = 4, Windows = 8 }
}
namespace Microsoft.UI.Input
{
    public enum PointerDeviceType { Touch, Pen, Mouse, Touchpad }
    public enum PointerUpdateKind
    {
        Other,
        LeftButtonPressed, LeftButtonReleased,
        RightButtonPressed, RightButtonReleased,
        MiddleButtonPressed, MiddleButtonReleased,
        XButton1Pressed, XButton1Released,
        XButton2Pressed, XButton2Released,
    }
    public sealed class PointerPointProperties
    {
        public bool IsLeftButtonPressed, IsRightButtonPressed, IsMiddleButtonPressed, IsXButton1Pressed, IsXButton2Pressed;
        public bool IsBarrelButtonPressed, IsEraser, IsHorizontalMouseWheel;
        public float Pressure, XTilt, YTilt, Twist;
        public int MouseWheelDelta;
        public PointerUpdateKind PointerUpdateKind;
        public (double Width, double Height) ContactRect;
    }
    public sealed class PointerPoint
    {
        public bool IsInContact = true;
        public ulong Timestamp;
        public (double X, double Y) Position;
        public PointerPointProperties Properties { get; } = new();
    }
}
namespace Microsoft.UI.Xaml.Input
{
    public sealed class Pointer
    {
        public uint PointerId;
        public Microsoft.UI.Input.PointerDeviceType PointerDeviceType;
    }
    public sealed class PointerRoutedEventArgs : EventArgs
    {
        public Pointer Pointer { get; } = new();
        public Microsoft.UI.Input.PointerPoint Point { get; } = new();
        public Windows.System.VirtualKeyModifiers KeyModifiers;
        public bool Handled;
        public Microsoft.UI.Input.PointerPoint GetCurrentPoint(Microsoft.UI.Xaml.FrameworkElement root) => Point;
    }
    public static class FocusManager
    {
        public static Microsoft.UI.Xaml.DependencyObject? Focused;
        public static object? GetFocusedElement(object root) => Focused;
    }
}
namespace Microsoft.UI.Xaml
{
    public class DependencyObject { public DependencyObject? Parent; }
    public sealed class DependencyProperty { }
    public enum Visibility { Visible, Collapsed }
    public class UIElement : DependencyObject
    {
        public static readonly DependencyProperty IsHitTestVisibleProperty = new(), VisibilityProperty = new();
    }
    public sealed class XamlRoot { public UIElement? Content; }
    public sealed class RoutedEventArgs : EventArgs { }
    public sealed class PointerTestDispatcher
    {
        private readonly Queue<Action> _work = new();
        public bool TryEnqueue(Action action) { _work.Enqueue(action); return true; }
        public void Drain() { while (_work.TryDequeue(out var action)) action(); }
    }
    public class FrameworkElement : UIElement
    {
        public event Action<object, Input.PointerRoutedEventArgs>? PointerPressed, PointerMoved, PointerReleased,
            PointerEntered, PointerExited, PointerWheelChanged, PointerCanceled, PointerCaptureLost;
        public event Action<object, RoutedEventArgs>? Loaded, Unloaded, LostFocus;
        private bool _hit = true;
        private Visibility _visibility;
        private readonly Dictionary<DependencyProperty, Action<DependencyObject, DependencyProperty>> _changed = new();
        public bool IsHitTestVisible { get => _hit; set { _hit = value; if (_changed.TryGetValue(IsHitTestVisibleProperty, out var c)) c(this, IsHitTestVisibleProperty); } }
        public Visibility Visibility { get => _visibility; set { _visibility = value; if (_changed.TryGetValue(VisibilityProperty, out var c)) c(this, VisibilityProperty); } }
        public XamlRoot? XamlRoot { get; set; } = new();
        public PointerTestDispatcher DispatcherQueue { get; } = new();
        public HashSet<uint> Captured { get; } = new();
        public long RegisterPropertyChangedCallback(DependencyProperty property, Action<DependencyObject, DependencyProperty> callback)
        { _changed.Add(property, callback); return 1; }
        public void UnregisterPropertyChangedCallback(DependencyProperty property, long token) => _changed.Remove(property);
        public bool CapturePointer(Input.Pointer pointer) => Captured.Add(pointer.PointerId);
        public void ReleasePointerCapture(Input.Pointer pointer)
        {
            if (Captured.Remove(pointer.PointerId)) PointerCaptureLost?.Invoke(this, new() { Pointer = { PointerId = pointer.PointerId, PointerDeviceType = pointer.PointerDeviceType } });
        }
        public void Send(MicroSugar.Mxui.Input.PointerPhase phase, Input.PointerRoutedEventArgs args)
        {
            var action = phase switch
            {
                MicroSugar.Mxui.Input.PointerPhase.Pressed => PointerPressed,
                MicroSugar.Mxui.Input.PointerPhase.Moved => PointerMoved,
                MicroSugar.Mxui.Input.PointerPhase.Released => PointerReleased,
                MicroSugar.Mxui.Input.PointerPhase.Entered => PointerEntered,
                MicroSugar.Mxui.Input.PointerPhase.Exited => PointerExited,
                MicroSugar.Mxui.Input.PointerPhase.WheelChanged => PointerWheelChanged,
                _ => PointerCanceled
            };
            action?.Invoke(this, args);
        }
        public void Unload() => Unloaded?.Invoke(this, new());
        public void Load() => Loaded?.Invoke(this, new());
        public void LoseFocus() => LostFocus?.Invoke(this, new());
    }
}
namespace Microsoft.UI.Xaml.Media
{
    public static class VisualTreeHelper
    { public static Microsoft.UI.Xaml.DependencyObject? GetParent(Microsoft.UI.Xaml.DependencyObject node) => node.Parent; }
}
