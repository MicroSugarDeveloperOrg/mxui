using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-owned embedded/fullscreen placement and loading veil. Business state stays on DrawingSpin.</summary>
public sealed class AntDesignSpinLayout : DrawingPanel
{
    public static readonly BindableProperty<AntDesignSpinLayout, Brush?> MaskBrushProperty = BindableProperty<AntDesignSpinLayout, Brush?>.Create(nameof(MaskBrush), null);
    public Brush? MaskBrush { get => GetValue(MaskBrushProperty); set => SetValue(MaskBrushProperty, value); }
    private readonly object _appearance = new();
    private DrawingSpin? _owner;
    private DrawingBorder? _content;
    private DrawingStack? _loading;
    private LoadingOverlay? _overlay;
    private CenteredHost? _host;
    private readonly List<INotifyPropertyChanged> _ancestors = new();
    private bool _unloaded, _updating;
    private bool _cleanupRegistered, _retired;
    public bool IsFullscreenOpen => _overlay?.IsOpen == true;
    public AntDesignSpinLayout()
    {
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        if (_updating) return;
        var owner = IsDisposed || _unloaded || _retired ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingSpin;
        // Candidate and retiring templates cannot open popups or contribute to the live owner.
        if (owner is not null && (owner.IsDisposed || !ReferenceEquals(owner.TemplateRoot, this))) owner = null;
        if (!ReferenceEquals(owner, _owner))
        { Disconnect(); _owner = owner; if (owner is not null) owner.PropertyChanged += Changed; }
        _content ??= Children.OfType<DrawingBorder>().FirstOrDefault();
        _loading ??= Children.OfType<DrawingStack>().FirstOrDefault();
        WatchAncestors();
        if (!_cleanupRegistered && owner is not null && ReferenceEquals(owner.TemplateRoot, this))
        { _cleanupRegistered = true; owner.RegisterTemplateCleanup(new Cleanup(this)); }
        Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DrawingSpin.IsActive) or nameof(DrawingSpin.IsFullscreen) or nameof(DrawingSpin.IsVisible) or nameof(DrawingSpin.Content) or nameof(DrawingSpin.ContentTemplate)
            or nameof(DrawingSpin.Indicator) or nameof(DrawingSpin.IndicatorTemplate) or nameof(DrawingSpin.Description) or nameof(DrawingSpin.DescriptionTemplate)) Update();
    }
    private void WatchAncestors()
    {
        var next = new List<INotifyPropertyChanged>();
        if (_owner is not null)
            for (var node = _owner.VisualParent; node is not null; node = node.VisualParent)
                if (node is INotifyPropertyChanged changes) next.Add(changes);
        if (next.Count == _ancestors.Count && next.Where((node, i) => !ReferenceEquals(node, _ancestors[i])).Any() == false) return;
        foreach (var node in _ancestors) node.PropertyChanged -= AncestorChanged;
        _ancestors.Clear(); _ancestors.AddRange(next);
        foreach (var node in _ancestors) node.PropertyChanged += AncestorChanged;
    }
    private void AncestorChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName is null or "" or nameof(IsVisible)) Update(); }
    private static bool Has(object? value, IDrawingDataTemplate? template) => template is not null || value is not null and not "";
    private void Update()
    {
        if (_updating || _owner is not { IsDisposed: false } owner || _content is null || _loading is null) return;
        _updating = true;
        try
        {
            var hasContent = Has(owner.Content, owner.ContentTemplate);
            Set(_content, IsVisibleProperty, hasContent);
            Set(_content, IsEnabledProperty, !owner.IsActive);
            Set(_content, OpacityProperty, owner.IsActive ? .5 : 1d);
            Set(_loading, IsVisibleProperty, owner.IsActive);
            var custom = Has(owner.Indicator, owner.IndicatorTemplate);
            var firstSlot = true;
            foreach (var child in _loading.Children)
            {
                if (child is AntDesignSpinIndicator indicator) Set(indicator, IsVisibleProperty, !custom);
                if (child is DrawingSpinPresenter presenter)
                { Set(presenter, IsVisibleProperty, firstSlot ? custom : Has(owner.Description, owner.DescriptionTemplate)); firstSlot = false; }
            }
            if (owner.IsFullscreen && owner.IsActive && !_unloaded && VisualRoot is IDrawingPopupHost && VisibleAncestry()) OpenFullscreen(owner);
            else CloseFullscreen();
        }
        finally { _updating = false; }
    }
    private bool VisibleAncestry()
    { for (IDrawingElement? node = this; node is not null; node = node.VisualParent) if (!node.IsVisible || node.IsDisposed) return false; return true; }
    private void Set<T>(DrawingElement element, BindableProperty property, T value)
    { if (!Equals(element.GetValue(property), value)) element.SetValueFromProvider(property, value, BindableValuePriority.StyleTrigger, _appearance); }
    private void OpenFullscreen(DrawingSpin owner)
    {
        if (_loading is null || _overlay?.IsOpen == true) return;
        _host ??= new CenteredHost();
        _overlay ??= new LoadingOverlay { Theme = null, IsLightDismissEnabled = false, IsCloseButtonVisible = false,
            Template = new DrawingControlTemplate(_ => new DrawingContentPresenter { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch },
                context => context.RegisterName("PART_ContentPresenter", context.Root)), Content = _host };
        _overlay.MaskBrush = MaskBrush;
        if (!ReferenceEquals(_loading.VisualParent, _host))
        { Children.Remove(_loading); _host.Children.Add(_loading); }
        // Fullscreen is scoped to the scene, including when the application's busy region is disabled.
        if (!_overlay.Show(VisualRoot!)) { _host.Children.Remove(_loading); Children.Add(_loading); }
    }
    private void CloseFullscreen()
    {
        _overlay?.CloseImmediately(true);
        if (_host is not null && _loading is not null && _host.Children.Contains(_loading))
        {
            _host.Children.Remove(_loading);
            if (!IsDisposed && !_loading.IsDisposed) Children.Add(_loading);
        }
    }
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); var owner = _owner;
        if (_content is null || _loading is null || owner is null) return Size.Zero;
        var width = 0d; var height = 0d;
        if (_content.IsVisible)
        { _content.Measure(constraint.Width, constraint.Height); width = _content.DesiredSize.Width; height = _content.DesiredSize.Height; }
        if (_loading.IsVisible && !owner.IsFullscreen)
        { _loading.Measure(constraint.Width, constraint.Height); width = Math.Max(width, _loading.DesiredSize.Width); height = Math.Max(height, _loading.DesiredSize.Height); }
        return new Size(Math.Min(constraint.Width, width), Math.Min(constraint.Height, height));
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_content?.IsVisible == true) _content.Arrange(new Rect(0, 0, size.Width, size.Height));
        if (_loading is { IsVisible: true } loading && ReferenceEquals(loading.VisualParent, this))
        {
            loading.Measure(size.Width, size.Height); var desired = loading.DesiredSize;
            loading.Arrange(new Rect(Math.Max(0, (size.Width - desired.Width) / 2), Math.Max(0, (size.Height - desired.Height) / 2), Math.Min(size.Width, desired.Width), Math.Min(size.Height, desired.Height)));
        }
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == MaskBrushProperty && _overlay is not null) _overlay.MaskBrush = MaskBrush; }
    private void Disconnect()
    {
        var updating = _updating; _updating = true;
        try
        {
            if (_owner is not null) _owner.PropertyChanged -= Changed;
            foreach (var node in _ancestors) node.PropertyChanged -= AncestorChanged;
            _ancestors.Clear();
            _owner = null; CloseFullscreen();
            if (_content is { IsDisposed: false } content)
            { content.ClearValueFromProvider(IsVisibleProperty, _appearance); content.ClearValueFromProvider(IsEnabledProperty, _appearance); content.ClearValueFromProvider(OpacityProperty, _appearance); }
            if (_loading is { IsDisposed: false } loading)
            {
                loading.ClearValueFromProvider(IsVisibleProperty, _appearance);
                foreach (var child in loading.Children.OfType<DrawingElement>()) if (!child.IsDisposed) child.ClearValueFromProvider(IsVisibleProperty, _appearance);
            }
        }
        finally { _updating = updating; }
    }
    protected override void OnReleaseDrawingResources() { Disconnect(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose()
    { Disconnect(); _overlay?.Dispose(); _overlay = null; _host?.Dispose(); _host = null; base.OnDispose(); }
    private sealed class LoadingOverlay : DrawingOverlayPopup
    {
        public LoadingOverlay() { Focusable = true; }
        protected override void FocusInitial() => Focus();
        public override Rect PlaceInViewport(Size viewport, double stackOffset) => new(0, 0, viewport.Width, viewport.Height);
        public override bool DismissFromKey(KeyEventArgs args)
        { if (args.Key == Key.Escape) { args.Handled = true; return true; } return base.DismissFromKey(args); }
    }
    private sealed class Cleanup(AntDesignSpinLayout owner) : IDisposable
    { public void Dispose() { owner._retired = true; owner.Disconnect(); } }
    private sealed class CenteredHost : DrawingPanel
    {
        public CenteredHost() : base(DrawingChildRelationship.Visual) { }
        protected override Size MeasureOverride(Size constraint)
        {
            if (Children.Count == 0) return Size.Zero;
            Children[0].Measure(constraint.Width, constraint.Height);
            return Children[0].DesiredSize;
        }
        protected override void ArrangeOverride(Size size)
        {
            if (Children.Count == 0) return; var child = Children[0]; child.Measure(size.Width, size.Height); var d = child.DesiredSize;
            child.Arrange(new Rect(Math.Max(0, (size.Width - d.Width) / 2), Math.Max(0, (size.Height - d.Height) / 2), Math.Min(size.Width, d.Width), Math.Min(size.Height, d.Height)));
        }
    }
}
