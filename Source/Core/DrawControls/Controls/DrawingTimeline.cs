using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless, observable event history. Data and templates remain independent of any theme.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ItemsPresenter", typeof(IDrawingTimelinePresenter), DrawingTemplatePartRequirement.Required)]
public class DrawingTimeline : DrawingTemplatedControl, IDrawingTimeline, IDrawingSemanticElement
{
    public static readonly BindableProperty<DrawingTimeline, IEnumerable?> ItemsSourceProperty = BindableProperty<DrawingTimeline, IEnumerable?>.Create(nameof(ItemsSource), null, propertyChanged: static (control, _, _) => control.ChangeSource(), options: BindablePropertyOptions.AffectsMeasure);
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public static readonly BindableProperty<DrawingTimeline, Func<object?, DrawingTimelineInfo>?> ItemSelectorProperty = BindableProperty<DrawingTimeline, Func<object?, DrawingTimelineInfo>?>.Create(nameof(ItemSelector), null, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public Func<object?, DrawingTimelineInfo>? ItemSelector { get => GetValue(ItemSelectorProperty); set => SetValue(ItemSelectorProperty, value); }
    public static readonly BindableProperty<DrawingTimeline, IDrawingDataTemplate?> ItemTemplateProperty = BindableProperty<DrawingTimeline, IDrawingDataTemplate?>.Create(nameof(ItemTemplate), null, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public static readonly BindableProperty<DrawingTimeline, IDrawingDataTemplate?> TitleTemplateProperty = BindableProperty<DrawingTimeline, IDrawingDataTemplate?>.Create(nameof(TitleTemplate), null, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? TitleTemplate { get => GetValue(TitleTemplateProperty); set => SetValue(TitleTemplateProperty, value); }
    public static readonly BindableProperty<DrawingTimeline, IDrawingDataTemplate?> IconTemplateProperty = BindableProperty<DrawingTimeline, IDrawingDataTemplate?>.Create(nameof(IconTemplate), null, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? IconTemplate { get => GetValue(IconTemplateProperty); set => SetValue(IconTemplateProperty, value); }
    public static readonly BindableProperty<DrawingTimeline, Orientation> OrientationProperty = BindableProperty<DrawingTimeline, Orientation>.Create(nameof(Orientation), Orientation.Vertical, validateValue: static (_, value) => value is Orientation.Horizontal or Orientation.Vertical, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public static readonly BindableProperty<DrawingTimeline, TimelineMode> ModeProperty = BindableProperty<DrawingTimeline, TimelineMode>.Create(nameof(Mode), TimelineMode.Start, validateValue: static (_, value) => value >= TimelineMode.Start && value <= TimelineMode.Alternate, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public TimelineMode Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public static readonly BindableProperty<DrawingTimeline, TimelineVariant> VariantProperty = BindableProperty<DrawingTimeline, TimelineVariant>.Create(nameof(Variant), TimelineVariant.Outlined, validateValue: static (_, value) => value is TimelineVariant.Outlined or TimelineVariant.Filled, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsRender);
    public TimelineVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public static readonly BindableProperty<DrawingTimeline, bool> IsReversedProperty = BindableProperty<DrawingTimeline, bool>.Create(nameof(IsReversed), false, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public bool IsReversed { get => GetValue(IsReversedProperty); set => SetValue(IsReversedProperty, value); }
    public static readonly BindableProperty<DrawingTimeline, double> TitleWidthProperty = BindableProperty<DrawingTimeline, double>.Create(nameof(TitleWidth), 0d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public double TitleWidth { get => GetValue(TitleWidthProperty); set => SetValue(TitleWidthProperty, value); }
    public static readonly BindableProperty<DrawingTimeline, string?> AutomationNameProperty = BindableProperty<DrawingTimeline, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    private object?[] _items = Array.Empty<object?>();
    private DrawingTimelineState[] _states = Array.Empty<DrawingTimelineState>();
    private INotifyCollectionChanged? _source;
    private IDisposable? _sourceSubscription;
    private readonly HashSet<INotifyPropertyChanged> _observed = new(ReferenceComparer.Instance);
    private readonly Dictionary<INotifyPropertyChanged, IDisposable> _modelSubscriptions = new(ReferenceComparer.Instance);
    private IDrawingTimelinePresenter? _presenter;
    private DrawingPresenterAttachment? _attachment;
    private bool _refreshing, _pending;
    private int _version;
    private void ChangeSource()
    {
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        _source = ItemsSource as INotifyCollectionChanged;
        if (_source is not null) _sourceSubscription = new DrawingWeakCollectionSubscription<DrawingTimeline>(_source, this, static (owner, sender, args) => owner.SourceChanged(sender, args));
        RefreshItems();
    }
    private void SourceChanged(object? sender, NotifyCollectionChangedEventArgs e)
    { if (ReferenceEquals(sender, _source)) RefreshItems(); }
    public void RefreshItems()
    {
        if (IsDisposed) return;
        _version++; _items = ItemsSource?.Cast<object?>().ToArray() ?? Array.Empty<object?>();
        var next = new HashSet<INotifyPropertyChanged>(_items.OfType<INotifyPropertyChanged>(), ReferenceComparer.Instance);
        foreach (var old in _observed.Where(item => !next.Contains(item)).ToArray()) { _modelSubscriptions[old].Dispose(); _modelSubscriptions.Remove(old); _observed.Remove(old); }
        foreach (var item in next) if (_observed.Add(item)) _modelSubscriptions.Add(item, new DrawingWeakPropertySubscription<DrawingTimeline>(item, this, static (owner, sender, args, _) => owner.ItemChanged(sender, args)));
        RefreshState();
    }
    private void ItemChanged(object? sender, PropertyChangedEventArgs e) => RefreshState();
    private DrawingTimelineInfo Describe(object? item) => ItemSelector?.Invoke(item) ??
        (item is DrawingTimelineEntry entry ? entry.Describe() : item as DrawingTimelineInfo ?? new DrawingTimelineInfo(item));
    private void RefreshState()
    {
        if (IsDisposed || _items is null) return;
        if (_refreshing) { _pending = true; return; }
        _refreshing = true;
        try
        {
            using var update = DrawingUpdates.Begin(this);
            using var styles = DrawingStyles.BeginUpdate();
            var passes = 0;
            do
            {
                if (++passes > 16) throw new InvalidOperationException("Timeline state did not settle.");
                _pending = false; var version = _version; var items = _items;
                var info = items.Select(Describe).ToArray();
                if (IsDisposed) break;
                if (version != _version || _pending) { _pending = true; continue; }
                var split = Mode == TimelineMode.Alternate || TitleTemplate is not null || info.Any(value => !string.IsNullOrEmpty(value.Title)) ||
                    info.Any(value => value.Placement is { } side && side != (Mode == TimelineMode.End ? TimelinePlacement.End : TimelinePlacement.Start));
                var states = new DrawingTimelineState[items.Length];
                for (var display = 0; display < items.Length; display++)
                {
                    var source = IsReversed ? items.Length - display - 1 : display;
                    var side = info[source].Placement ?? (Mode == TimelineMode.End || Mode == TimelineMode.Alternate && display % 2 == 1 ? TimelinePlacement.End : TimelinePlacement.Start);
                    states[display] = new(items[source], info[source], source, display, side, display == items.Length - 1, split);
                }
                _states = states; _presenter?.Synchronize();
            } while (_pending && !IsDisposed);
        }
        finally { _refreshing = false; }
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _presenter = e.NameScope.Find<IDrawingTimelinePresenter>("PART_ItemsPresenter");
        if (_presenter is { } presenter)
        {
            var context = new PresentationContext(this);
            _attachment = DrawingPresenterAttachment.Attach(this, presenter,
                () => { if (ReferenceEquals(_presenter, presenter)) _presenter = null; context.Dispose(); }, () => presenter.Attach(context));
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { _presenter = null; var attachment = _attachment; _attachment = null; try { attachment?.Dispose(); } finally { base.OnTemplateRemoving(e); } }
    private sealed class PresentationContext(DrawingTimeline owner) : IDrawingTimelinePresentationContext, IDisposable
    {
        private DrawingTimeline? _owner = owner;
        public bool IsActive => _owner is { IsDisposed: false };
        public IDrawingTimeline Owner => _owner ?? throw new ObjectDisposedException(nameof(PresentationContext));
        public int Count => IsActive ? _owner!._states.Length : 0;
        public DrawingTimelineState GetState(int displayIndex) => IsActive ? _owner!._states[displayIndex] : throw new ObjectDisposedException(nameof(PresentationContext));
        public void Dispose() => _owner = null;
    }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.List;
    public string? SemanticName => AutomationName;
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => false;
    protected override void OnDispose()
    {
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        foreach (var subscription in _modelSubscriptions.Values) subscription.Dispose(); _modelSubscriptions.Clear();
        _observed.Clear(); _source = null; _items = Array.Empty<object?>(); _states = Array.Empty<DrawingTimelineState>(); base.OnDispose();
    }
    private sealed class ReferenceComparer : IEqualityComparer<INotifyPropertyChanged>
    {
        public static readonly ReferenceComparer Instance = new();
        public bool Equals(INotifyPropertyChanged? x, INotifyPropertyChanged? y) => ReferenceEquals(x, y);
        public int GetHashCode(INotifyPropertyChanged value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
}
