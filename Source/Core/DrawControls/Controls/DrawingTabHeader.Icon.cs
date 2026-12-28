using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard TabItem.Icon / IconTemplate (authored on DrawingTabItem, shown by the generated header) and
// TabItem.TabStripPlacement (the owning tab control's placement).
public partial class DrawingTabItem
{
    public static readonly BindableProperty<DrawingTabItem, object?> IconProperty =
        BindableProperty<DrawingTabItem, object?>.Create(nameof(Icon), null);
    public static readonly BindableProperty<DrawingTabItem, IDrawingDataTemplate?> IconTemplateProperty =
        BindableProperty<DrawingTabItem, IDrawingDataTemplate?>.Create(nameof(IconTemplate), null);
    /// <summary>Icon shown before the header (an element, an image source or data for <see cref="IconTemplate"/>).</summary>
    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public IDrawingDataTemplate? IconTemplate { get => GetValue(IconTemplateProperty); set => SetValue(IconTemplateProperty, value); }
}

public partial class DrawingTabHeader
{
    private static readonly BindablePropertyKey<DrawingTabHeader, bool> HasIconKey =
        BindableProperty<DrawingTabHeader, bool>.CreateReadOnly(nameof(HasIcon), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTabHeader, object?> IconProperty =
        BindableProperty<DrawingTabHeader, object?>.Create(nameof(Icon), null, propertyChanged: static (header, _, value) => header.SetValue(HasIconKey, value is not null));
    public static readonly BindableProperty<DrawingTabHeader, IDrawingDataTemplate?> IconTemplateProperty =
        BindableProperty<DrawingTabHeader, IDrawingDataTemplate?>.Create(nameof(IconTemplate), null);
    public static readonly BindableProperty<DrawingTabHeader, bool> HasIconProperty = HasIconKey.BindableProperty;
    /// <summary>Icon shown before the header content (mirrors the item's Icon for generated headers).</summary>
    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public IDrawingDataTemplate? IconTemplate { get => GetValue(IconTemplateProperty); set => SetValue(IconTemplateProperty, value); }
    /// <summary>True while <see cref="Icon"/> is set (templates collapse the icon slot otherwise).</summary>
    public bool HasIcon => GetValue(HasIconProperty);
    /// <summary>Placement of the owning tab strip.</summary>
    public Dock TabStripPlacement => _owner is { IsActive: true } owner ? owner.TabStripPlacement : Dock.Top;

    private DrawingTabItem? _iconSource;
    private void AttachItemIcon(DrawingTabItem tab)
    {
        _iconSource = tab;
        Icon = tab.Icon; IconTemplate = tab.IconTemplate;
        ((INotifyPropertyChanged)tab).PropertyChanged += ItemIconChanged;
        Disposed += (_, _) => { if (_iconSource is INotifyPropertyChanged source) source.PropertyChanged -= ItemIconChanged; _iconSource = null; };
    }
    private void ItemIconChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsDisposed || sender is not DrawingTabItem tab) return;
        if (e.PropertyName == nameof(DrawingTabItem.Icon)) Icon = tab.Icon;
        else if (e.PropertyName == nameof(DrawingTabItem.IconTemplate)) IconTemplate = tab.IconTemplate;
    }
}
