using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard TemplatedControl.IsTemplateFocusTarget: a template marks the part that receives focus on behalf of its
// control (e.g. the text box of a numeric input). When the control itself becomes focused, focus moves on to that part.
// The part is looked up only then, so controls that are never focused pay nothing. Focus arriving from inside the
// control (e.g. Shift+Tab out of the part) is not sent back, so a control that stays a tab stop cannot trap focus;
// controls whose part should take every tab stop also set IsTabStop to false, as DrawingNumericUpDown does.
public partial class DrawingTemplatedControl
{
    public static readonly BindableProperty<DrawingElement, bool> IsTemplateFocusTargetProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached("IsTemplateFocusTarget", false);
    public static bool GetIsTemplateFocusTarget(DrawingElement element) => element.GetValue(IsTemplateFocusTargetProperty);
    public static void SetIsTemplateFocusTarget(DrawingElement element, bool value) => element.SetValue(IsTemplateFocusTargetProperty, value);

    public override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (!IsFocused || TemplateRoot is not { } root) return;
        if (DrawingAdornerLayer.SceneOf(this)?.FocusOrigin is { } origin && Contains(origin)) return;
        if (TemplateFocusTarget(root) is { } target) target.Focus();
    }

    // This control's own parts: its template tree without borrowed content (the user content presenters show) and
    // without the parts of nested templated controls, which belong to them. A nested control may itself be the target.
    // Recursive (template trees are shallow) so a focus change allocates nothing here.
    private DrawingElement? TemplateFocusTarget(IDrawingElement element)
    {
        if (element is DrawingElement { IsDisposed: false, Focusable: true, IsVisible: true, IsInputEnabled: true } part &&
            !ReferenceEquals(part, this) && part.GetValue(IsTemplateFocusTargetProperty))
            return part;
        if (element is IDrawingTemplatedControl || element is not IDrawingContainer container) return null;
        foreach (var child in DrawingElementCollection.SnapshotOf(container.Children))
            if (!IsBorrowedGeneratedChild(element, child) && TemplateFocusTarget(child) is { } found) return found;
        return null;
    }

    private bool Contains(IDrawingElement element)
    {
        for (var current = element.VisualParent; current is not null; current = current.VisualParent)
            if (ReferenceEquals(current, this)) return true;
        return false;
    }
}
