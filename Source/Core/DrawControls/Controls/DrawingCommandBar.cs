using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Where <see cref="DrawingCommandBar"/> command labels go by default.</summary>
public enum CommandBarDefaultLabelPosition { Bottom, Right, Collapsed }
/// <summary>When a <see cref="DrawingCommandBar"/> shows its overflow ("more") button.</summary>
public enum CommandBarOverflowButtonVisibility { Auto, Visible, Collapsed }

/// <summary>An element a <see cref="DrawingCommandBar"/> lays out: told whether the bar is compact and whether the element is in the overflow.</summary>
public interface IDrawingCommandBarElement
{
    bool IsCompact { get; set; }
    bool IsInOverflow { get; }
    void SetIsInOverflow(bool value);
}

/// <summary>
/// Standard XAML CommandBar on top of <see cref="DrawingToolBar"/>: <see cref="PrimaryCommands"/> (the content) stay
/// inline and move into the overflow as space runs out (unless <see cref="IsDynamicOverflowEnabled"/> is off);
/// <see cref="SecondaryCommands"/> always live in the overflow. <see cref="Content"/> is shown beside the commands.
/// <see cref="IsOpen"/> is the toolbar's overflow state. Command elements implementing
/// <see cref="IDrawingCommandBarElement"/> learn their overflow state and the bar's label position.
/// </summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(PrimaryCommands))]
[DrawingTemplatePart("PART_ContentPresenter", typeof(DrawingContentPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("open", "label-bottom", "label-right", "label-collapsed")]
public class DrawingCommandBar : DrawingToolBar
{
    public static readonly BindableProperty<DrawingCommandBar, object?> ContentProperty =
        BindableProperty<DrawingCommandBar, object?>.Create(nameof(Content), null, propertyChanged: static (bar, old, value) => bar.ChangeContent(old, value), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCommandBar, IDrawingDataTemplate?> ContentTemplateProperty =
        BindableProperty<DrawingCommandBar, IDrawingDataTemplate?>.Create(nameof(ContentTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCommandBar, bool> IsDynamicOverflowEnabledProperty =
        BindableProperty<DrawingCommandBar, bool>.Create(nameof(IsDynamicOverflowEnabled), true, propertyChanged: static (bar, _, _) => bar.Rebuild());
    public static readonly BindableProperty<DrawingCommandBar, CommandBarDefaultLabelPosition> DefaultLabelPositionProperty =
        BindableProperty<DrawingCommandBar, CommandBarDefaultLabelPosition>.Create(nameof(DefaultLabelPosition), CommandBarDefaultLabelPosition.Bottom,
            propertyChanged: static (bar, _, _) => bar.RefreshCommands(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCommandBar, CommandBarOverflowButtonVisibility> OverflowButtonVisibilityProperty =
        BindableProperty<DrawingCommandBar, CommandBarOverflowButtonVisibility>.Create(nameof(OverflowButtonVisibility), CommandBarOverflowButtonVisibility.Auto,
            propertyChanged: static (bar, _, _) => bar.RefreshOverflowButton());
    /// <summary>Width of primary commands whose label sits below / right of the icon, or is collapsed (standard ItemWidthBottom /
    /// ItemWidthRight / ItemWidthCollapsed). 0 (default) sizes each command to its content. Commands publish the width for
    /// their effective label position as ItemWidth; the theme applies it.</summary>
    public static readonly BindableProperty<DrawingCommandBar, double> ItemWidthBottomProperty =
        BindableProperty<DrawingCommandBar, double>.Create(nameof(ItemWidthBottom), 0d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v), propertyChanged: static (bar, _, _) => bar.RefreshCommands());
    public static readonly BindableProperty<DrawingCommandBar, double> ItemWidthRightProperty =
        BindableProperty<DrawingCommandBar, double>.Create(nameof(ItemWidthRight), 0d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v), propertyChanged: static (bar, _, _) => bar.RefreshCommands());
    public static readonly BindableProperty<DrawingCommandBar, double> ItemWidthCollapsedProperty =
        BindableProperty<DrawingCommandBar, double>.Create(nameof(ItemWidthCollapsed), 0d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v), propertyChanged: static (bar, _, _) => bar.RefreshCommands());
    public double ItemWidthBottom { get => GetValue(ItemWidthBottomProperty); set => SetValue(ItemWidthBottomProperty, value); }
    public double ItemWidthRight { get => GetValue(ItemWidthRightProperty); set => SetValue(ItemWidthRightProperty, value); }
    public double ItemWidthCollapsed { get => GetValue(ItemWidthCollapsedProperty); set => SetValue(ItemWidthCollapsedProperty, value); }
    public static readonly BindableProperty<DrawingCommandBar, bool> IsStickyProperty =
        BindableProperty<DrawingCommandBar, bool>.Create(nameof(IsSticky), false);
    private static readonly BindablePropertyKey<DrawingCommandBar, bool> IsOverflowButtonVisibleKey =
        BindableProperty<DrawingCommandBar, bool>.CreateReadOnly(nameof(IsOverflowButtonVisible), false);
    public static readonly BindableProperty<DrawingCommandBar, bool> IsOverflowButtonVisibleProperty = IsOverflowButtonVisibleKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingCommandBar, bool> HasSecondaryCommandsKey =
        BindableProperty<DrawingCommandBar, bool>.CreateReadOnly(nameof(HasSecondaryCommands), false);
    public static readonly BindableProperty<DrawingCommandBar, bool> HasSecondaryCommandsProperty = HasSecondaryCommandsKey.BindableProperty;
    /// <summary>The standard name of the overflow state (the toolbar's <see cref="DrawingToolBar.IsOverflowOpen"/>).</summary>
    public static readonly BindableProperty<DrawingToolBar, bool> IsOpenProperty = IsOverflowOpenProperty;

    public object? Content { get => GetValue(ContentProperty); set => SetValue(ContentProperty, value); }
    public IDrawingDataTemplate? ContentTemplate { get => GetValue(ContentTemplateProperty); set => SetValue(ContentTemplateProperty, value); }
    public bool IsDynamicOverflowEnabled { get => GetValue(IsDynamicOverflowEnabledProperty); set => SetValue(IsDynamicOverflowEnabledProperty, value); }
    public CommandBarDefaultLabelPosition DefaultLabelPosition { get => GetValue(DefaultLabelPositionProperty); set => SetValue(DefaultLabelPositionProperty, value); }
    public CommandBarOverflowButtonVisibility OverflowButtonVisibility { get => GetValue(OverflowButtonVisibilityProperty); set => SetValue(OverflowButtonVisibilityProperty, value); }
    /// <summary>Recorded for compatibility; the overflow popup's dismissal follows the toolbar.</summary>
    public bool IsSticky { get => GetValue(IsStickyProperty); set => SetValue(IsStickyProperty, value); }
    public bool IsOverflowButtonVisible => GetValue(IsOverflowButtonVisibleProperty);
    public bool HasSecondaryCommands => GetValue(HasSecondaryCommandsProperty);
    public bool IsOpen { get => IsOverflowOpen; set => IsOverflowOpen = value; }
    private static readonly BindablePropertyKey<DrawingCommandBar, IReadOnlyList<IDrawingElement>> VisiblePrimaryCommandsKey =
        BindableProperty<DrawingCommandBar, IReadOnlyList<IDrawingElement>>.CreateReadOnly(nameof(VisiblePrimaryCommands), Array.Empty<IDrawingElement>());
    /// <summary>The primary commands currently shown inline (not moved into the overflow).</summary>
    public static readonly BindableProperty<DrawingCommandBar, IReadOnlyList<IDrawingElement>> VisiblePrimaryCommandsProperty = VisiblePrimaryCommandsKey.BindableProperty;
    public IReadOnlyList<IDrawingElement> VisiblePrimaryCommands => GetValue(VisiblePrimaryCommandsProperty);

    /// <summary>Inline commands (they overflow as needed when dynamic overflow is on).</summary>
    public ObservableCollection<IDrawingElement> PrimaryCommands { get; } = new();
    /// <summary>Commands that always live in the overflow.</summary>
    public ObservableCollection<IDrawingElement> SecondaryCommands { get; } = new();

    public event EventHandler? Opening;
    public event EventHandler? Opened;
    public event EventHandler? Closing;
    public event EventHandler? Closed;

    public DrawingCommandBar()
    {
        PrimaryCommands.CollectionChanged += CommandsChanged;
        SecondaryCommands.CollectionChanged += CommandsChanged;
        RefreshOverflowButton();
    }

    private void CommandsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    private void Rebuild()
    {
        if (IsDisposed) return;
        // Commands that left the bar no longer belong to its overflow.
        foreach (var removed in Items.Where(item => !PrimaryCommands.Contains(item) && !SecondaryCommands.Contains(item)).ToList())
            if (removed is IDrawingCommandBarElement element) element.SetIsInOverflow(false);
        using (BeginItemsUpdate())
        {
            Items.Clear();
            var primary = IsDynamicOverflowEnabled ? DrawingToolBarOverflowMode.Auto : DrawingToolBarOverflowMode.Never;
            foreach (var command in PrimaryCommands) { if (command is DrawingElement e) SetOverflowMode(e, primary); Items.Add(command); }
            foreach (var command in SecondaryCommands) { if (command is DrawingElement e) SetOverflowMode(e, DrawingToolBarOverflowMode.Always); Items.Add(command); }
        }
        SetValue(HasSecondaryCommandsKey, SecondaryCommands.Count != 0);
        RefreshCommands();
        RefreshOverflowButton();
    }

    private void ChangeContent(object? old, object? value)
    {
        if (old is IDrawingElement before) { before.Disposed -= ContentDisposed; LogicalOnlyChildren.Remove(before); }
        if (value is IDrawingElement after) { LogicalOnlyChildren.Add(after); after.Disposed += ContentDisposed; }
    }
    private void ContentDisposed(object? sender, EventArgs e) { if (ReferenceEquals(Content, sender)) Content = null; }

    /// <summary>Tells command elements their overflow state and whether the bar shows them compact.</summary>
    private void RefreshCommands()
    {
        var overflow = new HashSet<IDrawingElement>(OverflowItems);
        foreach (var command in PrimaryCommands.Concat(SecondaryCommands))
            if (command is IDrawingCommandBarElement element) element.SetIsInOverflow(overflow.Contains(command));
        foreach (var command in PrimaryCommands.Concat(SecondaryCommands))
            if (command is DrawingCommandBarButtonBase.ILabelHost host)
            {
                if (host is DrawingCommandBarButtonBase.IItemWidthHost widths) widths.SetBarItemWidths(ItemWidthBottom, ItemWidthRight, ItemWidthCollapsed);
                host.BarLabelPosition = DefaultLabelPosition;
            }
        var visible = PrimaryCommands.Where(command => !overflow.Contains(command)).ToArray();
        if (!visible.SequenceEqual(VisiblePrimaryCommands)) SetValue(VisiblePrimaryCommandsKey, Array.AsReadOnly(visible));
    }

    private void RefreshOverflowButton() => SetValue(IsOverflowButtonVisibleKey, OverflowButtonVisibility switch
    {
        CommandBarOverflowButtonVisibility.Visible => true,
        CommandBarOverflowButtonVisibility.Collapsed => false,
        _ => HasOverflowItems,
    });

    protected override void OnOverflowItemsChanged() { RefreshCommands(); RefreshOverflowButton(); }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        if (property == IsOverflowOpenProperty && newValue is bool open)
        {
            (open ? Opening : Closing)?.Invoke(this, EventArgs.Empty);
            base.OnBindablePropertyValueChanged(property, oldValue, newValue);
            (open ? Opened : Closed)?.Invoke(this, EventArgs.Empty);
            return;
        }
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
    }

    protected override bool IsPseudoClassSource(BindableProperty property) =>
        property == IsOverflowOpenProperty || property == DefaultLabelPositionProperty || base.IsPseudoClassSource(property);
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsOverflowOpen) yield return "open";
        yield return DefaultLabelPosition switch
        { CommandBarDefaultLabelPosition.Right => "label-right", CommandBarDefaultLabelPosition.Collapsed => "label-collapsed", _ => "label-bottom" };
    }

    protected override void OnDispose()
    {
        PrimaryCommands.CollectionChanged -= CommandsChanged; SecondaryCommands.CollectionChanged -= CommandsChanged;
        if (Content is IDrawingElement content) content.Disposed -= ContentDisposed;
        base.OnDispose();
    }
}

/// <summary>Shared label/icon state of command bar buttons.</summary>
public static class DrawingCommandBarButtonBase
{
    /// <summary>A command whose label position defaults to the bar's.</summary>
    public interface ILabelHost { CommandBarDefaultLabelPosition BarLabelPosition { get; set; } }
    internal interface IItemWidthHost { void SetBarItemWidths(double bottom, double right, double collapsed); }
    internal static double ItemWidth(bool overflow, CommandBarDefaultLabelPosition position, (double Bottom, double Right, double Collapsed) widths) =>
        overflow ? 0 : position switch { CommandBarDefaultLabelPosition.Right => widths.Right, CommandBarDefaultLabelPosition.Collapsed => widths.Collapsed, _ => widths.Bottom };

}

/// <summary>Standard XAML CommandBarButton: a button with <see cref="Icon"/> and <see cref="Label"/> for a <see cref="DrawingCommandBar"/>.</summary>
[DrawingPseudoClasses("compact", "overflow", "label-bottom", "label-right", "label-collapsed")]
public class DrawingCommandBarButton : DrawingButton, IDrawingCommandBarElement, DrawingCommandBarButtonBase.ILabelHost, DrawingCommandBarButtonBase.IItemWidthHost
{
    public static readonly BindableProperty<DrawingCommandBarButton, object?> IconProperty =
        BindableProperty<DrawingCommandBarButton, object?>.Create(nameof(Icon), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCommandBarButton, string?> LabelProperty =
        BindableProperty<DrawingCommandBarButton, string?>.Create(nameof(Label), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCommandBarButton, CommandBarDefaultLabelPosition?> LabelPositionProperty =
        BindableProperty<DrawingCommandBarButton, CommandBarDefaultLabelPosition?>.Create(nameof(LabelPosition), null, propertyChanged: static (b, _, _) => b.RefreshLabel());
    public static readonly BindableProperty<DrawingCommandBarButton, bool> IsCompactProperty =
        BindableProperty<DrawingCommandBarButton, bool>.Create(nameof(IsCompact), false, options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindablePropertyKey<DrawingCommandBarButton, bool> IsInOverflowKey =
        BindableProperty<DrawingCommandBarButton, bool>.CreateReadOnly(nameof(IsInOverflow), false);
    public static readonly BindableProperty<DrawingCommandBarButton, bool> IsInOverflowProperty = IsInOverflowKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingCommandBarButton, CommandBarDefaultLabelPosition> EffectiveLabelPositionKey =
        BindableProperty<DrawingCommandBarButton, CommandBarDefaultLabelPosition>.CreateReadOnly(nameof(EffectiveLabelPosition), CommandBarDefaultLabelPosition.Bottom);
    public static readonly BindableProperty<DrawingCommandBarButton, CommandBarDefaultLabelPosition> EffectiveLabelPositionProperty = EffectiveLabelPositionKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingCommandBarButton, double> ItemWidthKey = BindableProperty<DrawingCommandBarButton, double>.CreateReadOnly(nameof(ItemWidth), 0d);
    /// <summary>The bar's ItemWidth* for this command's effective label position (0 = size to content; always 0 in the overflow menu).</summary>
    public static readonly BindableProperty<DrawingCommandBarButton, double> ItemWidthProperty = ItemWidthKey.BindableProperty;
    public double ItemWidth => GetValue(ItemWidthProperty);
    private (double Bottom, double Right, double Collapsed) _barWidths;
    void DrawingCommandBarButtonBase.IItemWidthHost.SetBarItemWidths(double bottom, double right, double collapsed) { _barWidths = (bottom, right, collapsed); RefreshLabel(); }
    public static readonly BindableProperty<DrawingCommandBarButton, int> DynamicOverflowOrderProperty =
        BindableProperty<DrawingCommandBarButton, int>.Create(nameof(DynamicOverflowOrder), 0);

    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public override string? SemanticName => AutomationName ?? Label ?? base.SemanticName;
    /// <summary>Overrides the bar's <see cref="DrawingCommandBar.DefaultLabelPosition"/>; null follows the bar.</summary>
    public CommandBarDefaultLabelPosition? LabelPosition { get => GetValue(LabelPositionProperty); set => SetValue(LabelPositionProperty, value); }
    public bool IsCompact { get => GetValue(IsCompactProperty); set => SetValue(IsCompactProperty, value); }
    public bool IsInOverflow => GetValue(IsInOverflowProperty);
    public CommandBarDefaultLabelPosition EffectiveLabelPosition => GetValue(EffectiveLabelPositionProperty);
    /// <summary>Recorded for compatibility; overflow follows item order.</summary>
    public int DynamicOverflowOrder { get => GetValue(DynamicOverflowOrderProperty); set => SetValue(DynamicOverflowOrderProperty, value); }

    private CommandBarDefaultLabelPosition _bar;
    CommandBarDefaultLabelPosition DrawingCommandBarButtonBase.ILabelHost.BarLabelPosition { get => _bar; set { _bar = value; RefreshLabel(); } }
    void IDrawingCommandBarElement.SetIsInOverflow(bool value) { SetValue(IsInOverflowKey, value); RefreshLabel(); }
    private void RefreshLabel()
    {
        SetValue(EffectiveLabelPositionKey, LabelPosition ?? _bar);
        SetValue(ItemWidthKey, DrawingCommandBarButtonBase.ItemWidth(IsInOverflow, EffectiveLabelPosition, _barWidths));
    }

    protected override bool IsPseudoClassSource(BindableProperty property) =>
        property == IsCompactProperty || property == IsInOverflowProperty || property == EffectiveLabelPositionProperty || base.IsPseudoClassSource(property);
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsCompact) yield return "compact";
        if (IsInOverflow) yield return "overflow";
        yield return EffectiveLabelPosition switch
        { CommandBarDefaultLabelPosition.Right => "label-right", CommandBarDefaultLabelPosition.Collapsed => "label-collapsed", _ => "label-bottom" };
    }
}

/// <summary>Standard XAML CommandBarToggleButton: a toggle with <see cref="Icon"/> and <see cref="Label"/> for a <see cref="DrawingCommandBar"/>.</summary>
[DrawingPseudoClasses("compact", "overflow", "label-bottom", "label-right", "label-collapsed")]
public class DrawingCommandBarToggleButton : DrawingToggleButton, IDrawingCommandBarElement, DrawingCommandBarButtonBase.ILabelHost, DrawingCommandBarButtonBase.IItemWidthHost
{
    public static readonly BindableProperty<DrawingCommandBarToggleButton, object?> IconProperty =
        BindableProperty<DrawingCommandBarToggleButton, object?>.Create(nameof(Icon), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCommandBarToggleButton, string?> LabelProperty =
        BindableProperty<DrawingCommandBarToggleButton, string?>.Create(nameof(Label), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCommandBarToggleButton, CommandBarDefaultLabelPosition?> LabelPositionProperty =
        BindableProperty<DrawingCommandBarToggleButton, CommandBarDefaultLabelPosition?>.Create(nameof(LabelPosition), null, propertyChanged: static (b, _, _) => b.RefreshLabel());
    public static readonly BindableProperty<DrawingCommandBarToggleButton, bool> IsCompactProperty =
        BindableProperty<DrawingCommandBarToggleButton, bool>.Create(nameof(IsCompact), false, options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindablePropertyKey<DrawingCommandBarToggleButton, bool> IsInOverflowKey =
        BindableProperty<DrawingCommandBarToggleButton, bool>.CreateReadOnly(nameof(IsInOverflow), false);
    public static readonly BindableProperty<DrawingCommandBarToggleButton, bool> IsInOverflowProperty = IsInOverflowKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingCommandBarToggleButton, CommandBarDefaultLabelPosition> EffectiveLabelPositionKey =
        BindableProperty<DrawingCommandBarToggleButton, CommandBarDefaultLabelPosition>.CreateReadOnly(nameof(EffectiveLabelPosition), CommandBarDefaultLabelPosition.Bottom);
    public static readonly BindableProperty<DrawingCommandBarToggleButton, CommandBarDefaultLabelPosition> EffectiveLabelPositionProperty = EffectiveLabelPositionKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingCommandBarToggleButton, double> ItemWidthKey = BindableProperty<DrawingCommandBarToggleButton, double>.CreateReadOnly(nameof(ItemWidth), 0d);
    /// <summary>The bar's ItemWidth* for this command's effective label position (0 = size to content; always 0 in the overflow menu).</summary>
    public static readonly BindableProperty<DrawingCommandBarToggleButton, double> ItemWidthProperty = ItemWidthKey.BindableProperty;
    public double ItemWidth => GetValue(ItemWidthProperty);
    private (double Bottom, double Right, double Collapsed) _barWidths;
    void DrawingCommandBarButtonBase.IItemWidthHost.SetBarItemWidths(double bottom, double right, double collapsed) { _barWidths = (bottom, right, collapsed); RefreshLabel(); }
    public static readonly BindableProperty<DrawingCommandBarToggleButton, int> DynamicOverflowOrderProperty =
        BindableProperty<DrawingCommandBarToggleButton, int>.Create(nameof(DynamicOverflowOrder), 0);

    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public override string? SemanticName => AutomationName ?? Label ?? base.SemanticName;
    public CommandBarDefaultLabelPosition? LabelPosition { get => GetValue(LabelPositionProperty); set => SetValue(LabelPositionProperty, value); }
    public bool IsCompact { get => GetValue(IsCompactProperty); set => SetValue(IsCompactProperty, value); }
    public bool IsInOverflow => GetValue(IsInOverflowProperty);
    public CommandBarDefaultLabelPosition EffectiveLabelPosition => GetValue(EffectiveLabelPositionProperty);
    public int DynamicOverflowOrder { get => GetValue(DynamicOverflowOrderProperty); set => SetValue(DynamicOverflowOrderProperty, value); }

    private CommandBarDefaultLabelPosition _bar;
    CommandBarDefaultLabelPosition DrawingCommandBarButtonBase.ILabelHost.BarLabelPosition { get => _bar; set { _bar = value; RefreshLabel(); } }
    void IDrawingCommandBarElement.SetIsInOverflow(bool value) { SetValue(IsInOverflowKey, value); RefreshLabel(); }
    private void RefreshLabel()
    {
        SetValue(EffectiveLabelPositionKey, LabelPosition ?? _bar);
        SetValue(ItemWidthKey, DrawingCommandBarButtonBase.ItemWidth(IsInOverflow, EffectiveLabelPosition, _barWidths));
    }

    protected override bool IsPseudoClassSource(BindableProperty property) =>
        property == IsCompactProperty || property == IsInOverflowProperty || property == EffectiveLabelPositionProperty || base.IsPseudoClassSource(property);
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsCompact) yield return "compact";
        if (IsInOverflow) yield return "overflow";
        yield return EffectiveLabelPosition switch
        { CommandBarDefaultLabelPosition.Right => "label-right", CommandBarDefaultLabelPosition.Collapsed => "label-collapsed", _ => "label-bottom" };
    }
}

/// <summary>Standard XAML CommandBarSeparator.</summary>
[DrawingPseudoClasses("compact", "overflow")]
public class DrawingCommandBarSeparator : DrawingSeparator, IDrawingCommandBarElement
{
    public static readonly BindableProperty<DrawingCommandBarSeparator, bool> IsCompactProperty =
        BindableProperty<DrawingCommandBarSeparator, bool>.Create(nameof(IsCompact), false);
    private static readonly BindablePropertyKey<DrawingCommandBarSeparator, bool> IsInOverflowKey =
        BindableProperty<DrawingCommandBarSeparator, bool>.CreateReadOnly(nameof(IsInOverflow), false);
    public static readonly BindableProperty<DrawingCommandBarSeparator, bool> IsInOverflowProperty = IsInOverflowKey.BindableProperty;
    public bool IsCompact { get => GetValue(IsCompactProperty); set => SetValue(IsCompactProperty, value); }
    public bool IsInOverflow => GetValue(IsInOverflowProperty);
    void IDrawingCommandBarElement.SetIsInOverflow(bool value) => SetValue(IsInOverflowKey, value);
    protected override bool IsPseudoClassSource(BindableProperty property) => property == IsCompactProperty || property == IsInOverflowProperty || base.IsPseudoClassSource(property);
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsCompact) yield return "compact";
        if (IsInOverflow) yield return "overflow";
    }
}
