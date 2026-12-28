using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard ColorPicker.Content / ContentTemplate: custom content for the drop-down trigger. The picker publishes
// :has-content while it has some; the theme decides how it replaces the default preview.
[DrawingPseudoClasses("has-content")]
public partial class DrawingColorPicker
{
    public static readonly BindableProperty<DrawingColorPicker, object?> ContentProperty =
        BindableProperty<DrawingColorPicker, object?>.Create(nameof(Content), null,
            propertyChanged: static (picker, old, value) => picker.ChangeContent(old, value), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingColorPicker, IDrawingDataTemplate?> ContentTemplateProperty =
        BindableProperty<DrawingColorPicker, IDrawingDataTemplate?>.Create(nameof(ContentTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Content of the drop-down trigger in place of the default color preview (null keeps the preview).</summary>
    public object? Content { get => GetValue(ContentProperty); set => SetValue(ContentProperty, value); }
    public IDrawingDataTemplate? ContentTemplate { get => GetValue(ContentTemplateProperty); set => SetValue(ContentTemplateProperty, value); }

    private void ChangeContent(object? old, object? value)
    {
        if (old is IDrawingElement before) { before.Disposed -= ContentDisposed; LogicalOnlyChildren.Remove(before); }
        if (value is IDrawingElement after) { LogicalOnlyChildren.Add(after); after.Disposed += ContentDisposed; }
        NotifyStyleChanged();
    }
    private void ContentDisposed(object? sender, EventArgs e) { if (ReferenceEquals(Content, sender)) Content = null; }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (Content is not null) yield return "has-content";
    }
}
