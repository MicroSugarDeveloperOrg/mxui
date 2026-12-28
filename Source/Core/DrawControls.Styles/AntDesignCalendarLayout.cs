using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Calendar chrome sizing belongs to the skin; an embedded picker panel remains compact.
/// The picker footer (Today / Confirm) is wired by DrawingCalendar itself.</summary>
public sealed class AntDesignCalendarLayout : DrawingPanel
{
    private DrawingCalendar? _owner; private readonly object _appearance = new();
    public AntDesignCalendarLayout() { Unloaded += (_, _) => Disconnect(); }
    protected override Size MeasureOverride(Size constraint)
    {
        var owner = DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingCalendar;
        if (!ReferenceEquals(owner, _owner)) { Disconnect(); _owner = owner; }
        if (owner is not null)
        {
            var embedded = false;
            for (var parent = owner.LogicalParent; parent is not null; parent = parent.LogicalParent)
                if (parent is DrawingPickerBase) { embedded = true; break; }
            if (embedded) owner.SetValueFromProvider(CalendarAssist.IsFullscreenProperty, false, BindableValuePriority.ThemeTrigger, _appearance);
            else owner.ClearValueFromProvider(CalendarAssist.IsFullscreenProperty, _appearance);
        }
        var width = owner is { Width: > 0 } ? Math.Min(constraint.Width, owner.Width) : constraint.Width;
        var height = owner is { Height: > 0 } ? Math.Min(constraint.Height, owner.Height) : constraint.Height;
        double desiredWidth = 0, desiredHeight = 0;
        foreach (var child in Children) { child.Measure(width, height); desiredWidth = Math.Max(desiredWidth, child.DesiredSize.Width); desiredHeight = Math.Max(desiredHeight, child.DesiredSize.Height); }
        return new Size(desiredWidth, desiredHeight);
    }
    protected override void ArrangeOverride(Size size) { foreach (var child in Children) child.Arrange(new Rect(0, 0, size.Width, size.Height)); }
    private void Disconnect()
    { if (_owner is { IsDisposed: false } owner) owner.ClearValueFromProvider(CalendarAssist.IsFullscreenProperty, _appearance); _owner = null; }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
