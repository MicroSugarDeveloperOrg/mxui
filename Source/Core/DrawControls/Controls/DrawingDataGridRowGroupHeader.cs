using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Header row of a data group. Clicking toggles <see cref="DrawingDataGridGroup.IsExpanded"/>. Themes target this
/// type (implicitly or through <see cref="DrawingDataGrid.RowGroupTheme"/>); it publishes <c>:expanded</c> and exposes
/// the group's <see cref="Level"/> and <see cref="Indent"/> for indentation. The label is composed from the standard
/// options: property name, group key and item count.</summary>
[DrawingPseudoClasses("expanded")]
public class DrawingDataGridRowGroupHeader : DrawingButton
{
    /// <summary>The grouped property shown before the key (null uses the group description's header).</summary>
    public static readonly BindableProperty<DrawingDataGridRowGroupHeader, string?> PropertyNameProperty =
        BindableProperty<DrawingDataGridRowGroupHeader, string?>.Create(nameof(PropertyName), null, propertyChanged: static (h, _, _) => h.Compose());
    public static readonly BindableProperty<DrawingDataGridRowGroupHeader, bool> IsPropertyNameVisibleProperty =
        BindableProperty<DrawingDataGridRowGroupHeader, bool>.Create(nameof(IsPropertyNameVisible), true, propertyChanged: static (h, _, _) => h.Compose());
    public static readonly BindableProperty<DrawingDataGridRowGroupHeader, bool> IsItemCountVisibleProperty =
        BindableProperty<DrawingDataGridRowGroupHeader, bool>.Create(nameof(IsItemCountVisible), true, propertyChanged: static (h, _, _) => h.Compose());
    /// <summary>Composite format for the item count, e.g. "({0} items)"; null uses "({0})".</summary>
    public static readonly BindableProperty<DrawingDataGridRowGroupHeader, string?> ItemCountFormatProperty =
        BindableProperty<DrawingDataGridRowGroupHeader, string?>.Create(nameof(ItemCountFormat), null, propertyChanged: static (h, _, _) => h.Compose());
    /// <summary>Indentation per nesting level for templates (see <see cref="Indent"/>).</summary>
    public static readonly BindableProperty<DrawingDataGridRowGroupHeader, double> SublevelIndentProperty =
        BindableProperty<DrawingDataGridRowGroupHeader, double>.Create(nameof(SublevelIndent), 20d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v),
            propertyChanged: static (h, _, _) => h.RefreshIndent());
    private static readonly BindablePropertyKey<DrawingDataGridRowGroupHeader, double> IndentKey =
        BindableProperty<DrawingDataGridRowGroupHeader, double>.CreateReadOnly(nameof(Indent), 0d);
    /// <summary>Level × SublevelIndent, for templates to indent nested groups.</summary>
    public static readonly BindableProperty<DrawingDataGridRowGroupHeader, double> IndentProperty = IndentKey.BindableProperty;
    public string? PropertyName { get => GetValue(PropertyNameProperty); set => SetValue(PropertyNameProperty, value); }
    public bool IsPropertyNameVisible { get => GetValue(IsPropertyNameVisibleProperty); set => SetValue(IsPropertyNameVisibleProperty, value); }
    public bool IsItemCountVisible { get => GetValue(IsItemCountVisibleProperty); set => SetValue(IsItemCountVisibleProperty, value); }
    public string? ItemCountFormat { get => GetValue(ItemCountFormatProperty); set => SetValue(ItemCountFormatProperty, value); }
    public double SublevelIndent { get => GetValue(SublevelIndentProperty); set => SetValue(SublevelIndentProperty, value); }
    public double Indent => GetValue(IndentProperty);

    private DrawingDataGridPartAppearance _appearance;
    private bool _expanded;
    private string _keyText = "";
    public DrawingDataGridGroup? Group { get; private set; }
    public int Level => Group?.Level ?? 0;
    public bool IsExpanded => _expanded;

    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (_expanded) yield return "expanded";
    }

    internal void Bind(DrawingDataGrid owner, DrawingDataGridGroup group, string keyText)
    {
        if (!ReferenceEquals(Group, group)) { Group = group; RaisePropertyChanged(nameof(Group)); RaisePropertyChanged(nameof(Level)); RefreshIndent(); }
        _appearance.ApplyTheme(this, owner.RowGroupTheme);
        if (IsDisposed) return;
        if (_expanded != group.IsExpanded) { _expanded = group.IsExpanded; RaisePropertyChanged(nameof(IsExpanded)); InvalidateVisual(); }
        _keyText = keyText;
        Compose();
    }

    private void RefreshIndent() => SetValue(IndentKey, Level * SublevelIndent);

    private void Compose()
    {
        if (IsDisposed || Group is not { } group) return;
        var label = (group.IsExpanded ? "▼" : "▶") + " ";
        if (IsPropertyNameVisible && (PropertyName ?? group.Header) is { Length: > 0 } name) label += name + " ";
        label += _keyText;
        if (IsItemCountVisible) label += " " + string.Format(CultureInfo.CurrentCulture, ItemCountFormat ?? "({0})", group.RowCount);
        Content = label;
    }
}
