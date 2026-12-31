namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private CommandSources? _commandSources;

    internal void RegisterCommandSource(DrawingButton button)
        => (_commandSources ??= new CommandSources(this)).Add(button);

    internal void UnregisterCommandSource(DrawingButton button) => _commandSources?.Remove(button);
    internal void RequeryCommands() => _commandSources?.Request();

    internal static IDrawingElement? CommandOwner(IDrawingElement source)
    {
        for (var node = source; node is not null; node = node.LogicalParent ?? node.VisualParent)
            if (node is DrawingMenu or DrawingContextMenu or DrawingToolBar) return node;
        return null;
    }

    internal IDrawingElement? LastCommandTarget => _commandSources?.LastTarget;

    // Only scenes with mounted targeted command sources track input. Finish each
    // input callback before querying state, including when a handler returns early.
    private sealed class CommandSources : IDisposable
    {
        private readonly DrawingScene _scene;
        private readonly HashSet<DrawingButton> _buttons = new();
        private WeakReference<IDrawingElement>? _last;
        private bool _scheduled;
        private DrawingButton[]? _snapshot;

        internal CommandSources(DrawingScene scene)
        {
            _scene = scene;
            scene.InputFocusChanged += FocusChanged;
            Remember();
        }

        internal IDrawingElement? LastTarget => _last is not null && _last.TryGetTarget(out var target) &&
            !target.IsDisposed && ReferenceEquals(DrawingTree.GetVisualRoot(target), _scene) ? target : null;

        private void Remember()
        {
            if (_scene.FocusedElement is not { } focused || CommandOwner(focused) is not null) return;
            if (_last is null) _last = new(focused);
            else _last.SetTarget(focused);
        }

        private void FocusChanged(object? sender, EventArgs args)
        {
            Remember();
            Request();
        }

        internal void Add(DrawingButton button)
        {
            if (_buttons.Add(button)) _snapshot = null;
        }
        internal void Remove(DrawingButton button)
        {
            if (!_buttons.Remove(button)) return;
            _snapshot = null;
            if (_buttons.Count != 0) return;
            _scene.InputFocusChanged -= FocusChanged;
            _scene._commandSources = null;
        }

        public void Dispose() => Request();

        internal void Request()
        {
            if (_buttons.Count == 0 || _scene.IsDisposed) return;
            _scheduled = true;
            // Coalesce into an already pending frame. Never schedule a frame just to query.
            if (!_scene._rendererAttached || !_scene.HasPendingDamage || _scene.IsRendering) Flush();
        }

        internal void Flush()
        {
            if (!_scheduled) return;
            _scheduled = false;
            foreach (var button in _snapshot ??= _buttons.ToArray())
                if (_buttons.Contains(button)) button.RefreshTargetCommand();
        }
    }
}
