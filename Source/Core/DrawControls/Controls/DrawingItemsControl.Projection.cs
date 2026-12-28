using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingItemsControl : IDrawingChildIndexProvider
{
    private event EventHandler? PositionsChanged;
    event EventHandler? IDrawingCollectionChangeNotifier.ContentsChanged
    {
        add => PositionsChanged += value;
        remove => PositionsChanged -= value;
    }

    int IDrawingChildIndexProvider.GetChildIndex(IDrawingElement child)
    {
        if (child is not DrawingItemContainer container) return -1;
        var position = _containers.IndexOf(container);
        return position < 0 ? -1 : ContainerItemIndex(position);
    }

    bool IDrawingChildIndexProvider.TryGetTotalCount(out int count)
    {
        if (SourceItems is System.Collections.ICollection items)
        {
            count = items.Count;
            return true;
        }
        count = _containers.Count;
        return _realizationIndexes is null && _realizationStart == 0 && _realizationCount == int.MaxValue;
    }

    private static readonly BindablePropertyKey<DrawingElement, int> AlternationIndexKey =
        BindableProperty<DrawingElement, int>.CreateAttachedReadOnly("AlternationIndex", 0);

    /// <summary>Zero-based position within the current alternation cycle of an item container.</summary>
    public static readonly BindableProperty<DrawingElement, int> AlternationIndexProperty = AlternationIndexKey.BindableProperty;

    public static int GetAlternationIndex(DrawingElement container) => container.GetValue(AlternationIndexProperty);

    internal static void UpdateAlternation(DrawingElement container, int index, int count)
    {
        if (container.IsDisposed) return;
        var next = count > 0 && index >= 0 ? index % count : 0;
        if (next == GetAlternationIndex(container)) return;
        if (next == 0) container.ClearValue(AlternationIndexKey);
        else container.SetValue(AlternationIndexKey, next);
    }

    private void UpdateAlternationIndexes(int count)
    {
        for (int i = 0; i < _containers.Count; i++)
            UpdateAlternation(_containers[i], ContainerItemIndex(i), count);
    }

    internal static void CheckProjection(IDrawingDataTemplate? template, DrawingStyleBinding? binding)
    {
        if (template is not null && binding is not null)
            throw new InvalidOperationException("DisplayMemberBinding and ItemTemplate cannot be used together.");
    }

    public static readonly BindableProperty<DrawingItemsControl, DrawingStyleBinding?> DisplayMemberBindingProperty =
        BindableProperty<DrawingItemsControl, DrawingStyleBinding?>.Create(nameof(DisplayMemberBinding), null,
            propertyChanging: static (owner, _, value) => DrawingItemsControl.CheckProjection(owner.ItemTemplate, value),
            propertyChanged: static (owner, _, _) => owner.RefreshItems(),
            options: BindablePropertyOptions.AffectsMeasure);

    /// <summary>Compiled item text path. Mutually exclusive with ItemTemplate.</summary>
    public DrawingStyleBinding? DisplayMemberBinding
    {
        get => GetValue(DisplayMemberBindingProperty);
        set => SetValue(DisplayMemberBindingProperty, value);
    }

    internal IDrawingDataTemplate? EffectiveItemTemplate => ItemTemplate ?? DisplayMemberBinding?.ItemTemplate;

    public static readonly BindableProperty<DrawingItemsControl, int> AlternationCountProperty =
        BindableProperty<DrawingItemsControl, int>.Create(nameof(AlternationCount), 0,
            validateValue: static (_, value) => value >= 0,
            propertyChanged: static (owner, _, value) => owner.UpdateAlternationIndexes(value));

    /// <summary>Container alternation period. Zero disables alternation.</summary>
    public int AlternationCount
    {
        get => GetValue(AlternationCountProperty);
        set => SetValue(AlternationCountProperty, value);
    }
}

public partial class DrawingListBox
{
    public static readonly BindableProperty<DrawingListBox, DrawingStyleBinding?> DisplayMemberBindingProperty =
        BindableProperty<DrawingListBox, DrawingStyleBinding?>.Create(nameof(DisplayMemberBinding), null,
            propertyChanging: static (owner, _, value) => DrawingItemsControl.CheckProjection(owner.ItemTemplate, value),
            propertyChanged: static (owner, _, _) => owner._presenter?.Synchronize(),
            options: BindablePropertyOptions.AffectsMeasure);

    /// <summary>Compiled item text path. Mutually exclusive with ItemTemplate.</summary>
    public DrawingStyleBinding? DisplayMemberBinding
    {
        get => GetValue(DisplayMemberBindingProperty);
        set => SetValue(DisplayMemberBindingProperty, value);
    }

    internal IDrawingDataTemplate? EffectiveItemTemplate => ItemTemplate ?? DisplayMemberBinding?.ItemTemplate;

    public static readonly BindableProperty<DrawingListBox, int> AlternationCountProperty =
        BindableProperty<DrawingListBox, int>.Create(nameof(AlternationCount), 0,
            validateValue: static (_, value) => value >= 0,
            propertyChanged: static (owner, _, value) => owner._presenter?.Synchronize());

    /// <summary>Container alternation period. Zero disables alternation.</summary>
    public int AlternationCount
    {
        get => GetValue(AlternationCountProperty);
        set => SetValue(AlternationCountProperty, value);
    }
}

public partial class DrawingTreeView
{
    public static readonly BindableProperty<DrawingTreeView, DrawingStyleBinding?> DisplayMemberBindingProperty =
        BindableProperty<DrawingTreeView, DrawingStyleBinding?>.Create(nameof(DisplayMemberBinding), null,
            propertyChanging: static (owner, _, value) => DrawingItemsControl.CheckProjection(owner.ItemTemplate, value),
            propertyChanged: static (owner, _, _) => owner.RefreshItems(),
            options: BindablePropertyOptions.AffectsMeasure);

    /// <summary>Compiled item text path. Mutually exclusive with ItemTemplate.</summary>
    public DrawingStyleBinding? DisplayMemberBinding
    {
        get => GetValue(DisplayMemberBindingProperty);
        set => SetValue(DisplayMemberBindingProperty, value);
    }

    internal IDrawingDataTemplate? EffectiveItemTemplate => ItemTemplate ?? DisplayMemberBinding?.ItemTemplate;

    public static readonly BindableProperty<DrawingTreeView, int> AlternationCountProperty =
        BindableProperty<DrawingTreeView, int>.Create(nameof(AlternationCount), 0,
            validateValue: static (_, value) => value >= 0,
            propertyChanged: static (owner, _, value) => owner.RefreshItems());

    /// <summary>Container alternation period. Zero disables alternation.</summary>
    public int AlternationCount
    {
        get => GetValue(AlternationCountProperty);
        set => SetValue(AlternationCountProperty, value);
    }
}
