using System.ComponentModel;
using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Places navigation ink on the content-facing edge; selection and strip direction stay in Core.</summary>
public sealed partial class AntDesignTabHeaderLayout : DrawingPanel
{
    private static readonly BindableProperty<AntDesignTabHeaderLayout, double> InkMetric = BindableProperty<AntDesignTabHeaderLayout, double>.Create("TabInkMetric", 2d, options: BindablePropertyOptions.AffectsArrange);
    private static readonly BindableProperty<AntDesignTabHeaderLayout, Thickness> InsetsMetric = BindableProperty<AntDesignTabHeaderLayout, Thickness>.Create("TabInsetsMetric", new Thickness(20, 12), options: BindablePropertyOptions.AffectsArrange);
    private DrawingTabControl? _owner;
    private AntDesignMenuSelectionIndicator? _indicator;
    private readonly object _appearance = new();
    private bool _unloaded;
    public AntDesignTabHeaderLayout()
    {
        SetDynamicResource(InkMetric, AntDesignComponentTokens.TabIndicatorThickness.Name); SetDynamicResource(InsetsMetric, AntDesignComponentTokens.TabHeaderPadding.Name);
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.Ancestor<DrawingTabControl>()) as DrawingTabControl;
        if (ReferenceEquals(owner, _owner)) return;
        Disconnect(); _owner = owner;
        if (owner is not null) owner.PropertyChanged += Changed;
        RefreshCustomIndicator();
        InvalidateArrange();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DrawingTabControl.TabStripPlacement)) { InvalidateArrange(); InvalidateVisual(); }
        else if (e.PropertyName == nameof(DrawingTabControl.IndicatorTemplate)) RefreshCustomIndicator();
    }
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); double width = 0, height = 0;
        foreach (var child in Children) { child.Measure(constraint.Width, constraint.Height); width = Math.Max(width, child.DesiredSize.Width); height = Math.Max(height, child.DesiredSize.Height); }
        return new Size(width, height);
    }
    protected override void ArrangeOverride(Size size)
    {
        Connect(); var placement = _owner?.TabStripPlacement ?? Dock.Top; var vertical = placement is Dock.Left or Dock.Right;
        foreach (var child in Children)
        {
            if (ReferenceEquals(child, _customIndicator))
            {
                var ink = Math.Max(GetValue(InkMetric), vertical ? child.DesiredSize.Width : child.DesiredSize.Height); var inset = GetValue(InsetsMetric);
                child.Arrange(vertical ? new Rect(placement == Dock.Left ? Math.Max(0, size.Width - ink) : 0, inset.Top, ink, Math.Max(0, size.Height - inset.Vertical))
                    : new Rect(inset.Left, placement == Dock.Top ? Math.Max(0, size.Height - ink) : 0, Math.Max(0, size.Width - inset.Horizontal), ink));
            }
            else if (child is AntDesignMenuSelectionIndicator indicator)
            {
                if (!ReferenceEquals(_indicator, indicator)) { ClearIndicator(); _indicator = indicator; }
                indicator.SetValueFromProvider(AntDesignMenuSelectionIndicator.OrientationProperty, vertical ? Orientation.Vertical : Orientation.Horizontal, BindableValuePriority.ThemeTrigger, _appearance);
                var ink = GetValue(InkMetric); var inset = GetValue(InsetsMetric);
                var slot = vertical ? new Rect(placement == Dock.Left ? Math.Max(0, size.Width - ink) : 0, inset.Top, ink, Math.Max(0, size.Height - inset.Vertical))
                    : new Rect(inset.Left, placement == Dock.Top ? Math.Max(0, size.Height - ink) : 0, Math.Max(0, size.Width - inset.Horizontal), ink);
                // Slots are logical coordinates; DrawingElement applies RTL once.
                indicator.Arrange(slot);
            }
            else child.Arrange(new Rect(0, 0, size.Width, size.Height));
        }
    }
    private void ClearIndicator() { if (_indicator is { IsDisposed: false }) _indicator.ClearValueFromProvider(AntDesignMenuSelectionIndicator.OrientationProperty, _appearance); _indicator = null; }
    private void Disconnect() { if (_owner is not null) _owner.PropertyChanged -= Changed; _owner = null; ClearIndicator(); RefreshCustomIndicator(); }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
