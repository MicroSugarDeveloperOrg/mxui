using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingDrawer
{
    public static readonly BindableProperty<DrawingDrawer, object?> DeferredContentProperty =
        BindableProperty<DrawingDrawer, object?>.Create(nameof(DeferredContent), null,
            propertyChanged: static (drawer, _, _) => drawer.UpdateDeferredContent());

    /// <summary>
    /// Content assigned to the drawer once its placement target is visible and arranged,
    /// or immediately when the drawer opens. Set this instead of Content to defer presentation.
    /// </summary>
    public object? DeferredContent
    {
        get => GetValue(DeferredContentProperty);
        set => SetValue(DeferredContentProperty, value);
    }

    private DrawingElement? _contentTarget;
    private bool _deferredContentScheduled;
    private bool _deferredContentRealized;

    private bool IsWaitingForContent => !_deferredContentRealized && !IsOpen && DeferredContent is not null;

    private void UpdateDeferredContent()
    {
        if (_deferredContentRealized || IsOpen)
            RealizeDeferredContent();
        Opening -= OpenDeferredContent;
        if (IsWaitingForContent) Opening += OpenDeferredContent;
        ObserveContentTarget();
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == PlacementTargetProperty) ObserveContentTarget();
    }

    private void ObserveContentTarget()
    {
        var target = IsWaitingForContent ? PlacementTarget as DrawingElement : null;
        if (!ReferenceEquals(_contentTarget, target))
        {
            StopObservingContentTarget();
            _contentTarget = target;
            if (target is not null)
            {
                target.LayoutUpdated += ContentTargetLayoutUpdated;
                target.SizeChanged += ContentTargetLayoutUpdated;
                target.VisualRootChanged += ContentTargetRootChanged;
                target.PropertyChanged += ContentTargetPropertyChanged;
            }
        }
        ScheduleDeferredContent();
    }

    private void StopObservingContentTarget()
    {
        if (_contentTarget is not { } target) return;
        target.LayoutUpdated -= ContentTargetLayoutUpdated;
        target.SizeChanged -= ContentTargetLayoutUpdated;
        target.VisualRootChanged -= ContentTargetRootChanged;
        target.PropertyChanged -= ContentTargetPropertyChanged;
        _contentTarget = null;
    }

    private void ContentTargetLayoutUpdated(object? sender, EventArgs args) => ScheduleDeferredContent();

    private void ContentTargetRootChanged(object? sender, DrawingRootChangedEventArgs args) => ScheduleDeferredContent();

    private void ContentTargetPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(IsVisible)) ScheduleDeferredContent();
    }

    private bool CanRealizeDeferredContent()
    {
        if (IsDisposed || !IsWaitingForContent ||
            _contentTarget is not { IsDisposed: false, LayoutRect.Width: > 0, LayoutRect.Height: > 0 } target ||
            DrawingTree.GetVisualRoot(target) is not IDrawingPopupHost) return false;
        for (IDrawingElement? element = target; element is not null; element = element.VisualParent)
            if (!element.IsVisible) return false;
        return true;
    }

    private void ScheduleDeferredContent()
    {
        if (_deferredContentScheduled || !CanRealizeDeferredContent()) return;
        var context = SynchronizationContext.Current;
        IDisposable? scope = null;
        if ((context is null || context.GetType() == typeof(SynchronizationContext)) && MxuiApplication.IsInitialized)
        {
            scope = MxuiDispatcherBase.EnterSynchronizationContext(MxuiApplication.SharedApplication.Dispatcher);
            context = SynchronizationContext.Current;
        }
        try
        {
            if (context is null || context.GetType() == typeof(SynchronizationContext)) return;
            _deferredContentScheduled = true;
            context.Post(static state =>
            {
                if (!((WeakReference<DrawingDrawer>)state!).TryGetTarget(out var drawer)) return;
                drawer._deferredContentScheduled = false;
                if (drawer.CanRealizeDeferredContent()) drawer.RealizeDeferredContent();
            }, new WeakReference<DrawingDrawer>(this));
        }
        catch
        {
            _deferredContentScheduled = false;
            throw;
        }
        finally { scope?.Dispose(); }
    }

    private void OpenDeferredContent(object? sender, CancelEventArgs args) => RealizeDeferredContent();

    private void RealizeDeferredContent()
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Drawer.Content.Realize", nameof(DrawingDrawer));
        Content = DeferredContent;
        _deferredContentRealized = true;
        Opening -= OpenDeferredContent;
        StopObservingContentTarget();
    }

    protected override void OnDispose()
    {
        Opening -= OpenDeferredContent;
        StopObservingContentTarget();
        base.OnDispose();
    }
}
