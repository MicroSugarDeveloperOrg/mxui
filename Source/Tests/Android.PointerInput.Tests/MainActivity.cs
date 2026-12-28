using Android.App;
using Android.OS;
using Android.Util;
using Android.Views;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Android;
using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using AView = Android.Views.View;

[Activity(Name = "com.microsugar.mxui.pointerinputprobe.MainActivity", MainLauncher = true, Exported = true)]
public sealed class MainActivity : MxuiActivity
{
    private const string Tag = "MxuiPointerInput";
    private readonly record struct Contact(int Id, float X, float Y, float Pressure = .5f,
        float Size = .4f, MotionEventToolType Tool = MotionEventToolType.Finger);

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _ = ApplicationBuilder.UseMxuiApp(static () => new TestApplication()).UseAndroid().Build();
        using var host = new AndroidRenderSurfaceHost(this, enableDrawing: true);
        var container = (ViewGroup)host.PlatformView.View!;
        SetContentView(container);
        var surface = container.GetChildAt(0)!;
        var feature = host.GetFeature<IRenderSurfaceDirectInputFeature>()
            ?? throw new InvalidOperationException("Missing scene input feature.");
        var target = new RecordingTarget();
        using var binding = feature.BindInput(target, static _ => { }, static _ => { });
        var density = surface.Resources!.DisplayMetrics!.Density;
        var passes = 0;
        var failures = 0;

        Run(nameof(PointerSequence), PointerSequence);
        Run(nameof(CancelAllContacts), CancelAllContacts);
        Run(nameof(BindingReleaseCancelsAllContacts), BindingReleaseCancelsAllContacts);
        Run(nameof(SingleFinger), SingleFinger);
        Run(nameof(PointerDeviceSources), PointerDeviceSources);
        Run(nameof(PenAndMouse), PenAndMouse);
        Run(nameof(Wheel), Wheel);
        Log.Info(Tag, $"MXUI_POINTER_RESULT pass={passes} fail={failures}");
        FinishAndRemoveTask();

        void Run(string name, Action test)
        {
            feature.ReleasePointer();
            target.Events.Clear();
            try
            {
                test();
                passes++;
                Log.Info(Tag, $"PASS {name}");
            }
            catch (Exception error)
            {
                failures++;
                Log.Error(Tag, $"FAIL {name}: {error.Message}. Observed: {string.Join("; ", target.Events.Select(Describe))}");
            }
        }

        void PointerSequence()
        {
            var first = new Contact(7, 18, 36);
            var second = new Contact(15, 72, 90, .75f, .25f);
            Send(surface, MotionEventActions.Down, 0, first);
            Send(surface, MotionEventActions.PointerDown, 1, first, second);
            // Android may rearrange indexes while a pointer keeps its identity.
            Send(surface, MotionEventActions.Move, 0, second with { X = 81 }, first with { Y = 45 });
            Send(surface, MotionEventActions.PointerUp, 1, first, second with { X = 99 });
            Send(surface, MotionEventActions.Up, 0, first with { X = 27 });
            Check([(PointerPhase.Pressed, 7), (PointerPhase.Pressed, 15),
                (PointerPhase.Moved, 15), (PointerPhase.Moved, 7),
                (PointerPhase.Released, 15), (PointerPhase.Released, 7)]);
            CheckValue(72 / density, target.Events[1].X);
            CheckValue(90 / density, target.Events[1].Y);
            CheckValue(.75, target.Events[1].Pressure);
            CheckValue(.25 * surface.Resources!.DisplayMetrics!.Xdpi / 80, target.Events[1].ContactWidth);
            CheckValue(81 / density, target.Events[2].X);
            CheckValue(45 / density, target.Events[3].Y);
            CheckValue(99 / density, target.Events[4].X);
            CheckValue(27 / density, target.Events[5].X);
        }

        void CancelAllContacts()
        {
            var first = new Contact(3, 24, 42);
            var second = new Contact(11, 95, 163);
            Send(surface, MotionEventActions.Down, 0, first);
            Send(surface, MotionEventActions.PointerDown, 1, first, second);
            Send(surface, MotionEventActions.Cancel, 0, second with { Y = 175 }, first with { X = 33 });
            CheckCancelled(3, 11);
            CheckValue(33 / density, target.Events.Single(e => e.Phase == PointerPhase.Cancelled && e.PointerId == 3).X);
            CheckValue(175 / density, target.Events.Single(e => e.Phase == PointerPhase.Cancelled && e.PointerId == 11).Y);
        }

        void BindingReleaseCancelsAllContacts()
        {
            var first = new Contact(2, 18, 30);
            var second = new Contact(8, 30, 45);
            Send(surface, MotionEventActions.Down, 0, first);
            Send(surface, MotionEventActions.PointerDown, 1, first, second);
            feature.ReleasePointer();
            feature.ReleasePointer();
            Send(surface, MotionEventActions.Up, 0, first);
            CheckCancelled(2, 8);
        }

