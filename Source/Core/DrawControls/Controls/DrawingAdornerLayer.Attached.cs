using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard AdornerLayer.Adorner / IsClipEnabled attached properties. Declaring an adorner on an element places it in
// that element's adorner layer while the element is in a visual tree, and removes it when the element leaves the tree,
// the value changes or the element is disposed. A DrawingAdorner value is used as is; any other element is shown in a
// framework-owned wrapper. The application's element is never disposed here and can be declared again elsewhere.
public partial class DrawingAdornerLayer
{
    public static readonly BindableProperty<DrawingElement, DrawingElement?> AdornerProperty =
        BindableProperty<DrawingElement, DrawingElement?>.CreateAttached("Adorner", null,
            validateValue: static (target, value) => !ReferenceEquals(target, value),
            propertyChanged: static (target, _, value) => Attachment.Update(target, value));
    /// <summary>Clip the adorner to the bounds of its adorned element's clipping ancestors. Mxui keeps the layer's
    /// previous behavior by default (false); Avalonia's default is true.</summary>
    public static readonly BindableProperty<DrawingElement, bool> IsClipEnabledProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached("IsClipEnabled", false,
            propertyChanged: static (adorner, _, _) => InvalidateOwningLayer(adorner));
    public static DrawingElement? GetAdorner(DrawingElement element) => element.GetValue(AdornerProperty);
    public static void SetAdorner(DrawingElement element, DrawingElement? adorner) => element.SetValue(AdornerProperty, adorner);
    public static bool GetIsClipEnabled(DrawingElement? adorner)
    {
        if (adorner is null) return false;
        if (adorner.GetValue(IsClipEnabledProperty)) return true;
        // A wrapped application element carries the setting itself.
        return adorner is AttachedAdorner { Child: DrawingElement content } && content.GetValue(IsClipEnabledProperty);
    }
    public static void SetIsClipEnabled(DrawingElement adorner, bool value) => adorner.SetValue(IsClipEnabledProperty, value);

    private static void InvalidateOwningLayer(DrawingElement adorner)
    {
        for (var parent = adorner.VisualParent; parent is not null; parent = parent.VisualParent)
            if (parent is DrawingAdornerLayer layer) { layer.InvalidateArrange(); return; }
    }

    /// <summary>Framework-owned host for an adorner value that is not itself a DrawingAdorner. Unlike DrawingAdorner it
    /// lets the hosted element receive input, as standard adorners do; its own empty space is never hit.</summary>
    private sealed class AttachedAdorner : DrawingAdorner
    {
        public AttachedAdorner(DrawingElement target, DrawingElement content) : base(target) { IsHitTestVisible = true; Child = content; }
    }

    private sealed class Attachment
    {
        private static readonly ConditionalWeakTable<DrawingElement, Attachment> Attachments = new();
        private readonly DrawingElement _target;
        private DrawingElement? _content;
        private IDrawingAdorner? _placed;
        private DrawingAdornerLayer? _layer;

        private Attachment(DrawingElement target)
        {
            _target = target;
            target.AttachedToVisualTree += static (s, _) => Of((DrawingElement)s!)?.Place();
            target.DetachedFromVisualTree += static (s, _) => Of((DrawingElement)s!)?.Withdraw();
            target.Disposed += static (s, _) => Of((DrawingElement)s!)?.Withdraw();
        }
        private static Attachment? Of(DrawingElement target) => Attachments.TryGetValue(target, out var attachment) ? attachment : null;

        internal static void Update(DrawingElement target, DrawingElement? content)
        {
            var attachment = Of(target);
            if (attachment is null)
            {
                if (content is null) return;
                Attachments.Add(target, attachment = new Attachment(target));
            }
            attachment.Withdraw();
            attachment._content = content;
            attachment.Place();
        }

        private void Place()
        {
            if (_placed is not null || _content is not { IsDisposed: false } content || _target.IsDisposed) return;
            if (Resolve(_target, create: true) is not { IsDisposed: false } layer) return;
            IDrawingAdorner adorner;
            if (content is IDrawingAdorner own) { own.AdornedElement = _target; adorner = own; }
            else if (content.VisualParent is null) adorner = new AttachedAdorner(_target, content);
            else return; // Still shown elsewhere; it is placed when declared on a free element.
            // Logically owned by the adorned element (as a popup by its owner): DataContext, resources and theme
            // variant flow from the element it decorates, not from the layer.
            _target.LogicalOnlyChildren.Add(adorner);
            try { layer.Add(adorner); }
            catch { _target.LogicalOnlyChildren.Remove(adorner); if (adorner is AttachedAdorner failed) { failed.Child = null; failed.Dispose(); } throw; }
            _placed = adorner; _layer = layer;
        }

        private void Withdraw()
        {
            var placed = _placed; var layer = _layer;
            _placed = null; _layer = null;
            if (placed is null) return;
            var cleanup = new DrawingNotificationBatch();
            if (layer is not null) cleanup.Run(() => layer.Remove(placed));
            if (!_target.IsDisposed) cleanup.Run(() => _target.LogicalOnlyChildren.Remove(placed));
            if (placed is AttachedAdorner wrapper) { cleanup.Run(() => wrapper.Child = null); cleanup.Run(wrapper.Dispose); }
            cleanup.ThrowIfAny();
        }
    }
}
