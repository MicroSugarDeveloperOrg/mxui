using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>How Tab moves through a container's descendants (standard KeyboardNavigationMode).</summary>
public enum KeyboardNavigationMode
{
    /// <summary>Descendants take part in the surrounding order (default).</summary>
    Continue,
    /// <summary>Tab wraps from the last descendant to the first (and back) instead of leaving.</summary>
    Cycle,
    /// <summary>Tab stops at the first and last descendant instead of leaving.</summary>
    Contained,
    /// <summary>The container is one Tab stop: its last focused (or first) descendant.</summary>
    Once,
    /// <summary>No descendant is a Tab stop.</summary>
    None,
    /// <summary>TabIndex orders the descendants within the container (Mxui always orders TabIndex per container).</summary>
    Local
}

/// <summary>Standard KeyboardNavigation.TabNavigation for drawing containers.</summary>
public static class DrawingKeyboardNavigation
{
    public static readonly BindableProperty<DrawingElement, KeyboardNavigationMode> TabNavigationProperty =
        BindableProperty<DrawingElement, KeyboardNavigationMode>.CreateAttached(typeof(DrawingKeyboardNavigation), "TabNavigation",
            KeyboardNavigationMode.Continue, validateValue: static (_, value) => value is >= KeyboardNavigationMode.Continue and <= KeyboardNavigationMode.Local);
    public static KeyboardNavigationMode GetTabNavigation(DrawingElement element) => element.GetValue(TabNavigationProperty);
    public static void SetTabNavigation(DrawingElement element, KeyboardNavigationMode value) => element.SetValue(TabNavigationProperty, value);

    /// <summary>Standard KeyboardNavigation.TabOnceActiveElement: the descendant a Once container enters with (the last focused
    /// one, updated by focus; settable to choose the entry point).</summary>
    public static readonly BindableProperty<DrawingElement, IDrawingElement?> TabOnceActiveElementProperty =
        BindableProperty<DrawingElement, IDrawingElement?>.CreateAttached(typeof(DrawingKeyboardNavigation), "TabOnceActiveElement", null);
    public static IDrawingElement? GetTabOnceActiveElement(DrawingElement element) => element.GetValue(TabOnceActiveElementProperty);
    public static void SetTabOnceActiveElement(DrawingElement element, IDrawingElement? value) => element.SetValue(TabOnceActiveElementProperty, value);

    private static KeyboardNavigationMode Mode(IDrawingElement element) => element is DrawingElement drawing ? drawing.GetValue(TabNavigationProperty) : KeyboardNavigationMode.Continue;

    /// <summary>Records the focused element in each enclosing Once container (its next Tab entry point).</summary>
    internal static void Remember(IDrawingElement focused)
    {
        for (var node = focused.VisualParent; node is not null; node = node.VisualParent)
            if (Mode(node) == KeyboardNavigationMode.Once && node is DrawingElement container) container.SetValue(TabOnceActiveElementProperty, focused);
    }

    internal static bool Within(IDrawingElement element, IDrawingElement container)
    {
        for (var node = element.VisualParent; node is not null; node = node.VisualParent) if (ReferenceEquals(node, container)) return true;
        return false;
    }

    /// <summary>Applies None (descendants removed) and Once (descendants collapsed to one stop) to a Tab order.</summary>
    internal static IDrawingElement[] Apply(IDrawingElement[] items, IDrawingElement? focused, bool reverse)
    {
        if (!items.Any(item => Enclosing(item, KeyboardNavigationMode.None) is not null || Enclosing(item, KeyboardNavigationMode.Once) is not null)) return items;
        var result = new List<IDrawingElement>(items.Length);
        var emitted = new HashSet<IDrawingElement>();
        foreach (var item in items)
        {
            if (Enclosing(item, KeyboardNavigationMode.None) is not null) continue;
            if (Enclosing(item, KeyboardNavigationMode.Once) is not { } once) { result.Add(item); continue; }
            if (!emitted.Add(once)) continue;
            var members = items.Where(candidate => ReferenceEquals(Enclosing(candidate, KeyboardNavigationMode.Once), once)).ToArray();
            var remembered = once is DrawingElement onceContainer && onceContainer.GetValue(TabOnceActiveElementProperty) is { } last && members.Contains(last) ? last : null;
            var current = focused is not null && members.Contains(focused) ? focused : null;
            result.Add(current ?? remembered ?? (reverse ? members[^1] : members[0]));
        }
        return result.ToArray();
    }

    /// <summary>The outermost enclosing container with <paramref name="mode"/>.</summary>
    private static IDrawingElement? Enclosing(IDrawingElement element, KeyboardNavigationMode mode)
    {
        IDrawingElement? found = null;
        for (var node = element.VisualParent; node is not null; node = node.VisualParent) if (Mode(node) == mode) found = node;
        return found;
    }

    /// <summary>The nearest enclosing Cycle or Contained container of the focused element.</summary>
    internal static (IDrawingElement Container, KeyboardNavigationMode Mode)? Boundary(IDrawingElement? focused)
    {
        for (var node = focused?.VisualParent; node is not null; node = node.VisualParent)
            if (Mode(node) is KeyboardNavigationMode.Cycle or KeyboardNavigationMode.Contained) return (node, Mode(node));
        return null;
    }
}