        void SingleFinger()
        {
            var finger = new Contact(4, 27, 36);
            Send(surface, MotionEventActions.Down, 0, finger);
            Send(surface, MotionEventActions.Move, 0, finger with { X = 72 });
            Send(surface, MotionEventActions.Up, 0, finger with { X = 90 });
            Check([(PointerPhase.Pressed, 4), (PointerPhase.Moved, 4), (PointerPhase.Released, 4)]);
            CheckValue(72 / density, target.Events[1].X);
            if (target.Events.Any(e => e.Device != PointerDeviceType.Touch || e.Button != MouseButton.None))
                throw new InvalidOperationException("Single finger changed device or button semantics.");
        }

        void PointerDeviceSources()
        {
            Verify(MotionEventToolType.Unknown, InputSourceType.Touchscreen, PointerDeviceType.Touch);
            Verify(MotionEventToolType.Unknown, InputSourceType.Touchscreen | InputSourceType.Stylus, PointerDeviceType.Touch);
            Verify(MotionEventToolType.Unknown, InputSourceType.Mouse, PointerDeviceType.Mouse);
            Verify(MotionEventToolType.Unknown, InputSourceType.Stylus, PointerDeviceType.Unknown);
            Verify(MotionEventToolType.Unknown, 0, PointerDeviceType.Unknown);
            Verify(MotionEventToolType.Finger, InputSourceType.Mouse, PointerDeviceType.Touch);
            Verify(MotionEventToolType.Mouse, InputSourceType.Touchscreen, PointerDeviceType.Mouse);
            Verify(MotionEventToolType.Stylus, InputSourceType.Touchscreen, PointerDeviceType.Pen);
            Verify(MotionEventToolType.Eraser, InputSourceType.Touchscreen, PointerDeviceType.Pen);

            void Verify(MotionEventToolType tool, InputSourceType source, PointerDeviceType expected)
            {
                target.Events.Clear();
                var contact = new Contact(4, 27, 36, Tool: tool);
                Send(surface, MotionEventActions.Down, 0, source, 0, contact);
                Send(surface, MotionEventActions.Move, 0, source, 0, contact with { X = 72 });
                Send(surface, MotionEventActions.Up, 0, source, 0, contact with { X = 90 });
                Check([(PointerPhase.Pressed, 4), (PointerPhase.Moved, 4), (PointerPhase.Released, 4)]);
                if (target.Events.Any(e => e.Device != expected))
                    throw new InvalidOperationException($"Expected {expected} for {tool} from {source}.");
            }
        }

        void PenAndMouse()
        {
            var pen = new Contact(13, 54, 54, .75f, Tool: MotionEventToolType.Stylus);
            Send(surface, MotionEventActions.Down, 0, InputSourceType.Stylus, MotionEventButtonState.Primary, pen);
            Send(surface, MotionEventActions.Up, 0, InputSourceType.Stylus, 0, pen);
            var mouse = new Contact(17, 36, 54, Tool: MotionEventToolType.Mouse);
            Send(surface, MotionEventActions.HoverEnter, 0, InputSourceType.Mouse, 0, mouse);
            Send(surface, MotionEventActions.HoverMove, 0, InputSourceType.Mouse, 0, mouse with { X = 63 });
            Send(surface, MotionEventActions.HoverExit, 0, InputSourceType.Mouse, 0, mouse);
            Check([(PointerPhase.Pressed, 13), (PointerPhase.Released, 13), (PointerPhase.Entered, 17),
                (PointerPhase.Moved, 17), (PointerPhase.Exited, 17)]);
            if (target.Events[1] is not { Device: PointerDeviceType.Pen, Button: MouseButton.Left })
                throw new InvalidOperationException("Stylus release lost its changed button.");
            CheckValue(.75, target.Events[0].Pressure);
            if (target.Events[3] is not { Device: PointerDeviceType.Mouse, Button: MouseButton.None, Pressure: null })
                throw new InvalidOperationException("Mouse hover changed device or button semantics.");
            CheckValue(63 / density, target.Events[3].X);
        }

