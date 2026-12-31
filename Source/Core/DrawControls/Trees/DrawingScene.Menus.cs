using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene : IContextMenuSource, ITextTouchSelectionSource
{
    public bool IsTouchSelectionDragging => _captures.Values.Any(capture =>
        TouchTextOwner(capture.Target) is ITextTouchSelectionSource { IsTouchSelectionDragging: true });
    private static IDrawingElement? TouchTextOwner(IDrawingElement? hit)
    {
        for (var element = hit; element is not null; element = element.VisualParent)
            if (element is not IDrawingScene && element is ITextTouchSelectionSource &&
                element is not ITextEditMenuBoundary { OwnsTextEditMenu: false }) return element;
        return null;
    }
    public bool TryBeginTouchSelection(Point point)
    {
        if (IsDisposed || !IsInputEnabled || !IsVisible || !DrawingRangeBase.Finite(point.X) || !DrawingRangeBase.Finite(point.Y)) return false;
        if (IsTouchSelectionDragging) return true;
        var target = TouchTextOwner(HitTest(point));
        if (target is not ITextTouchSelectionSource source || !Usable(target)) return false;
        var local = Local(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Touch) { X = point.X, Y = point.Y }, target);
        CancelContextPress(); CancelAllCaptures();
        return Usable(target) && source.TryBeginTouchSelection(new Point(local.X!.Value, local.Y!.Value));
    }
    public static readonly DrawingRoutedEvent<DrawingContextRequestedEventArgs> ContextRequestedEvent =
        DrawingRoutedEvent.Register<DrawingContextRequestedEventArgs>("ContextRequested", typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    // The element CLR event (DrawingElement.ContextRequested) is a class handler registered with the event itself, so it
    // is in place before the first request (registering it elsewhere depended on that type being initialized first).
    private static readonly IDisposable s_contextRequestedClassHandler =
        DrawingTree.RegisterClassHandler<DrawingElement, DrawingContextRequestedEventArgs>(ContextRequestedEvent, static (element, args) => element.RaiseContextRequested(args));
    private IDrawingElement? _contextPressTarget;
    private Point _contextPressPosition;
    private long _contextPressStarted;
    private int _contextPressId;
    private static bool HasContextMenu(IDrawingElement element) =>
        element is IDrawingContextMenuHost { ContextMenu: not null } or DrawingControl { ContextFlyout: not null };

    private static IDrawingElement? ContextOwner(IDrawingElement? hit, bool templates, out IDrawingDataTemplate? template)
    {
        template = null;
        for (var element = hit; element is not null; element = element.VisualParent)
            if (HasContextMenu(element) || templates && element is DrawingControl control &&
                (template = control.ResolveMenuTemplate()) is not null) return element;
        return null;
    }
    /// <summary>Context request at a scene-local position, also usable by a platform long-press gesture.</summary>
    public bool TryOpenContextMenu(Point point)
    {
        if (IsDisposed || !IsInputEnabled || !IsVisible || !DrawingRangeBase.Finite(point.X) || !DrawingRangeBase.Finite(point.Y)) return false;
        var hit = HitTest(point); if (hit is null) return false;
        return RequestContextMenu(hit, point, templates: !_captures.Values.Any(capture => !capture.IsMouse));
    }
    private bool RequestContextMenu(IDrawingElement hit, Point? position, bool templates = true)
    {
        var args = new DrawingContextRequestedEventArgs(position);
        DrawingTree.RaiseEvent(hit, ContextRequestedEvent, args);
        if (args.Handled) { CancelContextPress(); CancelAllCaptures(); return true; }
        var owner = ContextOwner(hit, templates, out var template);
        if (owner is DrawingControl { ContextMenu: null, ContextFlyout: { } flyout } flyoutOwner && Usable(flyoutOwner))
        {
            CancelContextPress(); CancelAllCaptures(); HideToolTip(); CancelInputSessions(); ClosePopups();
            return !flyoutOwner.IsDisposed && Usable(flyoutOwner) && flyout.ShowAt(flyoutOwner);
        }
        if (owner is not IDrawingContextMenuHost host || !Usable(owner)) return false;
        var menu = host.ContextMenu ?? (template is not null && owner is DrawingControl control
            ? control.GetTemplateMenu(template) : null);
        if (menu is null) return false;
        CancelContextPress(); CancelAllCaptures(); HideToolTip();
        // The editor owns this popup. Its edit session and enclosing popups outlive it.
        if (owner is not (DrawingTextBox or DrawingTextBlock))
        {
            CancelInputSessions();
            ClosePopups();
        }
        if (IsDisposed || owner.IsDisposed || menu.IsDisposed || !Usable(owner)) return false;
        var local = position is { } point ? Local(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Unknown) { X = point.X, Y = point.Y }, owner) : null;
        Point? location = local?.X is double x && local.Y is double y ? new Point(x, y) : null;
        if (owner is DrawingTextBox editor) editor.PrepareContextMenu(location);
        else if (owner is DrawingTextBlock { IsSelectable: true } block) block.Focus();
        return !owner.IsDisposed && !menu.IsDisposed && Usable(owner) && menu.Open(owner, location);
    }
    private void TrackContextPress(IDrawingElement target, PointerEventArgs args)
    {
        CancelContextPress();
        if (target is ITextTouchSelectionSource { IsTouchSelectionDragging: true }) return;
        if (args.Device is not (PointerDeviceType.Touch or PointerDeviceType.Pen) || (ContextOwner(target, false, out _) is null && TouchTextOwner(target) is null) ||
            args.X is not double x || args.Y is not double y || _captures.Count != 1) return;
        _contextPressTarget = target; _contextPressPosition = new Point(x, y);
        _contextPressId = args.PointerId ?? 0; _contextPressStarted = MxuiApplication.Timestamp(); RequestContinuationFrame();
    }
    private void MoveContextPress(PointerEventArgs args)
    {
        if (_contextPressTarget is null || args.PointerId is int id && id != _contextPressId) return;
        if (args.X is not double x || args.Y is not double y || Math.Abs(x - _contextPressPosition.X) > 8 || Math.Abs(y - _contextPressPosition.Y) > 8)
            CancelContextPress();
    }
    private void CancelContextPress() => _contextPressTarget = null;
    private void AdvanceContextPress()
    {
        if (_contextPressTarget is not { } target) return;
        if (!CanUsePointerTarget(target) || !Usable(target) || !ReferenceEquals(GetCapturedElement(_contextPressId), target) || _captures.Count != 1)
        { CancelContextPress(); return; }
        var elapsed = (MxuiApplication.Timestamp() - _contextPressStarted) / (double)System.Diagnostics.Stopwatch.Frequency;
        if (elapsed < .6) { RequestContinuationFrame(); return; }
        var point = _contextPressPosition; CancelContextPress();
        if (!RequestContextMenu(target, point, templates: false)) TryBeginTouchSelection(point);
    }
    private bool HandleContextMenuKey(KeyEventArgs args)
    {
        if (MatchSceneCommand(args, DrawingSceneCommands.OpenContextMenu) is null) return false;
        if (args.IsRepeat) return true;
        return _focused is not null && RunSceneCommand(DrawingSceneCommands.OpenContextMenu, args, () => _focused is not null && RequestContextMenu(_focused, null));
    }
    private void HandleControlHotKey(KeyEventArgs args)
    {
        if (args.Handled || !IsCommandGesture(args)) return;
        // On-demand logical scan includes closed submenu nodes. Never register detached commands globally.
        var pending = new Stack<IDrawingElement>(); var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        pending.Push(this); var budget = 16384;
        while (pending.Count > 0 && budget-- > 0)
        {
            if (IsDisposed) return;
            var element = pending.Pop(); if (!seen.Add(element) || element.IsDisposed || !element.IsVisible || !element.IsInputEnabled) continue;
            // Standard HotKeyManager.HotKey on any element.
            if (LogicalCommandAttached(element) && DrawingHotKeyManager.TryHandle(element, args)) { args.Handled = true; return; }
            if (element is IDrawingKeyGestureTarget command && LogicalCommandAttached(element) && command.TryHandleKeyGesture(args))
            { args.Handled = true; return; }
            if (args.Handled) return;
            if (element.IsDisposed || !element.IsVisible || !element.IsInputEnabled) continue;
            var children = element.LogicalChildren;
            for (var index = children.Count - 1; index >= 0; index--) pending.Push(children[index]);
        }
    }
    private bool LogicalCommandAttached(IDrawingElement element)
    {
        // A prior command callback can remove an already queued logical-only peer.
        // Do not activate that retired peer from this traversal's snapshot.
        IDrawingElement? node = element;
        for (var depth = 0; node is not null && depth < 16384; depth++, node = node.LogicalParent ?? node.TemplatedParent ?? node.VisualParent)
        {
            if (node.IsDisposed || !node.IsVisible || !node.IsInputEnabled) return false;
            if (ReferenceEquals(node, this)) return true;
        }
        return false;
    }
}
