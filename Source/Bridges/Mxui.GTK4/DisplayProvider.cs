namespace MicroSugar.Mxui.GTK4;

/// <summary>GTK4 显示器查询与按需监听。构造时不访问 GDK；启停必须在 GTK UI 线程。</summary>
public sealed class DisplayProvider : IDisplayProvider, IDisposable
{
    Gio.ListModel? _model;
    readonly List<Gdk.Monitor> _monitors = new();
    readonly GObject.SignalHandler<Gio.ListModel, Gio.ListModel.ItemsChangedSignalArgs> _itemsChanged;
    readonly GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs> _monitorChanged;
    bool _disposed;

    public DisplayProvider()
    {
        _itemsChanged = OnItemsChanged;
        _monitorChanged = OnMonitorChanged;
    }
    public bool IsSupported => true;
    public event EventHandler<DisplayChangedEventArgs>? Changed;
    public IReadOnlyList<Display> GetAllDisplays() => _disposed ? Array.Empty<Display>() : Displays.All();
    public Display? FromPoint(double logicalX, double logicalY) => _disposed ? null : Displays.FromPoint(logicalX, logicalY);
    public void StartWatching()
    {
        if (_disposed || _model is not null) return;
        var display = Gdk.Display.GetDefault();
        if (display is null) return;
        _model = display.GetMonitors();
        try
        {
            _model.OnItemsChanged += _itemsChanged;
            RebindMonitors();
        }
        catch { StopWatching(); throw; }
    }
    public void StopWatching()
    {
        var model = _model;
        _model = null;
        try { if (model is not null) model.OnItemsChanged -= _itemsChanged; }
        finally { ClearMonitors(); }
    }
    void ClearMonitors()
    {
        var monitors = _monitors.ToArray();
        _monitors.Clear();
        List<Exception>? errors = null;
        foreach (var monitor in monitors)
        {
            try
            {
                try { monitor.OnNotify -= _monitorChanged; }
                finally { monitor.Dispose(); }
            }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (errors is not null) throw new AggregateException("GTK4 monitor listener cleanup failed.", errors);
    }
    void RebindMonitors()
    {
        ClearMonitors();
        if (_model is not { } model) return;
        for (uint index = 0; index < model.GetNItems(); index++)
        {
            var monitor = Displays.GetMonitor(model, index);
            if (monitor is null) continue;
            _monitors.Add(monitor);
            monitor.OnNotify += _monitorChanged;
        }
    }
    void OnItemsChanged(Gio.ListModel sender, Gio.ListModel.ItemsChangedSignalArgs args)
    {
        if (_model is null || _disposed) return;
        RebindMonitors();
        var kind = args.Added > 0 && args.Removed == 0 ? DisplayChangeKind.Added
            : args.Removed > 0 && args.Added == 0 ? DisplayChangeKind.Removed : DisplayChangeKind.Unknown;
        Changed?.Invoke(this, new(kind));
    }
    void OnMonitorChanged(GObject.Object sender, GObject.Object.NotifySignalArgs args)
    {
        if (_model is null || _disposed) return;
        if (args.Pspec?.GetName() is "geometry" or "scale" or "scale-factor" or "refresh-rate"
            or "connector" or "manufacturer" or "model" or "valid")
            Changed?.Invoke(this, new(DisplayChangeKind.Configuration));
    }
    public void Dispose() { if (_disposed) return; _disposed = true; StopWatching(); }
}
