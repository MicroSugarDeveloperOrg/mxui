using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

/// <summary>Dispatches work to the WinForms UI thread. Construct it on the thread that will run the message loop.</summary>
public sealed class MxuiDispatcher : MxuiDispatcherBase, IApplicationInitializationProvider
{
    private readonly int _uiThreadId = Environment.CurrentManagedThreadId;
    private readonly Control? _suppliedControl;
    private readonly object _postGate = new();
    private Control? _marshaller;
    private WindowsFormsSynchronizationContext? _hostContext;
    private Queue<Action>? _pending;

    /// <summary>Uses an internal marshaling control initialized by the WinForms application lifecycle.</summary>
    public MxuiDispatcher() { }

    /// <summary>Uses a caller-owned control as the marshaling target.</summary>
    public MxuiDispatcher(Control control)
    {
        _suppliedControl = control ?? throw new ArgumentNullException(nameof(control));
    }

    private bool IsUiThread => Environment.CurrentManagedThreadId == _uiThreadId;

    IEnumerable<ApplicationInitialization> IApplicationInitializationProvider.GetInitializations()
    {
        if (_suppliedControl is not null) yield break;

        yield return new ApplicationInitialization("WinForms.Dispatcher", (_, _) =>
        {
            Initialize();
            return Task.CompletedTask;
        }, ApplicationInitializationStage.AfterPlatform);
    }

    private void Initialize()
    {
        if (!IsUiThread) throw new InvalidOperationException("Initialize the WinForms dispatcher on its UI thread.");

        lock (_postGate)
        {
            if (_marshaller is not null) return;

            // WinForms may install its synchronization context when constructing a Control.
            // Create the control and its HWND only after the lifecycle has configured process DPI.
            var marshaller = new Control();
            try
            {
                _ = marshaller.Handle;
                DrainPending(action => BeginInvoke(marshaller, action));
                _hostContext = null;
                _marshaller = marshaller;
            }
            catch
            {
                marshaller.Dispose();
                throw;
            }
        }
    }

    /// <inheritdoc />
    public override bool IsInvokeRequired
    {
        get
        {
            if (_suppliedControl is { } control)
            {
                EnsureSuppliedHandle(control);
                if (control.IsHandleCreated) return control.InvokeRequired;
            }
            if (!IsUiThread) return true;
            if (_suppliedControl is null) BindExistingHostContext();
            return false;
        }
    }

    /// <inheritdoc />
    protected override void Post(Action action)
    {
        if (_suppliedControl is { } control)
        {
            EnsureSuppliedHandle(control);
            BeginInvoke(control, action);
            return;
        }

        lock (_postGate)
        {
            if (_marshaller is { } ready)
                BeginInvoke(ready, action);
            else if (_hostContext is { } context)
                context.Post(Execute, action);
            else
                (_pending ??= new Queue<Action>()).Enqueue(action);
        }
    }

    // Background work runs one item per turn, after input and WM_PAINT. Inside a WinForms
    // message loop (Application.Run, modal dialogs) that turn is Application.Idle. A native
    // host can pump this thread itself without ever raising Idle; there each item is posted
    // normally. Posts made before startup reach this queue once the marshaller exists.
    /// <summary>Waiting needs the message loop of the application; before it runs, nothing would end the wait.</summary>
    protected internal override bool CanPushFrame => !IsUiThread || Application.MessageLoop; // only the UI thread knows whether its loop runs

    protected override void RunFrame(DispatcherFrame frame)
    {
        while (frame.Continue && Application.MessageLoop)
        {
            Application.DoEvents();
            // A request to exit stays posted for the loops around this one.
            if (!frame.Continue || PeekMessageW(out _, 0, WM_QUIT, WM_QUIT, PM_NOREMOVE)) return;
            WaitForInput();
        }
    }

    internal static void WaitForInput()
    {
        // Even a WM_QUIT-only peek can mark a post made after DoEvents as seen.
        // WaitMessage then waits for a newer message. Include the input still in the queue.
        const uint INFINITE = uint.MaxValue, QS_ALLINPUT = 0x04FF, MWMO_INPUTAVAILABLE = 0x0004;
        const uint WAIT_FAILED = uint.MaxValue;
        if (MsgWaitForMultipleObjectsEx(0, 0, INFINITE, QS_ALLINPUT, MWMO_INPUTAVAILABLE) == WAIT_FAILED)
            throw new System.ComponentModel.Win32Exception();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern uint MsgWaitForMultipleObjectsEx(uint count, nint handles, uint milliseconds, uint wakeMask, uint flags);

    private const uint WM_QUIT = 0x12, PM_NOREMOVE = 0;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool PeekMessageW(out NativeMessage message, nint window, uint first, uint last, uint remove);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeMessage { public nint Window; public uint Id; public nint WParam, LParam; public uint Time; public int X, Y, Private; }

    private readonly Queue<Action> _background = new();
    private bool _idleHooked;

    internal override void PostBackground(Action action) => Post(() =>
    {
        _background.Enqueue(action);
        if (_background.Count == 1) ScheduleBackground();
    });

    // Runs on the UI thread. At most one scheduled turn exists while the queue is nonempty.
    private void ScheduleBackground()
    {
        if (_idleHooked || _background.Count == 0) return;
        if (!Application.MessageLoop)
        {
            Post(RunBackground);
            return;
        }
        _idleHooked = true;
        Application.Idle += OnIdle;
        Application.ThreadExit += OnThreadExit;
    }

    private void OnIdle(object? sender, EventArgs e)
    {
        Unhook();
        RunBackground();
    }

    // Idle handlers belong to the loop that is ending. Keep pending work for whatever
    // pumps this thread next instead of leaving it on a loop that will not run again.
    private void OnThreadExit(object? sender, EventArgs e)
    {
        if (!IsUiThread || !_idleHooked) return;
        Unhook();
        Post(ScheduleBackground);
    }

    private void Unhook()
    {
        if (!_idleHooked) return;
        _idleHooked = false;
        Application.Idle -= OnIdle;
        Application.ThreadExit -= OnThreadExit;
    }

    private void RunBackground()
    {
        if (_background.Count == 0) return;
        var action = _background.Dequeue();
        // Decide again on the next turn: the message loop may have started or ended.
        if (_background.Count != 0) Post(ScheduleBackground);
        action();
    }

    private void BindExistingHostContext()
    {
        // A native embedding host can show a Form and pump messages without running
        // MxuiApplication.RunAsync. Reuse its installed WinForms context without creating an HWND.
        if (Volatile.Read(ref _marshaller) is not null ||
            SynchronizationContext.Current is not WindowsFormsSynchronizationContext context) return;

        lock (_postGate)
        {
            if (_marshaller is not null || ReferenceEquals(_hostContext, context)) return;
            DrainPending(action => context.Post(Execute, action));
            _hostContext = context;
        }
    }

    // Called under _postGate so new requests cannot overtake work accepted before startup.
    private void DrainPending(Action<Action> post)
    {
        if (_pending is not { } pending) return;
        while (pending.TryPeek(out var action))
        {
            post(action);
            pending.Dequeue();
        }
        _pending = null;
    }

    private static void Execute(object? state) => ((Action)state!).Invoke();

    private void EnsureSuppliedHandle(Control control)
    {
        // A background Handle getter either throws (existing HWND) or creates an HWND on
        // the wrong thread. InvokeRequired is safe once the supplied control has a handle.
        if (IsUiThread && !control.IsHandleCreated)
            _ = control.Handle;
    }

    private static void BeginInvoke(Control control, Action action)
        => control.BeginInvoke(new MethodInvoker(action.Invoke));
}
