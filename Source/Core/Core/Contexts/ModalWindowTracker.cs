namespace MicroSugar.Mxui;

/// <summary>
/// Decides which windows the open dialogs block. Platforms only refuse or accept input for one window, see
/// <see cref="WindowInputBlockRequest"/>.
/// </summary>
internal sealed class ModalWindowTracker(Func<IReadOnlyList<IWindow>> windows)
{
    private sealed class Session(IWindow dialog, HashSet<IWindow> covered, Action abandoned)
    {
        internal IWindow Dialog { get; } = dialog;
        internal HashSet<IWindow> Covered { get; } = covered;
        internal Action Abandoned { get; } = abandoned;
    }

    private readonly List<Session> _sessions = new(); // the innermost dialog is last
    private readonly Dictionary<IWindow, IWindow> _blocked = new(); // window -> the dialog in front of it

    /// <summary>The innermost open dialog.</summary>
    internal IWindow? Top => _sessions.Count == 0 ? null : _sessions[_sessions.Count - 1].Dialog;

    internal IWindow? GetBlocker(IWindow window) => _blocked.TryGetValue(window, out var dialog) ? dialog : null;

    /// <summary>Whether the platform of <paramref name="window"/> can block input at all.</summary>
    internal static bool IsSupported(IWindow window)
        => window.Handler?.Invoke(WindowInputBlockRequest.Command, new WindowInputBlockRequest(null)) == true;

    /// <summary>Blocks the other windows. <paramref name="abandoned"/> runs when the application ends with the dialog open.</summary>
    internal void Begin(IWindow dialog, IWindow? owner, WindowModality modality, Action abandoned)
    {
        var covered = new HashSet<IWindow>();
        if (modality == WindowModality.Application)
            foreach (var window in windows()) covered.Add(window);
        // Owners are blocked in both modes; they may not have been shown yet and so be missing from the list.
        for (var window = owner; window is not null && covered.Count < 1024; window = window.Owner)
            if (!covered.Add(window) && modality == WindowModality.Owner) break;
        covered.Remove(dialog);
        // The dialog itself must be usable, also when it was hidden while an outer dialog opened.
        foreach (var session in _sessions) session.Covered.Remove(dialog);
        _sessions.Add(new Session(dialog, covered, abandoned));
        Apply(throwOnError: true);
    }

    /// <summary>Gives the windows back that only <paramref name="dialog"/> blocked. Does nothing when it already ended.</summary>
    internal void End(IWindow dialog)
    {
        for (var i = _sessions.Count - 1; i >= 0; i--)
            if (ReferenceEquals(_sessions[i].Dialog, dialog)) { _sessions.RemoveAt(i); Apply(throwOnError: false); return; }
    }

    /// <summary>Forgets a window that no longer exists.</summary>
    internal void Forget(IWindow window)
    {
        foreach (var session in _sessions) session.Covered.Remove(window);
        _blocked.Remove(window);
    }

    /// <summary>Dialogs opened from <paramref name="owner"/> or from a window it owns, innermost first.</summary>
    internal IReadOnlyList<IWindow> GetDialogsOwnedBy(IWindow owner)
    {
        List<IWindow>? result = null;
        for (var i = _sessions.Count - 1; i >= 0; i--)
        {
            var seen = new HashSet<IWindow>();
            for (var window = _sessions[i].Dialog.Owner; window is not null && seen.Add(window); window = window.Owner)
                if (ReferenceEquals(window, owner)) { (result ??= new()).Add(_sessions[i].Dialog); break; }
        }
        return result ?? (IReadOnlyList<IWindow>)Array.Empty<IWindow>();
    }

    /// <summary>The application is ending: every dialog finishes and every window accepts input again.</summary>
    internal void EndAll()
    {
        if (_sessions.Count == 0) return;
        var ending = _sessions.ToArray();
        _sessions.Clear();
        Apply(throwOnError: false);
        for (var i = ending.Length - 1; i >= 0; i--)
            try { ending[i].Abandoned(); } catch (Exception error) { Report(error); }
    }

    private void Apply(bool throwOnError)
    {
        var next = new Dictionary<IWindow, IWindow>();
        foreach (var session in _sessions) // later dialogs overwrite earlier ones
            foreach (var window in session.Covered) next[window] = session.Dialog;
        List<Exception>? errors = null;
        foreach (var window in _blocked.Keys.Where(window => !next.ContainsKey(window)).ToArray())
        {
            _blocked.Remove(window);
            Send(window, null);
        }
        foreach (var entry in next)
        {
            if (_blocked.TryGetValue(entry.Key, out var current) && ReferenceEquals(current, entry.Value)) continue;
            _blocked[entry.Key] = entry.Value;
            Send(entry.Key, entry.Value);
        }
        if (errors is not null && throwOnError) throw errors.Count == 1 ? errors[0] : new AggregateException(errors);

        void Send(IWindow window, IWindow? blockedBy)
        {
            // One window that fails must not leave the others blocked.
            try { window.Handler?.Invoke(WindowInputBlockRequest.Command, new WindowInputBlockRequest(blockedBy)); }
            catch (Exception error) { if (throwOnError) (errors ??= new()).Add(error); else Report(error); }
        }
    }

    private static void Report(Exception error) { try { System.Diagnostics.Trace.TraceError(error.ToString()); } catch { } }
}
