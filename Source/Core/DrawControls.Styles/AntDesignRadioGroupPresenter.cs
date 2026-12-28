using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-only joined corners. Realization and selection belong to the reusable base presenter.</summary>
public sealed class AntDesignRadioGroupPresenter : DrawingRadioGroupPresenter
{
    protected override Type? LayoutInkBoundsOwner => typeof(AntDesignRadioGroupPresenter);
    static AntDesignRadioGroupPresenter() => SpacingProperty.OverrideMetadata<AntDesignRadioGroupPresenter, double>(8d);
    private readonly object _appearance = new();
    private void UpdateCorners()
    {
        if (IsDisposed) return;
        var joined = Owner?.OptionType == DrawingRadioOptionType.Button;
        var vertical = Owner?.Orientation == Orientation.Vertical;
        var rtl = DrawingFlowLayout.IsRightToLeft(this);
        var radius = Owner is DrawingElement element ? element.CornerRadius : new CornerRadius(6);
        for (var i = 0; i < Containers.Count; i++)
        {
            var item = Containers[i]; if (item.IsDisposed) continue;
            if (!joined) { item.ClearValueFromProvider(CornerRadiusProperty, _appearance); continue; }
            var first = i == 0; var last = i == Containers.Count - 1;
            var corners = vertical ? AntDesignCornerGeometry.Keep(radius, first, first, last, last) :
                AntDesignCornerGeometry.Keep(radius, rtl ? last : first, rtl ? first : last, rtl ? first : last, rtl ? last : first);
            item.SetValueFromProvider(CornerRadiusProperty, corners, BindableValuePriority.StyleTrigger, _appearance);
        }
    }
    protected override Size MeasureOverride(Size constraint) { UpdateCorners(); return base.MeasureOverride(constraint); }
}
