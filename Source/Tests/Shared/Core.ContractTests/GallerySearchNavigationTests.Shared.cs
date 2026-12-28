extern alias GalleryFeature;

using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Input;
using GalleryFeature::MicroSugar.Mxui.GallerySample;
using GalleryFeature::MicroSugar.Mxui.GallerySample.ViewModels;
using GalleryFeature::MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using GalleryFeature::MicroSugar.Mxui.GallerySample.Navigation;

namespace MicroSugar.Mxui.ContractTests;


public sealed partial class GallerySearchNavigationTests
{
    private static IEnumerable<IDrawingElement> Visuals(IDrawingElement root)
    {
        yield return root;
        if (root is IDrawingContainer container)
            foreach (var child in container.Children)
                if (!child.IsDisposed && ReferenceEquals(child.VisualParent, root))
                    foreach (var descendant in Visuals(child)) yield return descendant;
    }

    private static IEnumerable<DrawingMenuItem> MenuRows(DrawingMenuItemCollection rows)
    {
        foreach (var row in rows.OfType<DrawingMenuItem>())
        {
            yield return row;
            foreach (var child in MenuRows(row.Items)) yield return child;
        }
    }
}
