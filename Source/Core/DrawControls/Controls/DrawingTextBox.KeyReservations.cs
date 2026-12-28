namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox
{
    private readonly DrawingTextEditorKeyReservations _keyReservations = new();
    public IDisposable RegisterKeyReservation(Func<KeyEventArgs, bool> reservation)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTextBox));
        return _keyReservations.Register(reservation);
    }
    // the composite's reservations are the editor's one yield decision, asked once per key, before its default
    // bindings and before its own key handling (HandleKey reuses the same decision).
    protected override bool YieldsDefaultKey(KeyEventArgs e)
    {
        if (_keyReservations.IsReserved(e)) return true;
        // Before migration, a binding appended by the application ran before HandleKey.
        // Keep that precedence without invoking CanExecute or the command a second time.
        var bindings = InputBindings;
        for (var i = bindings.Count - 1; i >= 0; i--)
            if (bindings[i] is { IsDefault: false, IsEnabled: true, Command: not null } binding && binding.Matches(e))
                return true;
        return false;
    }
    protected override void OnDispose()
    {
        DisposeTouchSelection();
        _keyReservations.Dispose();
        PreviewTextInput = null;
        base.OnDispose();
    }
}
