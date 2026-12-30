using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

public enum SoftKeyboardPresentationMode { Inline, ViewportBottom, Adaptive }

/// <summary>Template-scoped transport for the same keyboard visual. Docking changes
/// only its visual projection; the keyboard, input session and logical resources stay put.</summary>
public class DrawingSoftKeyboardViewportPresenter : DrawingDecorator, IDrawingSoftKeyboardPresenter
{
    public static readonly BindableProperty<DrawingSoftKeyboardViewportPresenter, SoftKeyboardPresentationMode> PresentationModeProperty =
        BindableProperty<DrawingSoftKeyboardViewportPresenter, SoftKeyboardPresentationMode>.Create(nameof(PresentationMode), SoftKeyboardPresentationMode.Inline,
            validateValue: static (_, value) => value is >= SoftKeyboardPresentationMode.Inline and <= SoftKeyboardPresentationMode.Adaptive,
            propertyChanged: static (owner, _, _) => owner.ConfigureSelection(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSoftKeyboardViewportPresenter, double> CompactWidthProperty =
        BindableProperty<DrawingSoftKeyboardViewportPresenter, double>.Create(nameof(CompactWidth), 600,
            validateValue: static (_, value) => DrawingRangeBase.Finite(value) && value > 0,
            propertyChanged: static (owner, _, _) => owner.ConfigureSelection());
    public static readonly BindableProperty<DrawingSoftKeyboardViewportPresenter, double> MaxViewportHeightRatioProperty =
        BindableProperty<DrawingSoftKeyboardViewportPresenter, double>.Create(nameof(MaxViewportHeightRatio), 0.6,
            validateValue: static (_, value) => DrawingRangeBase.Finite(value) && value > 0 && value < 1,
            propertyChanged: static (owner, _, _) => owner._popup?.InvalidateMeasure(), options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindableProperty<DrawingSoftKeyboardViewportPresenter, SoftKeyboardPresentationMode> AutomaticModeProperty =
        BindableProperty<DrawingSoftKeyboardViewportPresenter, SoftKeyboardPresentationMode>.Create("AutomaticKeyboardPresentation", SoftKeyboardPresentationMode.Inline,
            propertyChanged: static (owner, _, _) => owner.SelectionChanged());
    public SoftKeyboardPresentationMode PresentationMode { get => GetValue(PresentationModeProperty); set => SetValue(PresentationModeProperty, value); }
    public double CompactWidth { get => GetValue(CompactWidthProperty); set => SetValue(CompactWidthProperty, value); }
    /// <summary>Maximum fraction of the original scene height occupied by the keyboard.
    /// Taller keyboard content scrolls without reducing the template's key or font sizes.</summary>
    public double MaxViewportHeightRatio { get => GetValue(MaxViewportHeightRatioProperty); set => SetValue(MaxViewportHeightRatioProperty, value); }
    public SoftKeyboardPresentationMode ActualPresentationMode => _context is DrawingSoftKeyboard.Context { IsAutomaticKeyboard: true } ? SoftKeyboardPresentationMode.ViewportBottom : PresentationMode == SoftKeyboardPresentationMode.Adaptive ? GetValue(AutomaticModeProperty) : PresentationMode;
    private IDrawingSoftKeyboardPresentationContext? _context;
    private IDisposable? _presenterLease;
    private ViewportPopup? _popup;
    private DrawingScene? _scene;
    private IWindowEnvironment? _environment;
    private IDisposable? _environmentLease;
    private bool _synchronizing, _refreshPending;

    public DrawingSoftKeyboardViewportPresenter()
    {
        Focusable = false;
        Loaded += (_, _) => Synchronize();
        Unloaded += (_, _) => ReturnInline();
    }
    private void ConfigureSelection()
    {
        if (PresentationMode == SoftKeyboardPresentationMode.Adaptive)
            BindableValueSubscription.ApplyLocal(this, AutomaticModeProperty,
                new AdaptiveValue<SoftKeyboardPresentationMode>(() => SoftKeyboardPresentationMode.Inline,
                    new(new AdaptiveCondition(idiom: AdaptiveIdiom.Phone), () => SoftKeyboardPresentationMode.ViewportBottom),
                    new(new AdaptiveCondition(idiom: AdaptiveIdiom.Tablet), () => SoftKeyboardPresentationMode.ViewportBottom),
                    new(new AdaptiveCondition(maxWidth: CompactWidth), () => SoftKeyboardPresentationMode.ViewportBottom)));
        else ClearValue(AutomaticModeProperty);
        SelectionChanged();
    }
    private void SelectionChanged()
    { RaisePropertyChanged(nameof(ActualPresentationMode)); InvalidateMeasure(); Synchronize(); }
    public IDisposable Attach(IDrawingSoftKeyboardPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (_context is not null) throw new InvalidOperationException("Keyboard viewport presenter is already attached.");
        _context = context;
        try { AttachInner(); context.Changed += Changed; Synchronize(); return new Lease(this, context); }
        catch { Detach(context); throw; }
    }
    private void AttachInner()
    {
        static IDrawingSoftKeyboardPresenter? Find(IDrawingElement? element)
        {
            if (element is IDrawingSoftKeyboardPresenter presenter) return presenter;
            if (element is IDrawingContainer container)
                foreach (var child in container.Children)
                    if (Find(child) is { } found) return found;
            return null;
        }
        var inner = Find(Child) ?? throw new InvalidOperationException("A keyboard viewport presenter needs one nested keyboard presenter.");
        _presenterLease = inner.Attach(_context!);
    }
    private sealed class Lease(DrawingSoftKeyboardViewportPresenter owner, IDrawingSoftKeyboardPresentationContext context) : IDisposable
    { public void Dispose() => owner.Detach(context); }
    private void Detach(IDrawingSoftKeyboardPresentationContext context)
    {
        context.Changed -= Changed;
        if (!ReferenceEquals(_context, context)) return;
        ClearWidth();
        _context = null;
        try { ReturnInline(); } finally { var lease = _presenterLease; _presenterLease = null; lease?.Dispose(); }
    }
    private void Changed(object? sender, SoftKeyboardChangedEventArgs args)
    { if ((args.Change & SoftKeyboardChange.State) != 0) Synchronize(); }
    protected override void OnChildChanging()
    {
        ReturnInline(restore: false);
        var lease = _presenterLease; _presenterLease = null; lease?.Dispose();
        ClearWidth();
        base.OnChildChanging();
    }
    protected override void OnChildChanged()
    { base.OnChildChanged(); if (_context is not null) AttachInner(); Synchronize(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
    {
        ReturnInline();
        _scene?.SetDrawingInputPane(this, null);
        if (_scene is not null) { _scene.WindowChanged -= WindowChanged; _scene.NativeContentOriginChanged -= OriginChanged; _scene.GotFocus -= SceneGotFocus; _scene.RenderSurfaceAttached -= SceneGotFocus; }
        base.OnVisualRootChanged(args); _scene = VisualRoot as DrawingScene;
        if (_scene is not null) { _scene.WindowChanged += WindowChanged; _scene.NativeContentOriginChanged += OriginChanged; _scene.GotFocus += SceneGotFocus; _scene.RenderSurfaceAttached += SceneGotFocus; }
        ReconnectEnvironment(); Synchronize();
    }
    private void WindowChanged(object? sender, EventArgs args) { ReconnectEnvironment(); Synchronize(); }
    private void SceneGotFocus(object? sender, EventArgs args) => Synchronize();
    private void OriginChanged(object? sender, EventArgs args) => _popup?.InvalidateMeasure();
    private void ReconnectEnvironment()
    {
        var source = _scene?.Window?.GetWindowEnvironment();
        if (ReferenceEquals(source, _environment)) return;
        _environmentLease?.Dispose(); _environmentLease = null; _environment = source;
        if (source is not null)
            _environmentLease = new WeakEventSubscription<IWindowEnvironment, DrawingSoftKeyboardViewportPresenter, WindowEnvironmentChangedEventArgs>(source, this,
                static (environment, handler) => environment.Changed += handler,
                static (environment, handler) => environment.Changed -= handler,
                static (owner, _, _) => { owner.Synchronize(); owner._popup?.InvalidateMeasure(); });
    }
    private bool CanDock => _context is { IsActive: true } && Child is { IsDisposed: false } &&
        IsPresentationLoaded && !IsPresentationSuspended && VisualRoot is DrawingScene;
    private void Synchronize()
    {
        if (_synchronizing) { _refreshPending = true; return; }
        if (IsDisposed) return;
        _synchronizing = true;
        try
        {
            do
            {
                _refreshPending = false;
                if (ActualPresentationMode != SoftKeyboardPresentationMode.ViewportBottom || !CanDock) { ReturnInline(); continue; }
                if (_environment?.Current.IsInputPaneVisible == true || _context is DrawingSoftKeyboard.Context { CanPresent: false })
                {
                    // The native pane already owns this observed viewport. Do
                    // not stack another keyboard or apply its occlusion twice.
                    ReturnInline(restore: false); Present(null); continue;
                }
                if (_popup is null)
                {
                    _popup = new ViewportPopup(this);
                    LogicalOnlyChildren.Add(_popup);
                    _popup.PlacementTarget = this;
                }
                if (!ReferenceEquals(_popup.ProjectedContent, Child))
                { Present(null); _popup.Project(Child); }
                _popup.PlacementTarget = _context is DrawingSoftKeyboard.Context { IsAutomaticKeyboard: true, InputTarget: IDrawingElement editor }
                    ? editor : this;
                SetDocked(true);
                _popup.IsOpen = true;
                if (_popup.MountedHost is not null) _scene?.SetDrawingInputPane(this, _popup.LayoutRect);
            } while (_refreshPending && !IsDisposed);
        }
        finally { _synchronizing = false; }
    }
    private void ReturnInline(bool restore = true)
    {
        SetDocked(false);
        _scene?.SetDrawingInputPane(this, null);
        if (_popup is { } popup)
        {
            popup.Project(null);
            popup.CloseImmediately(restoreFocus: false);
        }
        if (restore && !IsDisposed && Child is { IsDisposed: false } child && child.VisualParent is null) Present(child);
    }
    private double? _contentWidth;
    private DrawingSoftKeyboard? _dockedKeyboard;

    private void SetDocked(bool docked)
    {
        var keyboard = docked ? TemplatedParent as DrawingSoftKeyboard : null;
        if (ReferenceEquals(keyboard, _dockedKeyboard)) return;
        _dockedKeyboard?.StyleClasses.Remove("soft-keyboard-docked");
        _dockedKeyboard = keyboard;
        keyboard?.StyleClasses.Add("soft-keyboard-docked");
    }

    // Only descendants adapt to the keyboard allocation. Dock selection still observes the window.
    private void PublishWidth(double width)
    {
        if (Child is not BindableObject child || !DrawingRangeBase.Finite(width) || width == _contentWidth) return;
        _contentWidth = width;
        child.SetValueFromProvider(Adaptive.ViewportWidthProperty, width, BindableValuePriority.Theme, this);
    }

    private void ClearWidth()
    {
        if (_contentWidth is null) return;
        _contentWidth = null;
        if (Child is BindableObject child && !Child.IsDisposed)
            child.ClearValueFromProvider(Adaptive.ViewportWidthProperty, this);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (ActualPresentationMode == SoftKeyboardPresentationMode.ViewportBottom && CanDock) return Size.Zero;
        PublishWidth(constraint.Width);
        return base.MeasureOverride(constraint);
    }

    protected override void ArrangeOverride(Size size)
    {
        Synchronize();
        if (_popup?.IsOpen == true) return;
        PublishWidth(size.Width);
        base.ArrangeOverride(size);
    }

    protected override void OnDispose()
    {
        ClearWidth();
        if (_context is { } context) Detach(context);
        ReturnInline(restore: false);
        var popup = _popup; _popup = null;
        if (popup is not null) { LogicalOnlyChildren.Remove(popup); popup.Dispose(); }
        _environmentLease?.Dispose(); _environmentLease = null; _environment = null;
        if (_scene is not null) { _scene.WindowChanged -= WindowChanged; _scene.NativeContentOriginChanged -= OriginChanged; _scene.GotFocus -= SceneGotFocus; _scene.RenderSurfaceAttached -= SceneGotFocus; }
        _scene = null;
        base.OnDispose();
    }

    private double SafeBottom(Size viewport)
    {
        var snapshot = _environment?.Current ?? default;
        if (_scene?.NativeContentOrigin is not { } origin || snapshot.WindowBounds is not { } window ||
            snapshot.ContentBounds is not { } content || snapshot.SafeAreaInsets is not { } safe) return 0;
        // ContentBounds has already consumed any native safe-area layout. Only
        // reserve the part of this scene that still overlaps the unsafe edge.
        return Math.Min(viewport.Height, Math.Min(safe.Bottom,
            Math.Max(0, content.Y + origin.Y + viewport.Height - (window.Bottom - safe.Bottom))));
    }

    private sealed class ViewportPopup : DrawingPopup, IDrawingViewportPopupPresentation
    {
        private readonly DrawingSoftKeyboardViewportPresenter _owner;
        private DrawingContentPresenter? _projection;
        private DrawingScrollViewer? _viewport;
        private IDrawingElement? _pending;
        public IDrawingElement? ProjectedContent => _projection?.PresentedContent;
        internal override bool IsDrawingInputPane => true;
        public override bool TakesFocusOnOpen => false;
        public override bool DismissOnTab => false;
        public bool IsModal => false;
        public Brush? MaskBrush => null;
        public string? StackGroup => null;
        public double StackGap => 0;
        public ViewportPopup(DrawingSoftKeyboardViewportPresenter owner)
        {
            _owner = owner;
            Theme = null; PresentationMode = DrawingPopupPresentationMode.Scene; IsLightDismissEnabled = false;
            MatchTargetWidth = false; MaxPopupHeight = double.MaxValue;
            Template = new DrawingControlTemplate(_ => new DrawingScrollViewer
            {
                Theme = null, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new Projection()
            }, context =>
            {
                _viewport = (DrawingScrollViewer)context.Root;
                _projection = (DrawingContentPresenter)_viewport.Content!;
                _projection.Present(_pending);
            });
            PlacementChanged += (_, args) => _owner._scene?.SetDrawingInputPane(_owner, args.Bounds);
            Closed += (_, _) => _owner._scene?.SetDrawingInputPane(_owner, null);
        }
        private sealed class Projection() : DrawingContentPresenter(observeTemplates: false)
        {
            protected override bool UsesContentProperties => false;
            internal override bool IsBorrowed(IDrawingElement element) => true;
        }
        internal void Project(IDrawingElement? content)
        {
            _pending = content;
            if (_projection is null) ApplyTemplate();
            _projection?.Present(content);
        }
        public Rect PlaceInViewport(Size viewport, double stackOffset)
        {
            if (_projection is not null) _projection.Padding = new Thickness(0, 0, 0, _owner.SafeBottom(viewport));
            _owner.PublishWidth(viewport.Width);
            var budget = viewport.Height * _owner.MaxViewportHeightRatio;
            _viewport?.Measure(viewport.Width, budget);
            var height = Math.Min(budget, _viewport?.ExtentHeight ?? 0);
            MeasureForPlacement(viewport.Width, height);
            return new(0, Math.Max(0, viewport.Height - height), viewport.Width, height);
        }
        public override bool DismissFromKey(KeyEventArgs args)
        {
            if (_owner._context is DrawingSoftKeyboard.Context keyboard) return keyboard.DismissEscape(args);
            if (args.Handled || args.IsComposing || args.Key != Key.Escape || args.Modifiers != ModifierKeys.None) return false;
            var close = new SoftKeyboardKey("Escape", kind: _owner._context?.Preedit.Length > 0 ? SoftKeyboardKeyKind.CancelComposition : SoftKeyboardKeyKind.Close);
            if (_owner._context is not { } context || !context.PressKeyCommand.CanExecute(close)) return false;
            if (!args.IsRepeat) context.PressKeyCommand.Execute(close);
            args.Handled = true; return true;
        }
    }
}
