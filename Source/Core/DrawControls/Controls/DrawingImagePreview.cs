using System.Collections.Specialized;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using System.Windows.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed class DrawingImagePreviewItem
{
    public DrawingImagePreviewItem(ImageSource source, string? alternativeText = null, ImageSource? previewSource = null, ImageSource? fallbackSource = null)
    { Source = source ?? throw new ArgumentNullException(nameof(source)); AlternativeText = alternativeText; PreviewSource = previewSource; FallbackSource = fallbackSource; }
    public ImageSource Source { get; }
    public string? AlternativeText { get; }
    public ImageSource? PreviewSource { get; }
    public ImageSource? FallbackSource { get; }
}
public interface IDrawingImagePreviewContext
{
    bool IsActive { get; }
    ImageSource? Source { get; }
    ImageSource? FallbackSource { get; }
    string? AlternativeText { get; }
    IDrawingImageSourceLoader? SourceLoader { get; }
    double Scale { get; }
    int Rotation { get; }
    bool FlipX { get; }
    bool FlipY { get; }
    Point Offset { get; }
    bool CanMove { get; }
    bool CanWheelZoom { get; }
    bool CanDismissBackdrop { get; }
    void PanTo(Point offset);
    void Zoom(double factor);
    void DismissBackdrop();
}
public interface IDrawingImagePreviewPresenter : IDrawingElement
{ IDisposable Attach(IDrawingImagePreviewContext context); void Synchronize(); }

