using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard Control.FocusAdorner / AdornerLayer.DefaultFocusAdorner. While a control shows keyboard focus (the
// :focus-visible state), the scene builds the control's FocusAdorner template (otherwise its layer's
// DefaultFocusAdorner) and places the result over the control in its adorner layer; the instance is framework-owned
// and released when focus or the template changes. Both default to null: themes that draw focus inside their control
// templates are unaffected.
public partial class DrawingAdornerLayer
{
    public static readonly BindableProperty<DrawingAdornerLayer, IDrawingDataTemplate?> DefaultFocusAdornerProperty =
        BindableProperty<DrawingAdornerLayer, IDrawingDataTemplate?>.Create(nameof(DefaultFocusAdorner), null,
            propertyChanged: static (layer, _, _) => SceneOf(layer)?.SyncFocusAdorner());
    /// <summary>Focus decoration for controls in this layer that declare no FocusAdorner of their own.</summary>
    public IDrawingDataTemplate? DefaultFocusAdorner { get => GetValue(DefaultFocusAdornerProperty); set => SetValue(DefaultFocusAdornerProperty, value); }

    /// <summary>The scene hosting <paramref name="element"/>, by live ancestry (also before the tree is loaded).</summary>
    internal static DrawingScene? SceneOf(IDrawingElement element)
    {
        for (IDrawingElement? current = element; current is not null; current = current.VisualParent)
            if (current is DrawingScene scene) return scene;
        return null;
    }
    /// <summary>Show a framework-owned element over <paramref name="target"/>, logically owned by it.</summary>
    internal static IDrawingAdorner PlaceOwned(DrawingElement target, IDrawingElement content, DrawingAdornerLayer layer)
    {
        IDrawingAdorner adorner;
        if (content is IDrawingAdorner own) { own.AdornedElement = target; adorner = own; }
        else if (content is DrawingElement element) adorner = new AttachedAdorner(target, element) { IsHitTestVisible = false };
        else { content.Dispose(); throw new InvalidOperationException("A focus adorner template must create a drawing element."); }
        try
        {
            target.LogicalOnlyChildren.Add(adorner);
            layer.Add(adorner);
            return adorner;
        }
        catch { ReleaseOwned(target, adorner, layer); throw; }
    }

    internal static void ReleaseOwned(DrawingElement target, IDrawingAdorner adorner, DrawingAdornerLayer? layer)
    {
        var cleanup = new DrawingNotificationBatch();
        if (layer is not null) cleanup.Run(() => layer.Remove(adorner));
        if (!target.IsDisposed) cleanup.Run(() => target.LogicalOnlyChildren.Remove(adorner));
        if (adorner is AttachedAdorner wrapper && wrapper.Child is { } content)
        { cleanup.Run(() => wrapper.Child = null); cleanup.Run(content.Dispose); }
        cleanup.Run(adorner.Dispose);
        cleanup.ThrowIfAny();
    }
}

public abstract partial class DrawingControl
{
    public static readonly BindableProperty<DrawingControl, IDrawingDataTemplate?> FocusAdornerProperty =
        BindableProperty<DrawingControl, IDrawingDataTemplate?>.Create(nameof(FocusAdorner), null,
            propertyChanged: static (control, _, _) => DrawingAdornerLayer.SceneOf(control)?.SyncFocusAdorner());
    /// <summary>Decoration shown over this control in its adorner layer while it shows keyboard focus; null uses the
    /// layer's DefaultFocusAdorner.</summary>
    public IDrawingDataTemplate? FocusAdorner { get => GetValue(FocusAdornerProperty); set => SetValue(FocusAdornerProperty, value); }
}