        void Wheel()
        {
            using var coords = new MotionEvent.PointerCoords { X = 60, Y = 84 };
            coords.SetAxisValue(Axis.Hscroll, 1);
            coords.SetAxisValue(Axis.Vscroll, .5f);
            using var motion = MotionEvent.Obtain(SystemClock.UptimeMillis(), SystemClock.UptimeMillis(),
                MotionEventActions.Scroll, 1,
                [new MotionEvent.PointerProperties { Id = 0, ToolType = MotionEventToolType.Mouse }],
                [coords], 0, 0, 1, 1, 0, 0, InputSourceType.Mouse, 0)!;
            _ = surface.DispatchGenericMotionEvent(motion);
            motion.Recycle();
            Check([(PointerPhase.WheelChanged, 0)]);
            var wheel = target.Events.Single();
            CheckValue(60 / density, wheel.X);
            if (wheel is not { DeltaX: -120, DeltaY: 60, IsPreciseWheel: false, Device: PointerDeviceType.Mouse })
                throw new InvalidOperationException("Mouse wheel units or direction changed.");
        }

        void CheckCancelled(int first, int second)
        {
            if (target.Events.Count != 4 ||
                target.Events[0] is not { Phase: PointerPhase.Pressed } pressedFirst || pressedFirst.PointerId != first ||
                target.Events[1] is not { Phase: PointerPhase.Pressed } pressedSecond || pressedSecond.PointerId != second ||
                !target.Events.Skip(2).All(e => e.Phase == PointerPhase.Cancelled) ||
                !target.Events.Skip(2).Select(e => e.PointerId).OrderBy(id => id).SequenceEqual(new int?[] { first, second }))
                throw new InvalidOperationException("Expected exactly one cancellation for each pressed pointer.");
        }

        void Check((PointerPhase Phase, int Id)[] expected)
        {
            if (!expected.Select(x => (x.Phase, Id: (int?)x.Id)).SequenceEqual(
                target.Events.Select(x => (x.Phase, Id: x.PointerId))))
                throw new InvalidOperationException("Unexpected pointer phases or IDs.");
        }
    }

    private static string Describe(PointerEventArgs e) => $"{e.Phase}/{e.PointerId}/{e.Device}@{e.X},{e.Y}";

    private static void CheckValue(double expected, double? actual)
    {
        if (actual is null || Math.Abs(expected - actual.Value) > .01)
            throw new InvalidOperationException($"Expected {expected}, observed {actual}.");
    }

    private static void Send(AView view, MotionEventActions action, int actionIndex, params Contact[] contacts)
        => Send(view, action, actionIndex, InputSourceType.Touchscreen, 0, contacts);

    private static void Send(AView view, MotionEventActions action, int actionIndex, InputSourceType source,
        MotionEventButtonState buttons, params Contact[] contacts)
    {
        var indexedAction = action | (MotionEventActions)(actionIndex << 8);
        using var motion = MotionEvent.Obtain(SystemClock.UptimeMillis(), SystemClock.UptimeMillis(),
            indexedAction, contacts.Length,
            contacts.Select(c => new MotionEvent.PointerProperties { Id = c.Id, ToolType = c.Tool }).ToArray(),
            contacts.Select(c => new MotionEvent.PointerCoords
                { X = c.X, Y = c.Y, Pressure = c.Pressure, Size = c.Size }).ToArray(),
            0, buttons, 1, 1, 0, 0, source, 0)
            ?? throw new InvalidOperationException("MotionEvent.Obtain returned null.");
        if (action is MotionEventActions.HoverEnter or MotionEventActions.HoverMove or MotionEventActions.HoverExit)
            _ = view.DispatchGenericMotionEvent(motion);
        else
            _ = view.DispatchTouchEvent(motion);
        motion.Recycle();
    }

    private sealed class RecordingTarget : IPointerTarget
    {
        public List<PointerEventArgs> Events { get; } = new();

        event EventHandler<PointerEventArgs>? IPointerTarget.PointerPressed { add { } remove { } }
        event EventHandler<PointerEventArgs>? IPointerTarget.PointerMoved { add { } remove { } }
        event EventHandler<PointerEventArgs>? IPointerTarget.PointerReleased { add { } remove { } }
        event EventHandler<PointerEventArgs>? IPointerTarget.PointerEntered { add { } remove { } }
        event EventHandler<PointerEventArgs>? IPointerTarget.PointerExited { add { } remove { } }
        event EventHandler<PointerEventArgs>? IPointerTarget.PointerWheelChanged { add { } remove { } }

        public void OnPointerPressed(PointerEventArgs? e) => Record(e);
        public void OnPointerMoved(PointerEventArgs? e) => Record(e);
        public void OnPointerReleased(PointerEventArgs? e) => Record(e);
        public void OnPointerCancelled(PointerEventArgs? e) => Record(e);
        public void OnPointerEntered(PointerEventArgs? e) => Record(e);
        public void OnPointerExited(PointerEventArgs? e) => Record(e);
        public void OnPointerWheelChanged(PointerEventArgs? e) => Record(e);

        private void Record(PointerEventArgs? args) => Events.Add(args ?? throw new ArgumentNullException(nameof(args)));
    }

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
