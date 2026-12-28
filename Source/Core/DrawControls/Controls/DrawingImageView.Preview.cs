using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using System.Windows.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingImageView
{
    public static readonly BindableProperty<DrawingImageView, bool> IsPreviewEnabledProperty = BindableProperty<DrawingImageView, bool>.Create(nameof(IsPreviewEnabled), false,
        propertyChanged: static (c, _, value) => { if (!value) c.ClosePreview(); else if (c.IsPreviewOpen) c.OpenPreview(); c._openPreview?.RaiseCanExecuteChanged(); });
    public bool IsPreviewEnabled { get => GetValue(IsPreviewEnabledProperty); set => SetValue(IsPreviewEnabledProperty, value); }
    public static readonly BindableProperty<DrawingImageView, bool> IsPreviewOpenProperty = BindableProperty<DrawingImageView, bool>.Create(nameof(IsPreviewOpen), false,
        propertyChanged: static (c, _, value) => { if (value) c.OpenPreview(); else c.ClosePreview(); }, defaultBindingMode: BindingMode.TwoWay);
    public bool IsPreviewOpen { get => GetValue(IsPreviewOpenProperty); set => SetValue(IsPreviewOpenProperty, value); }
    public static readonly BindableProperty<DrawingImageView, ImageSource?> PreviewSourceProperty = BindableProperty<DrawingImageView, ImageSource?>.Create(nameof(PreviewSource), null);
    public ImageSource? PreviewSource { get => GetValue(PreviewSourceProperty); set => SetValue(PreviewSourceProperty, value); }
    public static readonly BindableProperty<DrawingImageView, DrawingImagePreview?> PreviewProperty = BindableProperty<DrawingImageView, DrawingImagePreview?>.Create(nameof(Preview), null,
        propertyChanged: static (c, _, _) => c.ClosePreview());
    public DrawingImagePreview? Preview { get => GetValue(PreviewProperty); set => SetValue(PreviewProperty, value); }
    public static readonly BindableProperty<DrawingImageView, int> PreviewIndexProperty = BindableProperty<DrawingImageView, int>.Create(nameof(PreviewIndex), -1, validateValue: static (_, v) => v >= -1);
    public int PreviewIndex { get => GetValue(PreviewIndexProperty); set => SetValue(PreviewIndexProperty, value); }
    public static readonly BindableProperty<DrawingImageView, ICommand?> PreviewOpeningCommandProperty = BindableProperty<DrawingImageView, ICommand?>.Create(nameof(PreviewOpeningCommand), null,
        propertyChanged: static (c, _, command) => c.ObservePreviewCommand(command));
    public ICommand? PreviewOpeningCommand { get => GetValue(PreviewOpeningCommandProperty); set => SetValue(PreviewOpeningCommandProperty, value); }
    private DrawingImagePreview? _ownPreview, _activePreview;
    private IDisposable? _previewChanges;
    private bool _synchronizingPreview;
    private Command? _openPreview;
    private IDisposable? _previewCommandChanges;
    private void ObservePreviewCommand(ICommand? command)
    {
        _previewCommandChanges?.Dispose(); _previewCommandChanges = null;
        if (command is not null) _previewCommandChanges = new WeakEventSubscription<ICommand, DrawingImageView>(command, this,
            static (source, handler) => source.CanExecuteChanged += handler, static (source, handler) => source.CanExecuteChanged -= handler,
            static (view, _, _) => view._openPreview?.RaiseCanExecuteChanged());
        _openPreview?.RaiseCanExecuteChanged();
    }
    public DrawingImageView() { Loaded += (_, _) => { if (IsPreviewOpen) OpenPreview(); }; Unloaded += (_, _) => ClosePreview(); }
    public ICommand OpenPreviewCommand => _openPreview ??= new Command(() => OpenPreview(), () => CanPreview);
    private bool CanPreview => !IsDisposed && !IsGenerating && IsVisible && IsInputEnabled && IsPreviewEnabled && (PreviewSource ?? Source) is not null && (PreviewOpeningCommand?.CanExecute(Source) ?? true);
    public bool OpenPreview()
    {
        if (_synchronizingPreview) return _activePreview?.IsOpen == true;
        if (!CanPreview || VisualRoot is null) return false;
        _synchronizingPreview = true;
        try
        {
            var preview = Preview ?? (_ownPreview ??= new DrawingImagePreview());
            if (Preview is null) preview.ItemsSource = new[] { new DrawingImagePreviewItem(Source ?? PreviewSource!, AlternativeText, PreviewSource, FallbackSource) };
            var index = PreviewIndex >= 0 ? PreviewIndex : Source is { } source ? preview.FindSource(source) : 0;
            if (index < 0 || index >= preview.Entries.Count) return false;
            preview.SelectedIndex = index;
            if (SourceLoader is not null && Preview is null) preview.SourceLoader = SourceLoader;
            if (!ReferenceEquals(preview, _activePreview))
            {
                _previewChanges?.Dispose(); _activePreview = preview;
                _previewChanges = new DrawingWeakPropertySubscription<DrawingImageView>(preview, this, static (view, _, _, _) => view.SynchronizePreview());
            }
            var opened = preview.Show(this); SetValue(IsPreviewOpenProperty, opened);
            if (opened && PreviewOpeningCommand is { } command && command.CanExecute(Source)) command.Execute(Source);
            return opened;
        }
        finally { _synchronizingPreview = false; }
    }
    private void SynchronizePreview()
    {
        if (_synchronizingPreview) return;
        _synchronizingPreview = true;
        try { SetValue(IsPreviewOpenProperty, _activePreview?.IsOpen == true && ReferenceEquals(_activePreview.PlacementTarget, this)); }
        finally { _synchronizingPreview = false; }
    }
    public void ClosePreview()
    {
        if (_synchronizingPreview) return;
        _synchronizingPreview = true;
        try { if (_activePreview is { } preview && ReferenceEquals(preview.PlacementTarget, this)) preview.CloseImmediately(true); SetValue(IsPreviewOpenProperty, false); }
        finally { _synchronizingPreview = false; }
    }
    /// <summary>Open the focused image's preview (Enter or Space by default).</summary>
    public static readonly RoutedCommand ShowPreviewCommand = new("ShowPreview", typeof(DrawingImageView));
    static DrawingImageView()
    {
        ControlKeyMap.RegisterWithBindings<DrawingImageView>(
            static (image, key, target, _) =>
            {
                if (ReferenceEquals(image, target) && image.IsFocused && !key.IsRepeat) key.Handled = image.OpenPreview();
            }, GestureModifiers.None,
            static () => new[] { new KeyBinding { Gesture = new KeyGesture(Key.Space),
                Command = ShowPreviewCommand, AllowRepeat = true } }, (Key.Return, ShowPreviewCommand));
    }
    protected override void OnEffectiveInputStateChanged()
    { base.OnEffectiveInputStateChanged(); _openPreview?.RaiseCanExecuteChanged(); if (!IsInputEnabled) ClosePreview(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property != SourceProperty && property != PreviewSourceProperty && property != FallbackSourceProperty) return;
        _openPreview?.RaiseCanExecuteChanged();
        if (_activePreview is { IsOpen: true } && ReferenceEquals(_activePreview, _ownPreview))
        { if ((Source ?? PreviewSource) is { } source) _activePreview.ItemsSource = new[] { new DrawingImagePreviewItem(source, AlternativeText, PreviewSource, FallbackSource) }; else ClosePreview(); }
    }
}
