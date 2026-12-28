using System.Collections;
using System.Collections.Specialized;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTabControl
{
    public static readonly BindableProperty<DrawingTabControl, bool> IsTabCloseEnabledProperty =
        BindableProperty<DrawingTabControl, bool>.Create(nameof(IsTabCloseEnabled), false, propertyChanged: static (c, _, _) => c._strip?.SynchronizeCloseButtons());
    public static readonly BindableProperty<DrawingTabControl, bool> IsTabReorderEnabledProperty =
        BindableProperty<DrawingTabControl, bool>.Create(nameof(IsTabReorderEnabled), false);
    public bool IsTabCloseEnabled { get => GetValue(IsTabCloseEnabledProperty); set => SetValue(IsTabCloseEnabledProperty, value); }
    public bool IsTabReorderEnabled { get => GetValue(IsTabReorderEnabledProperty); set => SetValue(IsTabReorderEnabledProperty, value); }
    public double HeaderScrollOffset => _strip?.ScrollOffset ?? 0;
    public void ScrollHeaders(double delta) => _strip?.ScrollBy(delta);
    public event EventHandler<DrawingTabClosingEventArgs>? TabClosing;
    public event EventHandler? TabsReordered;
    private bool _tabMutation;
    private IList TabSource => ItemsSource as IList ?? Array.Empty<object>();
    public bool CloseTab(int index)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTabControl));
        var source = TabSource;
        if (_tabMutation || !IsTabCloseEnabled || source.IsReadOnly || source.IsFixedSize || index < 0 || index >= source.Count) return false;
        var args = new DrawingTabClosingEventArgs(source[index], index);
        _tabMutation = true;
        try
        {
            TabClosing?.Invoke(this, args);
            if (args.Cancel || IsDisposed || !ReferenceEquals(source, TabSource) || index >= source.Count || !ReferenceEquals(source[index], args.Item)) return false;
            var selected = SelectedItem; var selectedIndex = SelectedIndex;
            MutateItems(() =>
            {
                source.RemoveAt(index);
                if (source is not INotifyCollectionChanged)
                    _strip?.RecordSourceChange(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, args.Item, index));
            }, () =>
            {
                if (selectedIndex == index)
                {
                    if (source.Count == 0) return -1;
                    return ResolveFallbackSelectionIndex(Math.Min(index, source.Count - 1));
                }
                var mapped = selectedIndex > index ? selectedIndex - 1 : selectedIndex;
                var retained = mapped >= 0 && mapped < source.Count && ReferenceEquals(source[mapped], selected) ? mapped : FindTab(source, selected);
                return retained >= 0 ? retained : source.Count > 0 ? Math.Min(index, source.Count - 1) : -1;
            });
            return true;
        }
        finally { _tabMutation = false; }
    }
    public bool MoveTab(int fromIndex, int toIndex)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTabControl));
        var source = TabSource;
        if (_tabMutation || !IsTabReorderEnabled || source.IsReadOnly || source.IsFixedSize || fromIndex < 0 || fromIndex >= source.Count || toIndex < 0 || toIndex >= source.Count) return false;
        if (fromIndex == toIndex) return true;
        _tabMutation = true;
        try
        {
            var selected = SelectedItem; var selectedIndex = SelectedIndex; var item = source[fromIndex];
            MutateItems(() =>
            {
                source.RemoveAt(fromIndex);
                try { source.Insert(toIndex, item); }
                catch { source.Insert(fromIndex, item); throw; }
                if (source is not INotifyCollectionChanged)
                    _strip?.RecordSourceChange(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, item, toIndex, fromIndex));
            }, () =>
            {
                var mapped = selectedIndex == fromIndex ? toIndex : fromIndex < selectedIndex && selectedIndex <= toIndex ? selectedIndex - 1 :
                    toIndex <= selectedIndex && selectedIndex < fromIndex ? selectedIndex + 1 : selectedIndex;
                return mapped >= 0 && mapped < source.Count && ReferenceEquals(source[mapped], selected) ? mapped : FindTab(source, selected);
            });
        }
        finally { _tabMutation = false; }
        TabsReordered?.Invoke(this, EventArgs.Empty); return true;
    }
    internal int IndexOfTabItem(object? item) => FindTab(TabSource, item);
    private static int FindTab(IList source, object? item)
    { for (var i = 0; i < source.Count; i++) if (ReferenceEquals(source[i], item)) return i; return -1; }
}
