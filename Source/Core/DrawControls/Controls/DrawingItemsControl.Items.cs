using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Declared items (XAML content), mutually exclusive with ItemsSource as in the standard XAML ItemsControl.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Items))]
public partial class DrawingItemsControl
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

    /// <summary>The source that is realized: ItemsSource, otherwise the data of the declared items.</summary>
    protected IEnumerable? SourceItems => ItemsSource ?? (_declared is { Count: > 0 } ? _declaredData : null);

    private void DeclaredChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (IsDisposed) return;
        var wasActive = ItemsSource is null && _declaredData is { Count: > 0 };
        var data = _declared!.Select(DrawingItemCollection.DataOf).ToList();
        _declaredData ??= new();
        if (!wasActive || _declared!.Count == 0)
        {
            _declaredData.Clear(); foreach (var item in data) _declaredData.Add(item);
            ChangeSource();
            return;
        }
        // Mirror incremental changes so realization updates in place, as for an observed ItemsSource.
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
    }

    private static bool ValidateItemsSource(DrawingItemsControl control, IEnumerable? value) =>
        value is null || control._declared is not { Count: > 0 } ? true
            : throw new InvalidOperationException("ItemsSource cannot be set while Items has entries; use one of them.");

    private void DisposeDeclaredItems()
    {
        if (_declared is null) return;
        _declared.CollectionChanged -= DeclaredChanged;
        foreach (var entry in _declared) if (entry is DrawingElement { IsDisposed: false, VisualParent: null } element) element.Dispose();
    }
}
