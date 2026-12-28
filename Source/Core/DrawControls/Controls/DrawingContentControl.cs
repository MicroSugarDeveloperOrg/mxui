using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Logically owns content and lends its visual presentation to one template presenter.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Content))]
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ContentPresenter", typeof(DrawingContentPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("empty")]
public class DrawingContentControl : DrawingTemplatedControl, IDrawingContentControl
{
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (Content is null) yield return "empty"; } // :empty
    protected override bool IsPseudoClassSource(MicroSugar.Mxui.Data.BindableProperty property) => property == ContentProperty || base.IsPseudoClassSource(property);

    public static readonly BindableProperty<DrawingContentControl, object?> ContentProperty =
        BindableProperty<DrawingContentControl, object?>.Create(
            nameof(Content), defaultValue: null,
            propertyChanged: (control, oldValue, newValue) => control.ChangeContent(oldValue, newValue),
            validateValue: (control, value) => control.CanAcceptContent(value),
            options: BindablePropertyOptions.AffectsMeasure);

    public static readonly BindableProperty<DrawingContentControl, IDrawingDataTemplate?> ContentTemplateProperty =
        BindableProperty<DrawingContentControl, IDrawingDataTemplate?>.Create(nameof(ContentTemplate), null,
            propertyChanged: static (control, _, _) => control._presenter?.RefreshContent(),
            options: BindablePropertyOptions.AffectsMeasure);

    private DrawingContentPresenter? _presenter;
    internal virtual object? PresentationContent => Content;
    internal virtual IDrawingDataTemplate? PresentationTemplate => ContentTemplate;
    internal virtual bool IsPresentationBorrowedData => false;
    // A content presenter may take over measurement only for sources this owner forwards to it.
    internal virtual bool IsProjectedContentMeasureSource(BindableProperty property) => property == ContentProperty;
    internal bool RecognizesContentAccessKey
    {
        get
        {
            if (_presenter is not null) return _presenter.RecognizesAccessKey;
            if (TemplateRoot is not { } root) return false;
            return (DrawingTree.GetNameScope(root)?.Find<DrawingContentPresenter>("PART_ContentPresenter") ??
                root as DrawingContentPresenter)?.RecognizesAccessKey == true;
        }
    }
    internal void RefreshPresentation() => _presenter?.RefreshContent();
    /// <summary>The active template presenter, never a candidate template's presenter.</summary>
    protected DrawingContentPresenter? ContentPresenter => _presenter;
    internal virtual void PresentationChanging() { }
    protected override bool DrawOwnBackground => false;
    public object? Content { get => GetValue(ContentProperty); set => SetValue(ContentProperty, value); }
    public IDrawingDataTemplate? ContentTemplate { get => GetValue(ContentTemplateProperty); set => SetValue(ContentTemplateProperty, value); }


    protected virtual bool CanAcceptContent(object? candidate)
        => CanAcceptSlot(this, candidate, Content);

    internal static bool CanAcceptSlot(DrawingElement owner, object? candidate, object? currentContent)
    {
        if (candidate is not IDrawingElement value) return true;
        if (ReferenceEquals(value, currentContent)) return true;
        if (value.IsDisposed || value is IDrawingRoot || value.VisualParent is not null ||
            value.LogicalParent is not null || value.TemplatedParent is not null) return false;
        for (IDrawingElement? current = owner; current is not null; current = current.LogicalParent ?? current.TemplatedParent)
            if (ReferenceEquals(current, value)) return false;
        for (IDrawingElement? current = owner; current is not null; current = current.VisualParent)
            if (ReferenceEquals(current, value)) return false;
        return true;
    }

    protected virtual void ChangeContent(object? oldContent, object? newContent)
    {
        using var update = DrawingUpdates.Begin(this);
        using var styles = DrawingStyles.BeginUpdate();
        OnContentChanging(oldContent, newContent);
        var oldValue = oldContent as IDrawingElement;
        var newValue = newContent as IDrawingElement;
        if (oldValue is not null || newValue is not null) _presenter?.Present(null);
        if (oldValue is not null) oldValue.Disposed -= ContentDisposed;
        if (oldValue is not null) LogicalOnlyChildren.Remove(oldValue);
        if (newValue is not null) LogicalOnlyChildren.Add(newValue);
        if (newValue is not null) newValue.Disposed += ContentDisposed;
        _presenter?.RefreshContent();
        OnContentChanged(oldContent, newContent);
    }

    /// <summary>Release presentation-only work before withdrawing outgoing ancestry.</summary>
    protected virtual void OnContentChanging(object? oldContent, object? newContent) { }
    /// <summary>Content ownership and visual projection have been updated.</summary>
    protected virtual void OnContentChanged(object? oldContent, object? newContent) { }

    private void ContentDisposed(object? sender, EventArgs e)
    {
        if (ReferenceEquals(Content, sender)) Content = null;
    }

    internal void AttachPresenter(DrawingContentPresenter presenter)
    {
        if (_presenter is not null && !ReferenceEquals(_presenter, presenter))
            throw new InvalidOperationException("A content control supports one active presenter.");
        _presenter = presenter;
        presenter.Owner = this;
        try { presenter.RefreshContent(); }
        catch { presenter.Owner = null; _presenter = null; throw; }
    }

    internal void DetachPresenter(DrawingContentPresenter presenter)
    {
        if (!ReferenceEquals(_presenter, presenter)) return;
        try { presenter.Present(null); }
        finally { presenter.Owner = null; _presenter = null; }
    }

    protected override void OnDispose()
    {
        if (Content is IDrawingElement content) content.Disposed -= ContentDisposed;
        base.OnDispose();
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        // Presenter fallback ink depends on Foreground, not on every geometry,
        // interaction or template property changed during ancestry initialization.
        // Other properties already invalidate through their metadata/template bindings.
        if (property == ForegroundProperty) _presenter?.RefreshAppearance();
    }
}
