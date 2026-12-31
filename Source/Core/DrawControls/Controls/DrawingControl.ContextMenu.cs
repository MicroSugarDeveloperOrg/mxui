using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingControl
{
    public static readonly BindableProperty<DrawingControl, IDrawingContextMenu?> ContextMenuProperty =
        BindableProperty<DrawingControl, IDrawingContextMenu?>.Create(nameof(ContextMenu), null,
            validateValue: static (control, menu) => DrawingContentControl.CanAcceptSlot(control, menu, control.ContextMenu),
            propertyChanged: static (control, old, menu) => control.ChangeContextMenu(old, menu));
    public IDrawingContextMenu? ContextMenu { get => GetValue(ContextMenuProperty); set => SetValue(ContextMenuProperty, value); }
    /// <summary>Template for a context menu created on first request, after explicit menus and flyouts.</summary>
    public static readonly BindableProperty<DrawingControl, IDrawingDataTemplate?> ContextMenuTemplateProperty =
        BindableProperty<DrawingControl, IDrawingDataTemplate?>.Create(nameof(ContextMenuTemplate), null,
            propertyChanged: static (owner, _, _) => owner.ReleaseTemplateMenu());

    /// <summary>Gets or sets the lazy menu template. Its root must be a <see cref="DrawingContextMenu"/>.</summary>
    public IDrawingDataTemplate? ContextMenuTemplate
    {
        get => GetValue(ContextMenuTemplateProperty);
        set => SetValue(ContextMenuTemplateProperty, value);
    }

    private DrawingContextMenu? _templateMenu;

    internal IDrawingDataTemplate? ResolveMenuTemplate()
    {
        if (GetValueSource(ContextMenuProperty) != ValueSource.Default) return null;
        if (GetValueSource(ContextMenuTemplateProperty) != ValueSource.Default) return ContextMenuTemplate;
        var key = this switch
        {
            DrawingTextBox => "TextBox.ContextMenu",
            DrawingTextBlock { IsSelectable: true } => "TextBlock.ContextMenu",
            _ => null
        };
        return key is not null && TryFindResource(key, ActualThemeVariant, out var resource)
            ? resource as IDrawingDataTemplate : null;
    }

    internal bool HasOpenEditorMenu => _templateMenu?.IsOpen == true || ContextMenu?.IsOpen == true;

    internal DrawingContextMenu GetTemplateMenu(IDrawingDataTemplate template)
    {
        if (_templateMenu is { IsDisposed: false } existing && ReferenceEquals(existing.SourceTemplate, template)) return existing;
        ReleaseTemplateMenu();
        var content = template is IDrawingContextualDataTemplate contextual ? contextual.Create(DataContext, this) : template.Create(DataContext);
        if (content is not DrawingContextMenu menu)
        {
            content.Dispose();
            throw new InvalidOperationException("ContextMenuTemplate must create a DrawingContextMenu.");
        }
        menu.SourceTemplate = template;
        LogicalOnlyChildren.Add(menu);
        return _templateMenu = menu;
    }

    private void ReleaseTemplateMenu()
    {
        if (_templateMenu is not { } menu) return;
        _templateMenu = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => menu.Close(false));
        cleanup.Run(() => LogicalOnlyChildren.Remove(menu));
        cleanup.Dispose(menu);
        cleanup.ThrowIfAny();
    }

    private void ChangeContextMenu(IDrawingContextMenu? old, IDrawingContextMenu? menu)
    {
        if (old is not null) { old.Close(false); old.Disposed -= ContextMenuDisposed; LogicalOnlyChildren.Remove(old); }
        if (menu is not null) { LogicalOnlyChildren.Add(menu); menu.Disposed += ContextMenuDisposed; }
    }
    private void ContextMenuDisposed(object? sender, EventArgs e) { if (ReferenceEquals(sender, ContextMenu)) ContextMenu = null; }
}

// Standard Control.ContextFlyout: a flyout shown at the control on a context request when it has no ContextMenu.
public abstract partial class DrawingControl
{
    public static readonly BindableProperty<DrawingControl, IDrawingFlyout?> ContextFlyoutProperty =
        BindableProperty<DrawingControl, IDrawingFlyout?>.Create(nameof(ContextFlyout), null,
            propertyChanged: static (control, old, flyout) =>
            {
                if (old is not null) { old.Hide(); control.LogicalOnlyChildren.Remove(old); }
                if (flyout is not null) control.LogicalOnlyChildren.Add(flyout);
            });
    /// <summary>Flyout opened on a context request (right click, menu key, long press); ContextMenu takes precedence.</summary>
    public IDrawingFlyout? ContextFlyout { get => GetValue(ContextFlyoutProperty); set => SetValue(ContextFlyoutProperty, value); }
}
