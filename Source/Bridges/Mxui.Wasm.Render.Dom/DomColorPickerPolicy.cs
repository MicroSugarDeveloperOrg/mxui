using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal static partial class DomNativeControlPolicy
{
    private static DrawingButton? ColorTrigger(DrawingColorPicker picker) =>
        picker.TemplateNameScope?.Find<DrawingButton>("PART_DropDownButton") is { } trigger &&
        trigger.GetType() == typeof(DrawingButton) && !trigger.IsDisposed && trigger.IsVisible && HitTestPath(trigger) &&
        ReferenceEquals(DrawingTree.ResolveSource(trigger, DrawingSourceReference.TemplatedParent), picker) && PassiveChildren(trigger) ? trigger : null;

    internal static DrawingColorPicker? NativeColorTriggerOwner(IDrawingElement element) =>
        DrawingTree.ResolveSource(element, DrawingSourceReference.TemplatedParent) is DrawingColorPicker owner &&
        ReferenceEquals(ColorTrigger(owner), element) && IsSupported(owner) ? owner : null;

    // The live registered selector is the contract, including a theme's finite
    // grid viewport. It still owns selection, item enablement and keyboard input.
    internal static DrawingColorView? NativeColorPaletteOwner(DrawingListBox list) =>
        !list.IsDisposed && list.IsVisible && HitTestPath(list) && list.StyleKey == typeof(DrawingListBox) &&
        DrawingTree.ResolveSource(list, DrawingSourceReference.TemplatedParent) is DrawingColorView view &&
        view.GetType() == typeof(DrawingColorView) && !view.IsDisposed &&
        ReferenceEquals(view.TemplateNameScope?.Find<DrawingListBox>("PART_Palette"), list) &&
        ReferenceEquals(list.ItemsSource, view.Palette) ? view : null;

    internal static DrawingColorView? NativeColorOptionOwner(DrawingListBoxItem row)
    {
        if (row.GetType() != typeof(DrawingListBoxItem) || row.IsDisposed || !row.IsVisible ||
            row.SemanticSelectionOwner is not DrawingListBox list || NativeColorPaletteOwner(list) is not { } view ||
            row.SemanticItemIndex < 0 || view.Palette is not { } palette || row.SemanticItemIndex >= palette.Count ||
            !ReferenceEquals(row.Item, palette[row.SemanticItemIndex])) return null;
        for (var parent = row.VisualParent; parent is not null; parent = parent.VisualParent)
            if (parent is DrawingListBox current) return ReferenceEquals(current, list) ? view : null;
        return null;
    }
}
