namespace MicroSugar.Mxui;

public abstract partial class MxuiApplication
{
    private volatile bool _mainViewReady;
    private bool _changingMainView;
    private int _mainViewThread;
    public IWindow? MainWindow => _mainView as IWindow;
    public bool IsMainWindowReplacementSupported => Windows.IsMultiWindowSupported && LifeCycle is IApplicationMainWindowLifeCycle;

    private void RunMainViewReady(long version)
    {
        if (_runVersion != version || _runActive == 0 || _mainViewReady) return;
        _mainViewThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
        _mainViewReady = true;
        OnRunning();
    }

    private void VerifyMainViewChange()
    {
        if (!_mainViewReady || _runActive == 0) throw new InvalidOperationException("Root navigation requires a running application (after OnRunning).");
        if (System.Threading.Thread.CurrentThread.ManagedThreadId != _mainViewThread)
            throw new InvalidOperationException("Root navigation must run on the UI thread. Use Dispatcher.InvokeAsync.");
        if (!ReferenceEquals(SharedApplication, this)) throw new InvalidOperationException("This is not the current application.");
        if (_changingMainView) throw new InvalidOperationException("A root navigation operation is already in progress.");
        if (MainWindow is null || !_windows.Contains(MainWindow)) throw new InvalidOperationException("There is no live root window.");
    }

    public void ReplaceMainContent(IVirtualView content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));
        VerifyMainViewChange();
        var root = MainWindow!;
        if (content is IWindow) throw new ArgumentException("A top-level window cannot be used as root content.", nameof(content));
        if (ReferenceEquals(content, root.Content)) return;
        if (content.Parent is not null) throw new ArgumentException("Detach content from its current parent before navigating.", nameof(content));
        if (content is MxObject { IsDisposed: true }) throw new ObjectDisposedException(nameof(content));
        _changingMainView = true;
        var previous = root.Content;
        try { root.Content = content; } // The existing Window.Content ViewHandler mapping owns native detach/attach and layout.
        catch
        {
            try { root.Content = previous; }
            catch (Exception error) { try { OnError(error); } catch { } }
            throw;
        }
        finally { _changingMainView = false; }
    }

    public bool TryReplaceMainWindow(IWindow window, bool closePrevious = true)
    {
        if (window is null) throw new ArgumentNullException(nameof(window));
        VerifyMainViewChange();
        var previous = MainWindow!;
        if (ReferenceEquals(previous, window)) return true;
        if (!IsMainWindowReplacementSupported) return false; // Mobile/Wasm: use ReplaceMainContent, never create a second native root.
        if (window is MxObject { IsDisposed: true }) throw new ObjectDisposedException(nameof(window));
        if (window.Owner is not null || window.Parent is not null)
            throw new ArgumentException("The new main window must be an independent root, not an owned/parented window.", nameof(window));
        var lifecycle = (IApplicationMainWindowLifeCycle)LifeCycle;
        var wasRegistered = _windows.Contains(window);
        var adopted = false;
        var bindingAttempted = false;
        _changingMainView = true;
        try
        {
            using (_windows.DeferExit())
            {
                try
                {
                    bindingAttempted = true;
                    if (!lifecycle.TrySetMainWindow(window)) { bindingAttempted = false; return false; }
                    _mainView = window;
                    _windows.SetMainWindow(window);
                    _windows.Register(window);
                    window.Show();
                    if (!_mainViewReady || !_windows.Contains(window)) return false;
                    adopted = true;
                }
                finally
                {
                    if (!adopted)
                    {
                        _mainView = previous;
                        _windows.SetMainWindow(previous, previouslyRegistered: true);
                        if (!wasRegistered && _windows.Contains(window))
                        {
                            try { window.Close(); } // Respect cancellation; a still-visible target remains a secondary window in the registry.
                            catch (Exception error) { try { OnError(error); } catch { } }
                        }
                        if (bindingAttempted)
                        {
                            try { lifecycle.TrySetMainWindow(previous); }
                            catch (Exception error) { try { OnError(error); } catch { } }
                        }
                    }
                }
                // Current root identity and observers now belong to the new window. Respect normal Closing cancellation.
                if (closePrevious && _windows.Contains(previous)) previous.Close();
                return true;
            }
        }
        finally { _changingMainView = false; }
    }
}
