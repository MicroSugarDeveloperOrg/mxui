using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Nonvisual column declaration. DataGrid does not auto-generate columns by reflection.</summary>
public abstract partial class DrawingDataGridColumn : BindableObject
{
    public static readonly BindableProperty<DrawingDataGridColumn, string?> HeaderProperty = BindableProperty<DrawingDataGridColumn, string?>.Create(nameof(Header), null);
    public static readonly BindableProperty<DrawingDataGridColumn, GridLength> WidthProperty = BindableProperty<DrawingDataGridColumn, GridLength>.Create(nameof(Width), GridLength.Pixels(120),
        validateValue: static (_, v) => v.GridUnitType is GridUnitType.Auto or GridUnitType.Pixel or GridUnitType.Star && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) && v.Value >= 0 && (!v.IsStar || v.Value > 0));
    public static readonly BindableProperty<DrawingDataGridColumn, double> MinWidthProperty = BindableProperty<DrawingDataGridColumn, double>.Create(nameof(MinWidth), 32, validateValue: static (_, v) => Finite(v) && v >= 1);
    [Data.XamlKeywords(Unlimited = Data.XamlKeywordValue.Unset)]
    public static readonly BindableProperty<DrawingDataGridColumn, double> MaxWidthProperty = BindableProperty<DrawingDataGridColumn, double>.Create(nameof(MaxWidth), 10000, validateValue: static (_, v) => Finite(v) && v >= 1);
    /// <summary>Arbitrary user data (standard DataGridColumn.Tag).</summary>
    public static readonly BindableProperty<DrawingDataGridColumn, object?> TagProperty = BindableProperty<DrawingDataGridColumn, object?>.Create(nameof(Tag), null);
    public object? Tag { get => GetValue(TagProperty); set => SetValue(TagProperty, value); }
    public static readonly BindableProperty<DrawingDataGridColumn, bool> IsVisibleProperty = BindableProperty<DrawingDataGridColumn, bool>.Create(nameof(IsVisible), true);
    public static readonly BindableProperty<DrawingDataGridColumn, bool> IsReadOnlyProperty = BindableProperty<DrawingDataGridColumn, bool>.Create(nameof(IsReadOnly), false);
    public static readonly BindableProperty<DrawingDataGridColumn, bool> CanUserSortProperty = BindableProperty<DrawingDataGridColumn, bool>.Create(nameof(CanUserSort), true);
    public static readonly BindableProperty<DrawingDataGridColumn, bool> CanUserResizeProperty = BindableProperty<DrawingDataGridColumn, bool>.Create(nameof(CanUserResize), true);
    public static readonly BindableProperty<DrawingDataGridColumn, bool> CanUserReorderProperty = BindableProperty<DrawingDataGridColumn, bool>.Create(nameof(CanUserReorder), true);
    public static readonly BindableProperty<DrawingDataGridColumn, string?> StringFormatProperty = BindableProperty<DrawingDataGridColumn, string?>.Create(nameof(StringFormat), null);
    public static readonly BindableProperty<DrawingDataGridColumn, HorizontalAlignment?> HorizontalContentAlignmentProperty = BindableProperty<DrawingDataGridColumn, HorizontalAlignment?>.Create(nameof(HorizontalContentAlignment), null,
        validateValue: static (_, v) => v is null or HorizontalAlignment.Left or HorizontalAlignment.Center or HorizontalAlignment.Right or HorizontalAlignment.Stretch);
    public static readonly BindableProperty<DrawingDataGridColumn, VerticalAlignment?> VerticalContentAlignmentProperty = BindableProperty<DrawingDataGridColumn, VerticalAlignment?>.Create(nameof(VerticalContentAlignment), null,
        validateValue: static (_, v) => v is null or VerticalAlignment.Top or VerticalAlignment.Center or VerticalAlignment.Bottom or VerticalAlignment.Stretch);
    public static readonly BindableProperty<DrawingDataGridColumn, IDrawingDataGridValueAccessor?> BindingProperty = BindableProperty<DrawingDataGridColumn, IDrawingDataGridValueAccessor?>.Create(nameof(Binding), null);
    public static readonly BindableProperty<DrawingDataGridColumn, IDrawingDataTemplate?> CellTemplateProperty = BindableProperty<DrawingDataGridColumn, IDrawingDataTemplate?>.Create(nameof(CellTemplate), null);
    public static readonly BindableProperty<DrawingDataGridColumn, IDrawingDataTemplate?> CellEditingTemplateProperty = BindableProperty<DrawingDataGridColumn, IDrawingDataTemplate?>.Create(nameof(CellEditingTemplate), null);
    private IReadOnlyList<string> _headerGroups = Array.Empty<string>();
    /// <summary>Outermost to innermost group labels. Adjacent matching prefixes form a group; frozen panes split their presentation.</summary>
    public IReadOnlyList<string> HeaderGroups
    {
        get => _headerGroups;
        set
        {
            var copy = (value ?? throw new ArgumentNullException(nameof(value))).ToArray();
            if (copy.Length > 8 || copy.Any(label => string.IsNullOrWhiteSpace(label) || label.Length > 1024)) throw new ArgumentException("Invalid header groups.");
            _headerGroups = Array.AsReadOnly(copy); RaisePropertyChanged(nameof(HeaderGroups));
        }
    }
    public string? Header { get => GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }
    public GridLength Width { get => GetValue(WidthProperty); set => SetValue(WidthProperty, value); }
    public double MinWidth { get => GetValue(MinWidthProperty); set => SetValue(MinWidthProperty, value); }
    public double MaxWidth { get => GetValue(MaxWidthProperty); set => SetValue(MaxWidthProperty, value); }
    public bool IsVisible { get => GetValue(IsVisibleProperty); set => SetValue(IsVisibleProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public bool CanUserSort { get => GetValue(CanUserSortProperty); set => SetValue(CanUserSortProperty, value); }
    public static readonly BindableProperty<DrawingDataGridColumn, bool> CanUserFilterProperty = BindableProperty<DrawingDataGridColumn, bool>.Create(nameof(CanUserFilter), true);
    public bool CanUserFilter { get => GetValue(CanUserFilterProperty); set => SetValue(CanUserFilterProperty, value); }
    public bool CanUserResize { get => GetValue(CanUserResizeProperty); set => SetValue(CanUserResizeProperty, value); }
    public bool CanUserReorder { get => GetValue(CanUserReorderProperty); set => SetValue(CanUserReorderProperty, value); }
    public string? StringFormat { get => GetValue(StringFormatProperty); set => SetValue(StringFormatProperty, value); }
    public HorizontalAlignment? HorizontalContentAlignment { get => GetValue(HorizontalContentAlignmentProperty); set => SetValue(HorizontalContentAlignmentProperty, value); }
    public VerticalAlignment? VerticalContentAlignment { get => GetValue(VerticalContentAlignmentProperty); set => SetValue(VerticalContentAlignmentProperty, value); }
    public IDrawingDataGridValueAccessor? Binding { get => GetValue(BindingProperty); set => SetValue(BindingProperty, value); }
    public IDrawingDataTemplate? CellTemplate { get => GetValue(CellTemplateProperty); set => SetValue(CellTemplateProperty, value); }
    public IDrawingDataTemplate? CellEditingTemplate { get => GetValue(CellEditingTemplateProperty); set => SetValue(CellEditingTemplateProperty, value); }
    /// <summary>Theme for this column's cells; overrides the grid's <c>CellTheme</c> (which overrides the implicit
    /// cell theme). Changing it re-applies the theme to the realized cells only.</summary>
    public static readonly BindableProperty<DrawingDataGridColumn, IDrawingControlTheme?> CellThemeProperty = BindableProperty<DrawingDataGridColumn, IDrawingControlTheme?>.Create(nameof(CellTheme), null);
    public IDrawingControlTheme? CellTheme { get => GetValue(CellThemeProperty); set => SetValue(CellThemeProperty, value); }
    /// <summary>Template for the header content; <see cref="Header"/> is its data. A templated header shows sort
    /// state through the header's <c>:sortascending</c>/<c>:sortdescending</c> pseudo-classes instead of arrow text.</summary>
    public static readonly BindableProperty<DrawingDataGridColumn, IDrawingDataTemplate?> HeaderTemplateProperty = BindableProperty<DrawingDataGridColumn, IDrawingDataTemplate?>.Create(nameof(HeaderTemplate), null);
    public IDrawingDataTemplate? HeaderTemplate { get => GetValue(HeaderTemplateProperty); set => SetValue(HeaderTemplateProperty, value); }
    /// <summary>Compares whole row items when this column sorts (standard CustomSortComparer); overrides the Binding's value order.</summary>
    public static readonly BindableProperty<DrawingDataGridColumn, System.Collections.IComparer?> CustomSortComparerProperty =
        BindableProperty<DrawingDataGridColumn, System.Collections.IComparer?>.Create(nameof(CustomSortComparer), null);
    public System.Collections.IComparer? CustomSortComparer { get => GetValue(CustomSortComparerProperty); set => SetValue(CustomSortComparerProperty, value); }
    /// <summary>Value written when copying cells to the clipboard (standard ClipboardContentBinding); null copies the displayed Binding text.</summary>
    public static readonly BindableProperty<DrawingDataGridColumn, IDrawingDataGridValueAccessor?> ClipboardContentBindingProperty =
        BindableProperty<DrawingDataGridColumn, IDrawingDataGridValueAccessor?>.Create(nameof(ClipboardContentBinding), null);
    public IDrawingDataGridValueAccessor? ClipboardContentBinding { get => GetValue(ClipboardContentBindingProperty); set => SetValue(ClipboardContentBindingProperty, value); }
    /// <summary>Pointer pressed / released on this column's header (standard HeaderPointerPressed/HeaderPointerReleased).</summary>
    public event EventHandler<MicroSugar.Mxui.Input.PointerEventArgs>? HeaderPointerPressed;
    public event EventHandler<MicroSugar.Mxui.Input.PointerEventArgs>? HeaderPointerReleased;
    internal void RaiseHeaderPointer(object header, MicroSugar.Mxui.Input.PointerEventArgs args, bool pressed) => (pressed ? HeaderPointerPressed : HeaderPointerReleased)?.Invoke(header, args);
    // Weak: a column the application keeps must not keep an abandoned grid's collection (and so the grid) alive.
    private WeakReference<DrawingDataGridColumnCollection>? _owner;
    internal DrawingDataGridColumnCollection? Owner
    {
        get => _owner is not null && _owner.TryGetTarget(out var owner) ? owner : null;
        set
        {
            if (ReferenceEquals(Owner, value)) return;
            _owner = value is null ? null : new(value);
            MarkupOwnerChanged(value?.Grid);
            NotifyOwnerChanged();
        }
    }
    /// <summary>Position among the grid's columns (standard DisplayIndex); -1 when not in a grid. Setting it moves the column.</summary>
    public int DisplayIndex
    {
        get => Owner?.IndexOf(this) ?? -1;
        set
        {
            if (Owner is not { } owner) throw new InvalidOperationException("DisplayIndex requires the column to belong to a grid.");
            if (value < 0 || value >= owner.Count) throw new ArgumentOutOfRangeException(nameof(value));
            var current = owner.IndexOf(this); if (current != value) owner.Move(current, value);
        }
    }
    private DrawingDataGridItemComparerAccessor? _sortAccessor;
    /// <summary>The accessor used for sorting: the custom comparer over items, else the Binding.</summary>
    public IDrawingDataGridValueAccessor? SortAccessor
        => CustomSortComparer is { } comparer ? (_sortAccessor is { } cached && ReferenceEquals(cached.Comparer, comparer) ? cached : _sortAccessor = new(comparer)) : Binding;
    private ObservableCollection<string>? _cellStyleClasses;
    /// <summary>Style classes added to every cell of this column (e.g. <c>numeric</c>), so a page or theme styles the
    /// column with <c>DrawingDataGridCell.numeric</c>. Class names are validated when cells apply them.</summary>
    public ObservableCollection<string> CellStyleClasses
    {
        get
        {
            if (_cellStyleClasses is not null) return _cellStyleClasses;
            _cellStyleClasses = new();
            _cellStyleClasses.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(CellStyleClasses));
            return _cellStyleClasses;
        }
    }
    /// <summary>The current class names without allocating a collection for columns that never use them.</summary>
    internal IReadOnlyList<string> CellStyleClassesOrEmpty => (IReadOnlyList<string>?)_cellStyleClasses ?? Array.Empty<string>();
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
/// <summary>Text column with optional cell font and foreground (null inherits from the grid).</summary>
public sealed class DrawingDataGridTextColumn : DrawingDataGridColumn
{
    public static readonly BindableProperty<DrawingDataGridTextColumn, Typography.FontFamily?> FontFamilyProperty = BindableProperty<DrawingDataGridTextColumn, Typography.FontFamily?>.Create(nameof(FontFamily), null);
    public static readonly BindableProperty<DrawingDataGridTextColumn, double?> FontSizeProperty =
        BindableProperty<DrawingDataGridTextColumn, double?>.Create(nameof(FontSize), null, validateValue: static (_, v) => v is null || v > 0 && !double.IsInfinity(v.Value));
    public static readonly BindableProperty<DrawingDataGridTextColumn, Typography.FontWeight?> FontWeightProperty = BindableProperty<DrawingDataGridTextColumn, Typography.FontWeight?>.Create(nameof(FontWeight), null);
    public static readonly BindableProperty<DrawingDataGridTextColumn, Typography.FontStyle?> FontStyleProperty = BindableProperty<DrawingDataGridTextColumn, Typography.FontStyle?>.Create(nameof(FontStyle), null);
    public static readonly BindableProperty<DrawingDataGridTextColumn, Typography.FontStretch?> FontStretchProperty = BindableProperty<DrawingDataGridTextColumn, Typography.FontStretch?>.Create(nameof(FontStretch), null);
    public static readonly BindableProperty<DrawingDataGridTextColumn, Media.Brush?> ForegroundProperty = BindableProperty<DrawingDataGridTextColumn, Media.Brush?>.Create(nameof(Foreground), null);
    public Typography.FontFamily? FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double? FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public Typography.FontWeight? FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public Typography.FontStyle? FontStyle { get => GetValue(FontStyleProperty); set => SetValue(FontStyleProperty, value); }
    public Typography.FontStretch? FontStretch { get => GetValue(FontStretchProperty); set => SetValue(FontStretchProperty, value); }
    public Media.Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
}
public sealed class DrawingDataGridTemplateColumn : DrawingDataGridColumn { }

/// <summary>Declarations can be changed/reordered incrementally; duplicate occurrences are invalid.</summary>
public sealed class DrawingDataGridColumnCollection : ObservableCollection<DrawingDataGridColumn>
{
    /// <summary>The grid that owns this collection (set by the grid); columns report it as DataGrid.</summary>
    internal IDrawingDataGrid? Grid { get; set; }
    // Columns track their collection for DisplayIndex; index changes are published to the affected columns.
    protected override void OnCollectionChanged(System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        foreach (var column in Items) column.Owner = this;
        if (e.OldItems is not null && e.Action != System.Collections.Specialized.NotifyCollectionChangedAction.Move)
            foreach (DrawingDataGridColumn column in e.OldItems) if (!Contains(column) && ReferenceEquals(column.Owner, this)) { column.Owner = null; column.RaisePropertyChanged(nameof(DrawingDataGridColumn.DisplayIndex)); }
        base.OnCollectionChanged(e);
        foreach (var column in Items) column.RaisePropertyChanged(nameof(DrawingDataGridColumn.DisplayIndex));
    }
    protected override void ClearItems()
    {
        var removed = Items.ToArray(); base.ClearItems();
        foreach (var column in removed) if (ReferenceEquals(column.Owner, this)) { column.Owner = null; column.RaisePropertyChanged(nameof(DrawingDataGridColumn.DisplayIndex)); }
    }
    protected override void InsertItem(int index, DrawingDataGridColumn item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); if (Contains(item)) throw new InvalidOperationException("A column can occur only once."); base.InsertItem(index, item); }
    protected override void SetItem(int index, DrawingDataGridColumn item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); if (!ReferenceEquals(this[index], item) && Contains(item)) throw new InvalidOperationException("A column can occur only once."); base.SetItem(index, item); }
}

/// <summary>Sort key that is the row item itself, ordered by a column's CustomSortComparer.</summary>
internal sealed class DrawingDataGridItemComparerAccessor(System.Collections.IComparer comparer) : IDrawingDataGridValueAccessor
{
    public System.Collections.IComparer Comparer { get; } = comparer;
    public string? PropertyName => null;
    public bool CanWrite => false;
    public object? Read(object? item) => item;
    public int Compare(object? left, object? right) => Comparer.Compare(left, right);
    public string Format(object? value, string? format, System.Globalization.CultureInfo culture) => value?.ToString() ?? "";
    public bool TryWrite(object? item, string text, System.Globalization.CultureInfo culture, out string? error) { error = "Read only."; return false; }
}