/// <summary>Scene-local, lookless single/group image preview with bindable navigation and transforms.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_Viewport", typeof(IDrawingImagePreviewPresenter), DrawingTemplatePartRequirement.Optional)]
public class DrawingImagePreview : DrawingOverlayPopup
{
    public static readonly BindableProperty<DrawingImagePreview, bool> IsBackdropDismissEnabledProperty = BindableProperty<DrawingImagePreview, bool>.Create(nameof(IsBackdropDismissEnabled), true);
    public bool IsBackdropDismissEnabled { get => GetValue(IsBackdropDismissEnabledProperty); set => SetValue(IsBackdropDismissEnabledProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, System.Collections.IEnumerable?> ItemsSourceProperty = BindableProperty<DrawingImagePreview, System.Collections.IEnumerable?>.Create(nameof(ItemsSource), null, propertyChanged: static (c, _, _) => c.ChangeSource());
    public System.Collections.IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, Func<object?, ImageSource?>?> SourceSelectorProperty = BindableProperty<DrawingImagePreview, Func<object?, ImageSource?>?>.Create(nameof(SourceSelector), null, propertyChanged: static (c, _, _) => c.Rebuild());
    public Func<object?, ImageSource?>? SourceSelector { get => GetValue(SourceSelectorProperty); set => SetValue(SourceSelectorProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, Func<object?, ImageSource?>?> PreviewSourceSelectorProperty = BindableProperty<DrawingImagePreview, Func<object?, ImageSource?>?>.Create(nameof(PreviewSourceSelector), null, propertyChanged: static (c, _, _) => c.Rebuild());
    public Func<object?, ImageSource?>? PreviewSourceSelector { get => GetValue(PreviewSourceSelectorProperty); set => SetValue(PreviewSourceSelectorProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, Func<object?, string?>?> AlternativeTextSelectorProperty = BindableProperty<DrawingImagePreview, Func<object?, string?>?>.Create(nameof(AlternativeTextSelector), null, propertyChanged: static (c, _, _) => c.Rebuild());
    public Func<object?, string?>? AlternativeTextSelector { get => GetValue(AlternativeTextSelectorProperty); set => SetValue(AlternativeTextSelectorProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, int> SelectedIndexProperty = BindableProperty<DrawingImagePreview, int>.Create(nameof(SelectedIndex), 0, propertyChanged: static (c, _, _) => c.SelectionChanged(), validateValue: static (_, v) => v >= 0, defaultBindingMode: BindingMode.TwoWay);
    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, double> ScaleProperty = BindableProperty<DrawingImagePreview, double>.Create(nameof(Scale), 1d, propertyChanged: static (c, _, _) => c.Synchronize(), validateValue: static (_, v) => DrawingRangeBase.Finite(v) && v >= 1 && v <= 50, defaultBindingMode: BindingMode.TwoWay);
    public double Scale { get => GetValue(ScaleProperty); set => SetValue(ScaleProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, int> RotationProperty = BindableProperty<DrawingImagePreview, int>.Create(nameof(Rotation), 0, propertyChanged: static (c, _, _) => c.Synchronize(), defaultBindingMode: BindingMode.TwoWay);
    public int Rotation { get => GetValue(RotationProperty); set => SetValue(RotationProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, bool> FlipXProperty = BindableProperty<DrawingImagePreview, bool>.Create(nameof(FlipX), false, propertyChanged: static (c, _, _) => c.Synchronize(), defaultBindingMode: BindingMode.TwoWay);
    public bool FlipX { get => GetValue(FlipXProperty); set => SetValue(FlipXProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, bool> FlipYProperty = BindableProperty<DrawingImagePreview, bool>.Create(nameof(FlipY), false, propertyChanged: static (c, _, _) => c.Synchronize(), defaultBindingMode: BindingMode.TwoWay);
    public bool FlipY { get => GetValue(FlipYProperty); set => SetValue(FlipYProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, Point> OffsetProperty = BindableProperty<DrawingImagePreview, Point>.Create(nameof(Offset), Point.Zero, propertyChanged: static (c, _, _) => c.Synchronize(), validateValue: static (_, v) => DrawingRangeBase.Finite(v.X) && DrawingRangeBase.Finite(v.Y), defaultBindingMode: BindingMode.TwoWay);
    public Point Offset { get => GetValue(OffsetProperty); set => SetValue(OffsetProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, bool> IsWheelZoomEnabledProperty = BindableProperty<DrawingImagePreview, bool>.Create(nameof(IsWheelZoomEnabled), true);
    public bool IsWheelZoomEnabled { get => GetValue(IsWheelZoomEnabledProperty); set => SetValue(IsWheelZoomEnabledProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, bool> IsMovableProperty = BindableProperty<DrawingImagePreview, bool>.Create(nameof(IsMovable), true);
    public bool IsMovable { get => GetValue(IsMovableProperty); set => SetValue(IsMovableProperty, value); }
    public static readonly BindableProperty<DrawingImagePreview, IDrawingImageSourceLoader?> SourceLoaderProperty = BindableProperty<DrawingImagePreview, IDrawingImageSourceLoader?>.Create(nameof(SourceLoader), null, propertyChanged: static (c, _, _) => c.Synchronize());
    public IDrawingImageSourceLoader? SourceLoader { get => GetValue(SourceLoaderProperty); set => SetValue(SourceLoaderProperty, value); }

    private static readonly BindablePropertyKey<DrawingImagePreview, string> CaptionKey = BindableProperty<DrawingImagePreview, string>.CreateReadOnly(nameof(Caption), "");
    public static readonly BindableProperty<DrawingImagePreview, string> CaptionProperty = CaptionKey.BindableProperty;
    public string Caption => GetValue(CaptionProperty);
    public IReadOnlyList<DrawingImagePreviewItem> Entries => _entryView;
    private IReadOnlyList<DrawingImagePreviewItem> _entryView = Array.Empty<DrawingImagePreviewItem>();
    private DrawingImagePreviewItem[] _entries = Array.Empty<DrawingImagePreviewItem>();
    private object?[] _items = Array.Empty<object?>();
    private IDisposable? _sourceChanges;
    private readonly Dictionary<INotifyPropertyChanged, IDisposable> _models = new(ModelComparer.Instance);
    private readonly Dictionary<string, Command> _commands = new();
    private IDrawingImagePreviewPresenter? _presenter;
    private DrawingPresenterAttachment? _attachment;
    private bool _rebuilding;
    public DrawingImagePreview()
    {
        IsLightDismissEnabled = false; Focusable = true;
        Opened += (_, _) => { ResetTransform(); Synchronize(); Focus(); };
        Closed += (_, _) => Synchronize();
    }
    private ICommand Action(string key, Action action, Func<bool>? can = null)
    {
        if (!_commands.TryGetValue(key, out var command)) _commands.Add(key, command = new Command(action, () => IsOpen && IsInputEnabled && (can?.Invoke() ?? true)));
        return command;
    }
    public ICommand NextCommand => Action(nameof(NextCommand), () => SelectedIndex++, () => SelectedIndex + 1 < _entries.Length);
    public ICommand PreviousCommand => Action(nameof(PreviousCommand), () => SelectedIndex--, () => SelectedIndex > 0 && _entries.Length > 0);
    public ICommand ZoomInCommand => Action(nameof(ZoomInCommand), () => Zoom(1.5), () => Scale < 50);
    public ICommand ZoomOutCommand => Action(nameof(ZoomOutCommand), () => Zoom(1 / 1.5), () => Scale > 1);
    public ICommand RotateLeftCommand => Action(nameof(RotateLeftCommand), () => Rotation = (Rotation + 270) % 360);
    public ICommand RotateRightCommand => Action(nameof(RotateRightCommand), () => Rotation = (Rotation + 90) % 360);
    public ICommand FlipHorizontalCommand => Action(nameof(FlipHorizontalCommand), () => FlipX = !FlipX);
    public ICommand FlipVerticalCommand => Action(nameof(FlipVerticalCommand), () => FlipY = !FlipY);
    public ICommand ResetCommand => Action(nameof(ResetCommand), ResetTransform);
    public void Zoom(double factor)
    { if (!IsInputEnabled || !DrawingRangeBase.Finite(factor) || factor <= 0) return; Scale = Math.Max(1, Math.Min(50, Scale * factor)); if (Scale == 1) Offset = Point.Zero; }
    public void ResetTransform() { Scale = 1; Rotation = 0; FlipX = false; FlipY = false; Offset = Point.Zero; }
    private void ChangeSource()
    {
        _sourceChanges?.Dispose(); _sourceChanges = null;
        if (ItemsSource is INotifyCollectionChanged changes) _sourceChanges = new DrawingWeakCollectionSubscription<DrawingImagePreview>(changes, this, static (c, _, _) => c.Rebuild());
        Rebuild();
    }
    private ImageSource? SourceOf(object? item) => SourceSelector?.Invoke(item) ?? (item as DrawingImagePreviewItem)?.Source ?? item as ImageSource;
    private void Rebuild()
    {
        if (IsDisposed || _rebuilding || _models is null) return;
        _rebuilding = true;
        try
        {
            var previous = SelectedIndex < _items.Length ? _items[SelectedIndex] : null;
            var items = ItemsSource?.Cast<object?>().Where(item => SourceOf(item) is not null).ToArray() ?? Array.Empty<object?>();
            var next = new HashSet<INotifyPropertyChanged>(items.OfType<INotifyPropertyChanged>(), ModelComparer.Instance);
            foreach (var old in _models.Keys.Where(m => !next.Contains(m)).ToArray()) { _models[old].Dispose(); _models.Remove(old); }
            foreach (var model in next) if (!_models.ContainsKey(model)) _models.Add(model, new DrawingWeakPropertySubscription<DrawingImagePreview>(model, this, static (c, _, _, _) => c.Rebuild()));
            _items = items; _entries = items.Select(item => new DrawingImagePreviewItem(SourceOf(item)!,
                AlternativeTextSelector?.Invoke(item) ?? (item as DrawingImagePreviewItem)?.AlternativeText,
                PreviewSourceSelector?.Invoke(item) ?? (item as DrawingImagePreviewItem)?.PreviewSource,
                (item as DrawingImagePreviewItem)?.FallbackSource)).ToArray();
            _entryView = Array.AsReadOnly(_entries);
            var index = previous is null ? -1 : Array.FindIndex(items, item => ReferenceEquals(item, previous));
            SelectedIndex = index >= 0 ? index : Math.Min(SelectedIndex, Math.Max(0, _entries.Length - 1));
            RaisePropertyChanged(nameof(Entries));
            if (_entries.Length == 0 && IsOpen) CloseImmediately();
        }
        finally { _rebuilding = false; }
        SelectionChanged();
    }
    public int FindSource(ImageSource source) => Array.FindIndex(_entries, entry => Equals(entry.Source, source) || Equals(entry.PreviewSource, source));
    private void SelectionChanged()
    { if (_rebuilding) return; if (_entries.Length > 0 && SelectedIndex >= _entries.Length) { SelectedIndex = _entries.Length - 1; return; } ResetTransform(); Synchronize(); }
    private void Synchronize()
    {
        SetValue(CaptionKey, _entries.Length == 0 ? "" : $"{Math.Min(SelectedIndex + 1, _entries.Length)} / {_entries.Length}" +
            (SelectedIndex < _entries.Length && _entries[SelectedIndex].AlternativeText is { Length: > 0 } label ? " · " + label : ""));
        _presenter?.Synchronize();
        foreach (var command in _commands.Values.ToArray()) command.RaiseCanExecuteChanged();
    }
    protected override bool CanPresent => _entries.Length > 0;
    public override Rect PlaceInViewport(Size viewport, double stackOffset) => new(0, 0, viewport.Width, viewport.Height);
    protected override void FocusInitial() => Focus();
    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingImagePreview));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingImagePreview));
    public static readonly RoutedCommand MoveUpCommand = new("MoveUp", typeof(DrawingImagePreview));
    public static readonly RoutedCommand MoveDownCommand = new("MoveDown", typeof(DrawingImagePreview));
    public static readonly RoutedCommand MoveFirstCommand = new("MoveFirst", typeof(DrawingImagePreview));

    static DrawingImagePreview()
    {
        ControlKeyMap.Register<DrawingImagePreview>(
            static (owner, input, target, action) => owner.ApplyPreviewAction(input, action),
            GestureModifiers.None,
            (Key.Left, MoveLeftCommand),
            (Key.Right, MoveRightCommand),
            (Key.Up, MoveUpCommand),
            (Key.Down, MoveDownCommand),
            (Key.Home, MoveFirstCommand));
    }

    private void ApplyPreviewAction(KeyEventArgs input, Key action)
    {
        if (input.IsComposing || input.Handled) return;
        ICommand? command = action switch
        {
            Key.Left => PreviousCommand, Key.Right => NextCommand,
            Key.Up => ZoomInCommand, Key.Down => ZoomOutCommand,
            Key.Home => ResetCommand, _ => null
        };
        if (command is null) return;
        if (command.CanExecute(null)) command.Execute(null);
        input.Handled = true;
    }

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _presenter = e.NameScope.Find<IDrawingImagePreviewPresenter>("PART_Viewport");
        if (_presenter is { } presenter)
        {
            var context = new Context(this);
            _attachment = DrawingPresenterAttachment.Attach(this, presenter, () => { context.Dispose(); _presenter = null; }, () => presenter.Attach(context));
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { _attachment?.Dispose(); _attachment = null; base.OnTemplateRemoving(e); }
    private sealed class Context(DrawingImagePreview owner) : IDrawingImagePreviewContext, IDisposable
    {
        private DrawingImagePreview? _owner = owner;
        public bool IsActive => _owner is { IsDisposed: false };
        private DrawingImagePreviewItem? Entry => IsActive && _owner!.SelectedIndex < _owner._entries.Length ? _owner._entries[_owner.SelectedIndex] : null;
        public ImageSource? Source => Entry?.PreviewSource ?? Entry?.Source;
        public ImageSource? FallbackSource => Entry?.FallbackSource;
        public string? AlternativeText => Entry?.AlternativeText;
        public IDrawingImageSourceLoader? SourceLoader => IsActive ? _owner!.SourceLoader : null;
        public double Scale => IsActive ? _owner!.Scale : 1;
        public int Rotation => IsActive ? _owner!.Rotation : 0;
        public bool FlipX => IsActive && _owner!.FlipX;
        public bool FlipY => IsActive && _owner!.FlipY;
        public Point Offset => IsActive ? _owner!.Offset : Point.Zero;
        public bool CanMove => IsActive && _owner!.IsOpen && _owner.IsMovable && Scale > 1;
        public bool CanWheelZoom => IsActive && _owner!.IsOpen && _owner.IsWheelZoomEnabled;
        public bool CanDismissBackdrop => IsActive && _owner!.IsOpen && _owner.IsBackdropDismissEnabled;
        public void PanTo(Point offset) { if (CanMove) _owner!.Offset = offset; }
        public void Zoom(double factor) { if (CanWheelZoom) _owner!.Zoom(factor); }
        public void DismissBackdrop() { if (CanDismissBackdrop) _owner!.Close(); }
        public void Dispose() => _owner = null;
    }
    protected override void OnDispose()
    {
        _sourceChanges?.Dispose(); _sourceChanges = null; foreach (var subscription in _models.Values) subscription.Dispose(); _models.Clear();
        base.OnDispose();
    }
    private sealed class ModelComparer : IEqualityComparer<INotifyPropertyChanged>
    {
        internal static readonly ModelComparer Instance = new();
        public bool Equals(INotifyPropertyChanged? x, INotifyPropertyChanged? y) => ReferenceEquals(x, y);
        public int GetHashCode(INotifyPropertyChanged value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
}

