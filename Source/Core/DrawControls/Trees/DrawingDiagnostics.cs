namespace MicroSugar.Mxui.DrawControls;

/// <summary>Read-only information about drawn elements, for inspectors and tests.</summary>
public static class DrawingDiagnostics
{
    /// <summary>A routed event has reached an element. Raised on the UI thread for
    /// every element in order, after the whole route has finished. An exception of an observer is ignored.</summary>
    public static event Action<DrawingRoutedEventDelivery>? RoutedEventDelivered;

    /// <summary>The style rules that apply to the control now, in the order they are applied.</summary>
    public static IReadOnlyList<DrawingAppliedStyle> GetAppliedStyles(DrawingControl control)
    {
        if (control is null) throw new ArgumentNullException(nameof(control));
        if (!DrawingStyleCascade.TryGet(control, out var cascade)) return Array.Empty<DrawingAppliedStyle>();
        return Array.AsReadOnly(cascade!.SnapshotMatches().Select(item =>
            new DrawingAppliedStyle(item.Session.Scope, item.Match.Rule, item.Match.Specificity, item.Match.DeclarationOrder)).ToArray());
    }

    /// <summary>The element's own resources, or null when it has none. Unlike <see cref="IDrawingElement.Resources"/> this
    /// never creates an empty dictionary.</summary>
    public static DrawingResourceDictionary? GetLocalResources(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        return element is DrawingElement builtIn ? builtIn.ExistingResources : element.Resources;
    }

    internal static Action<DrawingRoutedEventDelivery>? Observers => RoutedEventDelivered;
}

/// <summary>A style rule that applies to a control.</summary>
/// <param name="Scope">The element whose style sheet holds the rule, or null for a sheet of the application.</param>
/// <param name="Rule">The rule.</param>
/// <param name="Specificity">How specific its selector is, when the sheet orders rules that way.</param>
/// <param name="DeclarationOrder">Its place in the sheet.</param>
public sealed record DrawingAppliedStyle(object? Scope, DrawingStyleRule Rule, DrawingStyleSpecificity Specificity, int DeclarationOrder);

/// <summary>One element that a routed event reached.</summary>
/// <param name="RoutedEvent">The event.</param>
/// <param name="Origin">The element that raised it.</param>
/// <param name="Current">The element it reached.</param>
/// <param name="Handled">Whether it was marked as handled when this element was done.</param>
public sealed record DrawingRoutedEventDelivery(DrawingRoutedEvent RoutedEvent, IDrawingElement Origin, IDrawingElement Current, bool Handled);
