using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal static partial class DomNativeControlPolicy
{
    // The public table/part contract supplies guarded selection and editing.
    // Composite DIVs can contain real editors/actions and keep arbitrary theme
    // ink; unlike HTML buttons they impose no passive-content restriction.
    internal static bool NativeTable(IDrawingSemanticTableElement table)
        => table is DrawingTemplatedControl { IsDisposed: false, IsVisible: true, TemplateNameScope: not null } &&
           table.SemanticRole is DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid &&
           table is not IDrawingSemanticVisibility { IsSemanticVisible: false } && HitTestPath(table);

    internal static bool NativeTablePart(IDrawingSemanticTablePartElement part)
    {
        if (part.IsDisposed || !part.IsVisible || part is IDrawingSemanticVisibility { IsSemanticVisible: false } ||
            part.SemanticTable is not { } table || !NativeTable(table) || !HitTestPath(part)) return false;
        // Never map detached/recycled parts from a different live table lease.
        for (var ancestor = part.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ReferenceEquals(ancestor, table)) return true;
        return false;
    }
}
