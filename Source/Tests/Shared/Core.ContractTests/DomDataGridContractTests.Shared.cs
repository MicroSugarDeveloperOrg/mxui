using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;


public sealed partial class DomDataGridContractTests
{
    private static IEnumerable<IDrawingElement> Visuals(IDrawingElement element)
    {
        yield return element;
        if (element is IDrawingContainer container)
            foreach (var child in container.Children)
                if (!child.IsDisposed && ReferenceEquals(child.VisualParent, element))
                    foreach (var nested in Visuals(child)) yield return nested;
    }
}
