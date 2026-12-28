using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML PipsPager: a compact page indicator. Shows at most MaxVisiblePips pips around the selected page.
/// Optional parts: PART_PreviousButton / PART_NextButton (step the page) and PART_PipsPagerList (a list box whose items
/// are the visible page indices; selecting one selects that page). Pseudo-classes :first-page, :last-page and the
/// orientation (:horizontal / :vertical).
/// </summary>
[DrawingTemplatePart("PART_PreviousButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_NextButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_PipsPagerList", typeof(DrawingListBox), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("first-page", "horizontal", "last-page", "vertical")]
public partial class DrawingPipsPager : DrawingTemplatedControl
{
    public static readonly BindableProperty<DrawingPipsPager, int> NumberOfPagesProperty =
        BindableProperty<DrawingPipsPager, int>.Create(nameof(NumberOfPages), 0, validateValue: static (_, v) => v >= 0,
            propertyChanged: static (p, _, _) => p.Refresh());
    public static readonly BindableProperty<DrawingPipsPager, int> SelectedPageIndexProperty =
        BindableProperty<DrawingPipsPager, int>.Create(nameof(SelectedPageIndex), 0, defaultBindingMode: BindingMode.TwoWay,
            coerceValue: static (p, v) => p.NumberOfPages == 0 ? 0 : Math.Max(0, Math.Min(p.NumberOfPages - 1, v)),
            propertyChanged: static (p, _, _) => p.SelectionChanged());
    public static readonly BindableProperty<DrawingPipsPager, int> MaxVisiblePipsProperty =
        BindableProperty<DrawingPipsPager, int>.Create(nameof(MaxVisiblePips), 5, validateValue: static (_, v) => v > 0,
            propertyChanged: static (p, _, _) => p.Refresh());
    public static readonly BindableProperty<DrawingPipsPager, Orientation> OrientationProperty =
        BindableProperty<DrawingPipsPager, Orientation>.Create(nameof(Orientation), Orientation.Horizontal,
            propertyChanged: static (p, _, _) => p.InvalidateVisual());
    public static readonly BindableProperty<DrawingPipsPager, bool> IsPreviousButtonVisibleProperty =
        BindableProperty<DrawingPipsPager, bool>.Create(nameof(IsPreviousButtonVisible), true);
    public static readonly BindableProperty<DrawingPipsPager, bool> IsNextButtonVisibleProperty =
        BindableProperty<DrawingPipsPager, bool>.Create(nameof(IsNextButtonVisible), true);
    private static readonly BindablePropertyKey<DrawingPipsPager, bool> CanGoPreviousKey = BindableProperty<DrawingPipsPager, bool>.CreateReadOnly(nameof(CanGoPrevious), false);
    private static readonly BindablePropertyKey<DrawingPipsPager, bool> CanGoNextKey = BindableProperty<DrawingPipsPager, bool>.CreateReadOnly(nameof(CanGoNext), false);
    private static readonly BindablePropertyKey<DrawingPipsPager, IReadOnlyList<int>> VisiblePipsKey =
        BindableProperty<DrawingPipsPager, IReadOnlyList<int>>.CreateReadOnly(nameof(VisiblePips), Array.Empty<int>());
    public static readonly BindableProperty<DrawingPipsPager, bool> CanGoPreviousProperty = CanGoPreviousKey.BindableProperty;
    public static readonly BindableProperty<DrawingPipsPager, bool> CanGoNextProperty = CanGoNextKey.BindableProperty;
    public static readonly BindableProperty<DrawingPipsPager, IReadOnlyList<int>> VisiblePipsProperty = VisiblePipsKey.BindableProperty;

    public int NumberOfPages { get => GetValue(NumberOfPagesProperty); set => SetValue(NumberOfPagesProperty, value); }
    public int SelectedPageIndex { get => GetValue(SelectedPageIndexProperty); set => SetValue(SelectedPageIndexProperty, value); }
    public int MaxVisiblePips { get => GetValue(MaxVisiblePipsProperty); set => SetValue(MaxVisiblePipsProperty, value); }
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public bool IsPreviousButtonVisible { get => GetValue(IsPreviousButtonVisibleProperty); set => SetValue(IsPreviousButtonVisibleProperty, value); }
    public bool IsNextButtonVisible { get => GetValue(IsNextButtonVisibleProperty); set => SetValue(IsNextButtonVisibleProperty, value); }
    public bool CanGoPrevious => GetValue(CanGoPreviousProperty);
    public bool CanGoNext => GetValue(CanGoNextProperty);
    /// <summary>The page indices shown as pips (a window of at most MaxVisiblePips around the selection).</summary>
    public IReadOnlyList<int> VisiblePips => GetValue(VisiblePipsProperty);
    public event EventHandler? SelectedPageChanged;

    private DrawingButton? _previous, _next;
    private DrawingListBox? _list;
    private bool _syncingList;
    private int _windowStart;

    public DrawingPipsPager() => Refresh();

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _previous = e.NameScope.Find<DrawingButton>("PART_PreviousButton"); _next = e.NameScope.Find<DrawingButton>("PART_NextButton");
        _list = e.NameScope.Find<DrawingListBox>("PART_PipsPagerList");
        if (_previous is not null) _previous.Click += PreviousClick;
        if (_next is not null) _next.Click += NextClick;
        if (_list is not null) _list.SelectionChanged += ListSelectionChanged;
        ApplyButtonThemes(); SyncList();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        if (_previous is not null) _previous.Click -= PreviousClick;
        if (_next is not null) _next.Click -= NextClick;
        if (_list is not null) _list.SelectionChanged -= ListSelectionChanged;
        _previous = _next = null; _list = null;
        base.OnTemplateRemoving(e);
    }

    /// <summary>Selects the previous page (no effect on the first page).</summary>
    public void GoPrevious() { if (CanGoPrevious) SelectedPageIndex--; }
    /// <summary>Selects the next page (no effect on the last page).</summary>
    public void GoNext() { if (CanGoNext) SelectedPageIndex++; }
    private void PreviousClick(object? sender, EventArgs e) => GoPrevious();
    private void NextClick(object? sender, EventArgs e) => GoNext();

    private void ListSelectionChanged(object? sender, EventArgs e)
    {
        if (_syncingList || _list is null || _list.SelectedIndex < 0) return;
        SelectedPageIndex = _windowStart + _list.SelectedIndex;
    }

    private int _lastSelectedIndex;
    private void SelectionChanged()
    {
        Refresh(); SelectedPageChanged?.Invoke(this, EventArgs.Empty);
        var previous = _lastSelectedIndex; _lastSelectedIndex = SelectedPageIndex;
        if (previous != _lastSelectedIndex) SelectedIndexChanged?.Invoke(this, new PipsPagerSelectedIndexChangedEventArgs(previous, _lastSelectedIndex));
    }
    /// <summary>Standard SelectedIndexChanged with the old and new page index.</summary>
    public event EventHandler<PipsPagerSelectedIndexChangedEventArgs>? SelectedIndexChanged;

    private void Refresh()
    {
        if (IsDisposed) return;
        var count = NumberOfPages; var selected = SelectedPageIndex; var max = MaxVisiblePips;
        var visible = Math.Min(count, max);
        _windowStart = Math.Max(0, Math.Min(count - visible, selected - visible / 2));
        var pips = new int[visible];
        for (var i = 0; i < visible; i++) pips[i] = _windowStart + i;
        if (!VisiblePips.SequenceEqual(pips)) SetValue(VisiblePipsKey, pips);
        SetValue(CanGoPreviousKey, count > 0 && selected > 0);
        SetValue(CanGoNextKey, count > 0 && selected < count - 1);
        if (selected != SelectedPageIndex) return; // coerced again by a page count change
        SyncList();
        InvalidateVisual();
    }

    private void SyncList()
    {
        if (_list is null) return;
        _syncingList = true;
        try
        {
            if (!ReferenceEquals(_list.ItemsSource, VisiblePips)) _list.ItemsSource = VisiblePips;
            _list.SelectedIndex = NumberOfPages == 0 ? -1 : SelectedPageIndex - _windowStart;
        }
        finally { _syncingList = false; }
    }

    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        yield return Orientation == Orientation.Vertical ? "vertical" : "horizontal";
        if (NumberOfPages > 0 && SelectedPageIndex == 0) yield return "first-page";
        if (NumberOfPages > 0 && SelectedPageIndex == NumberOfPages - 1) yield return "last-page";
    }
}

/// <summary>Old and new page index of a <see cref="DrawingPipsPager"/> (standard PipsPagerSelectedIndexChangedEventArgs).</summary>
public sealed class PipsPagerSelectedIndexChangedEventArgs(int oldIndex, int newIndex) : EventArgs
{
    public int OldIndex { get; } = oldIndex;
    public int NewIndex { get; } = newIndex;
}
