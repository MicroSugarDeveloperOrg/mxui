using MicroSugar.Mxui.DrawControls;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal static partial class DomNativeControlPolicy
{
    private static readonly ConditionalWeakTable<DrawingPickerBase, ComboIdentity> PickerIds = new();
    private static readonly ConditionalWeakTable<IDrawingElement, ComboIdentity> PickerPanels = new();
    private static readonly ConditionalWeakTable<DrawingListBox, ComboIdentity> TimeColumnIds = new();
    private static bool IsStandardPicker(DrawingPickerBase picker) => picker.GetType() == typeof(DrawingDatePicker) ||
        picker.GetType() == typeof(DrawingCalendarDatePicker) || picker.GetType() == typeof(DrawingTimePicker) || picker.GetType() == typeof(DrawingDateRangePicker) || picker.GetType() == typeof(DrawingColorPicker);
    private static ComboIdentity PickerId(DrawingPickerBase picker) => PickerIds.GetValue(picker, static owner =>
    {
        var id = new ComboIdentity(owner, Interlocked.Increment(ref _nextComboId));
        if (owner.DropDownContent is { } body) PickerPanels.Add(body, id);
        return id;
    });
    private static bool RegisterPicker(DrawingPickerBase picker) { _ = PickerId(picker); return true; }
    private static int TimeColumnId(DrawingListBox list) => TimeColumnIds.GetValue(list,
        static owner => new ComboIdentity(owner, Interlocked.Increment(ref _nextComboId))).Id;
    internal static DrawingPickerBase? NativePickerPanelOwner(IDrawingElement element) => !element.IsDisposed && element.IsVisible &&
        PickerPanels.TryGetValue(element, out var id) && id.Owner.TryGetTarget(out var target) && target is DrawingPickerBase owner &&
        ReferenceEquals(owner.DropDownContent, element) && owner.IsDropDownOpen && owner.DropDownPopup.IsOpen &&
        owner.IsInputEnabled && !owner.IsReadOnly && IsSupported(owner) && HitTestPath(element) ? owner : null;
    internal static DrawingCalendar? StandaloneCalendarOwner(DrawingCalendarPresenter presenter)
        => !presenter.IsDisposed && presenter.IsVisible &&
           DrawingTree.ResolveSource(presenter, DrawingSourceReference.TemplatedParent) is DrawingCalendar calendar &&
           calendar.GetType() == typeof(DrawingCalendar) && !calendar.IsDisposed && calendar.IsVisible &&
           !PickerPanels.TryGetValue(calendar, out _) &&
           ReferenceEquals(calendar.TemplateNameScope?.Find<IDrawingCalendarPresenter>("PART_Days"), presenter) &&
           HitTestPath(presenter) ? calendar : null;

    internal static bool IsStandaloneCalendarButton(IDrawingElement element)
        => element.VisualParent is DrawingCalendarPresenter presenter &&
           StandaloneCalendarOwner(presenter) is not null && presenter.OwnsCell(element);

    internal static DrawingPickerBase? NativeCalendarCellOwner(IDrawingElement element)
    {
        if (element.GetType() != typeof(DrawingCalendarDayButton) && element.GetType() != typeof(DrawingCalendarPeriodButton) ||
            element.IsDisposed || !element.IsVisible) return null;
        DrawingCalendarPresenter? presenter = null;
        for (var parent = element.VisualParent; parent is not null; parent = parent.VisualParent)
        {
            if (parent is DrawingCalendarPresenter part) presenter = part;
            if (parent is DrawingCalendar calendar)
                return presenter is not null && ReferenceEquals(calendar.TemplateNameScope?.Find<IDrawingCalendarPresenter>("PART_Days"), presenter) &&
                    presenter.OwnsCell(element) && NativePickerPanelOwner(calendar) is { } owner &&
                    (owner is DrawingDatePicker date && ReferenceEquals(date.Calendar, calendar) || owner is DrawingDateRangePicker range && ReferenceEquals(range.Calendar, calendar)) ? owner : null;
        }
        return null;
    }
    internal static DrawingTimePicker? NativeTimeColumnOwner(DrawingListBox list)
    {
        if (list.GetType() != typeof(DrawingListBox) || list.IsDisposed || !list.IsVisible || !HitTestPath(list) ||
            DrawingTree.ResolveSource(list, DrawingSourceReference.TemplatedParent) is not DrawingTimePickerPresenter presenter ||
            NativePickerPanelOwner(presenter) is not DrawingTimePicker owner) return null;
        var scope = presenter.TemplateNameScope;
        return ReferenceEquals(scope?.Find<DrawingListBox>("PART_Hour"), list) || ReferenceEquals(scope?.Find<DrawingListBox>("PART_Minute"), list) ||
            ReferenceEquals(scope?.Find<DrawingListBox>("PART_Second"), list) || ReferenceEquals(scope?.Find<DrawingListBox>("PART_PeriodList"), list) ? owner : null;
    }
    internal static DrawingTimePicker? NativeTimeOptionOwner(DrawingListBoxItem row)
    {
        if (row.GetType() != typeof(DrawingListBoxItem) || row.IsDisposed || !row.IsVisible ||
            row.SemanticSelectionOwner is not DrawingListBox list || NativeTimeColumnOwner(list) is not { } owner ||
            row.SemanticItemIndex < 0 || row.SemanticItemIndex >= list.SemanticItemCount) return null;
        for (var parent = row.VisualParent; parent is not null; parent = parent.VisualParent)
            if (parent is DrawingListBox current) return ReferenceEquals(current, list) ? owner : null;
        return null;
    }
    private static bool PickerChildren(IDrawingElement element, DrawingPickerBase owner)
    {
        if (element is not IDrawingContainer container) return true;
        foreach (var child in container.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, element)) continue;
            if (ReferenceEquals(child, owner.EditorPart) && ReferenceEquals(owner.TemplateNameScope?.Find<IDrawingTextEditorPart>("PART_TextBox"), child)) continue;
            if (owner is DrawingDateRangePicker range && ReferenceEquals(child, range.EndEditorPart) && ReferenceEquals(owner.TemplateNameScope?.Find<IDrawingTextEditorPart>("PART_EndTextBox"), child)) continue;
            if (owner is DrawingColorPicker color && ReferenceEquals(child, ColorTrigger(color))) continue;
            if (child.GetType() == typeof(DrawingButton) && child is DrawingButton { Focusable: false } button &&
                ReferenceEquals(DrawingTree.ResolveSource(button, DrawingSourceReference.TemplatedParent), owner) &&
                (ReferenceEquals(owner.TemplateNameScope?.Find<DrawingButton>("PART_DropDownButton"), button) ||
                 ReferenceEquals(owner.TemplateNameScope?.Find<DrawingButton>("PART_ClearButton"), button) && ReferenceEquals(button.Command, owner.ClearCommand)) && PassiveChildren(button)) continue;
            if (child.Focusable || !PassiveSemantics(child) || !PickerChildren(child, owner)) return false;
        }
        return true;
    }
}
