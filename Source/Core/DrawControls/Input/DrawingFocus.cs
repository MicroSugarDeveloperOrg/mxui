using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Read-only focus states for drawing styles and input feedback.</summary>
public static class DrawingFocus
{
    private sealed class ScopeState
    {
        public bool IsScope;
        public WeakReference<IDrawingElement>? LastFocused;
    }

    private static readonly ConditionalWeakTable<IDrawingElement, ScopeState> Scopes = new();

    /// <summary>Mark any drawing element as a focus-memory scope. The scene is always an implicit scope.</summary>
    public static void SetIsFocusScope(IDrawingElement element, bool value)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (element.IsDisposed) throw new ObjectDisposedException(nameof(element));
        if (element is IDrawingScene) return; // The root scope cannot be disabled.
        if (!value) { Scopes.Remove(element); return; }
        var state = Scopes.GetOrCreateValue(element);
        state.IsScope = true;
        var scene = FindScene(element);
        if (scene?.IsFocused == true && scene.FocusedElement is { } focused && Within(focused, element))
            state.LastFocused = new WeakReference<IDrawingElement>(focused);
        else if (element.IsFocused)
            state.LastFocused = new WeakReference<IDrawingElement>(element);
    }

    public static bool GetIsFocusScope(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        return element is IDrawingScene || Scopes.TryGetValue(element, out var state) && state.IsScope;
    }

    /// <summary>Last focused descendant, retained weakly and rejected if removed or disposed.</summary>
    public static IDrawingElement? GetFocusedElement(IDrawingElement scope)
    {
        if (scope is null) throw new ArgumentNullException(nameof(scope));
        if (scope.IsDisposed || !GetIsFocusScope(scope) || !Scopes.TryGetValue(scope, out var state) ||
            state.LastFocused is null || !state.LastFocused.TryGetTarget(out var focused)) return null;
        if (focused.IsDisposed || !Within(focused, scope))
        { state.LastFocused = null; return null; }
        return focused;
    }

    /// <summary>Request focus for the remembered descendant; does not change Tab navigation boundaries.</summary>
    public static bool RestoreFocus(IDrawingElement scope) => GetFocusedElement(scope)?.Focus() == true;

    internal static void RememberFocus(IDrawingElement focused)
    {
        DrawingKeyboardNavigation.Remember(focused);
        DrawingXYFocus.FocusCommitted(focused);
        for (IDrawingElement? current = focused; current != null; current = current.VisualParent)
            if (GetIsFocusScope(current))
                Scopes.GetOrCreateValue(current).LastFocused = new WeakReference<IDrawingElement>(focused);
    }

    /// <summary>Whether this element is the focused leaf or its visual ancestor.</summary>
    public static bool IsFocusWithin(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        var scene = FindScene(element);
        if (scene is null) return element.IsFocused;
        if (!scene.IsFocused) return false;
        for (var current = scene.FocusedElement; current != null; current = current.VisualParent)
            if (ReferenceEquals(current, element)) return true;
        return false;
    }

    /// <summary>Whether the focused leaf should show a keyboard focus indicator.</summary>
    public static bool IsFocusVisible(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        var scene = FindScene(element);
        return scene is null ? element.IsFocused : scene.IsFocused &&
            ReferenceEquals(scene.FocusedElement, element) && scene.FocusVisible;
    }

    private static IDrawingScene? FindScene(IDrawingElement element)
    {
        // Framework root snapshots commit for the entire branch before callbacks.
        // Unmounted/custom trees retain the ordinary live ancestry fallback.
        if (DrawingTree.GetVisualRoot(element) is IDrawingScene mounted) return mounted;
        for (IDrawingElement? current = element; current != null; current = current.VisualParent)
            if (current is IDrawingScene scene) return scene;
        return null;
    }

    private static bool Within(IDrawingElement leaf, IDrawingElement ancestor)
    {
        for (IDrawingElement? current = leaf; current != null; current = current.VisualParent)
            if (ReferenceEquals(current, ancestor)) return true;
        return false;
    }
}
