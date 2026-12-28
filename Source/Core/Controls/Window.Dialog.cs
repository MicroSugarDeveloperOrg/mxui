namespace MicroSugar.Mxui;

public partial class Window
{
    private sealed class DialogRun
    {
        internal readonly TaskCompletionSource<object?> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal object? Result;
    }

    private DialogRun? _dialog;
    private bool _closeAccepted;

    /// <summary>Whether the window is open as a dialog, see <see cref="ShowDialogAsync(IWindow?, WindowModality)"/>.</summary>
    public bool IsDialog => _dialog is not null;

    /// <summary>
    /// Shows the window as a dialog: other windows take no input until it closes. The task completes when the dialog has
    /// closed, is hidden, or the application ends.
    /// </summary>
    /// <param name="owner">The window the dialog belongs to. Without one, <see cref="Owner"/> applies, then the active window.</param>
    /// <param name="modality">Which windows take no input meanwhile.</param>
    /// <exception cref="NotSupportedException">The platform shows one window only. Use a dialog inside the scene there.</exception>
    /// <exception cref="InvalidOperationException">The window is already visible, has closed, or has no platform window.</exception>
    public Task ShowDialogAsync(IWindow? owner = null, WindowModality modality = WindowModality.Application) => BeginDialog(owner, modality);

    /// <summary>
    /// Shows the window as a dialog and returns the value given to <see cref="Close(object?)"/>, or the default value when the
    /// dialog ended in another way.
    /// </summary>
    /// <inheritdoc cref="ShowDialogAsync(IWindow?, WindowModality)"/>
    public Task<TResult?> ShowDialogAsync<TResult>(IWindow? owner = null, WindowModality modality = WindowModality.Application)
    {
        return Convert(BeginDialog(owner, modality));
        static async Task<TResult?> Convert(Task<object?> dialog) => await dialog.ConfigureAwait(false) is { } result ? (TResult)result : default;
    }

    /// <summary>Closes the window and sets the result of the dialog. The result is dropped when a <see cref="Closing"/> handler cancels.</summary>
    public void Close(object? dialogResult)
    {
        if (_dialog is { } dialog) dialog.Result = dialogResult;
        Close();
    }

    private void ThrowIfClosedPermanently()
    {
        if (_closedPermanently)
            throw new InvalidOperationException("This window cannot be shown after it has closed. Create a new window, or use Hide to keep a window available.");
    }

    private static WindowManager? Manager => MxuiApplication.SharedApplication?.Windows as WindowManager;

    private Task<object?> BeginDialog(IWindow? owner, WindowModality modality)
    {
        if (modality is not (WindowModality.Application or WindowModality.Owner)) throw new ArgumentOutOfRangeException(nameof(modality));
        if (ReferenceEquals(owner, this)) throw new ArgumentException("A window cannot own itself.", nameof(owner));
        if (_dialog is not null || IsVisible) throw new InvalidOperationException("The window is already visible. Show it as a dialog before showing it otherwise.");
        ThrowIfClosedPermanently();
        if (Handler is null || Manager is not { } manager)
            throw new InvalidOperationException("The window has no platform window yet. Attach it to the application before showing it.");
        if (!manager.IsMultiWindowSupported || !ModalWindowTracker.IsSupported(this))
            throw new NotSupportedException("This platform cannot show a window as a dialog. Use a dialog inside the scene.");

        owner ??= Owner ?? manager.Active ?? manager.Modal.Top;
        if (ReferenceEquals(owner, this)) owner = null;
        var seen = new HashSet<IWindow>();
        for (var above = owner; above is not null && seen.Add(above); above = above.Owner)
            if (ReferenceEquals(above, this)) throw new ArgumentException("The owner belongs to this window.", nameof(owner));
        if (owner is not null) Owner = owner;

        var dialog = _dialog = new DialogRun();
        _closeAccepted = false;
        try
        {
            // Blocked first, so that no click reaches another window while the dialog appears.
            manager.Modal.Begin(this, owner, modality, CompleteDialog);
            Show();
        }
        catch
        {
            _dialog = null;
            manager.Modal.End(this);
            throw;
        }
        return dialog.Completion.Task;
    }

    // Closing was decided: the platform destroys the window next.
    private void PrepareClose()
    {
        _closeAccepted = true;
        if (Manager is not { } manager) return;
        // Dialogs of this window end before it does. They already agreed, or this window does not ask them.
        foreach (var dialog in manager.Modal.GetDialogsOwnedBy(this))
        {
            if (dialog is Window window) window._closingDecided = true;
            dialog.Close();
        }
        ReturnToOwner(manager);
    }

    // Runs before the dialog disappears: a platform that finds no window to activate switches to another application.
    private void ReturnToOwner(WindowManager manager)
    {
        if (_dialog is null) return;
        var active = ReferenceEquals(manager.Active, this);
        manager.Modal.End(this);
        // The platform would choose any window of the application. Do not take the focus back from another application.
        if (active && Owner is { IsVisible: true } owner && manager.Modal.GetBlocker(owner) is null) owner.Activate();
    }

    private void CompleteDialog()
    {
        if (_dialog is not { } dialog) return;
        _dialog = null;
        Manager?.Modal.End(this);
        dialog.Completion.TrySetResult(dialog.Result);
    }
}
