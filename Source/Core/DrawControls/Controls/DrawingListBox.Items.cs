using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Declared items (XAML content), mutually exclusive with ItemsSource as in the standard XAML ItemsControl.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Items))]
public partial class DrawingListBox
{
    private DrawingItemCollection? _declared;
    private ObservableCollection<object?>? _declaredData;

    /// <summary>Items declared on the control. Used when <see cref="ItemsSource"/> is null; setting both throws.</summary>
    public DrawingItemCollection Items
    {
        get
        {
            if (_declared is not null) return _declared;
            _declared = new DrawingItemCollection(() => ItemsSource is not null);
            _declared.CollectionChanged += DeclaredChanged;
            return _declared;
        }
    }

    /// <summary>The source the selector presents: ItemsSource, otherwise the data of the declared items.</summary>
    private IEnumerable? EffectiveSource => ItemsSource ?? (_declared is { Count: > 0 } ? _declaredData : null);

    private object? DeclaredEntry(int index) =>
        ItemsSource is null && _declared is { } declared && index >= 0 && index < declared.Count ? declared[index] : null;

    private void DeclaredChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (IsDisposed) return;
        var data = _declared!.Select(DrawingItemCollection.DataOf).ToList();
        if (_declaredData is null) { _declaredData = new(data); ChangeSource(); return; }
        // Mirror the change so the selector maps selection exactly as for an observed ItemsSource.
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewStartingIndex >= 0:
                for (var i = 0; i < e.NewItems!.Count; i++) _declaredData.Insert(e.NewStartingIndex + i, data[e.NewStartingIndex + i]);
                break;
            case NotifyCollectionChangedAction.Remove when e.OldStartingIndex >= 0:
                for (var i = 0; i < e.OldItems!.Count; i++) _declaredData.RemoveAt(e.OldStartingIndex);
                break;
            default:
                _declaredData.Clear(); foreach (var item in data) _declaredData.Add(item);
                break;
        }
        if (_declared!.Count == 0 || e.Action == NotifyCollectionChangedAction.Add && _declared.Count == e.NewItems!.Count) ChangeSource();
    }

    private static bool ValidateItemsSource(DrawingListBox list, IEnumerable? value) =>
        value is null || list._declared is not { Count: > 0 } ? true
            : throw new InvalidOperationException("ItemsSource cannot be set while Items has entries; use one of them.");

    private void DisposeDeclaredItems()
    {
        if (_declared is null) return;
        _declared.CollectionChanged -= DeclaredChanged;
        // Declared item elements were created for this control (XAML content) and are never attached elsewhere.
        foreach (var entry in _declared) if (entry is DrawingElement { IsDisposed: false, VisualParent: null } element) element.Dispose();
    }
}
