using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample;

public partial class ThinkingOrbsPage
{
    public ThinkingOrbsPage(ThinkingOrbsPageViewModel model)
    {
        DataContext = model;
        InitializeModule();

        foreach (var design in Enum.GetValues<ThinkingOrbDesign>())
        {
            var orb = new DrawingThinkingOrb { Design = design, HorizontalAlignment = HorizontalAlignment.Center };
            orb.SetBinding(DrawingThinkingOrb.IsPlayingProperty,
                TypedBinding.Create(model, static m => m.IsPlaying, nameof(model.IsPlaying)));
            orb.SetBinding(DrawingThinkingOrb.OrbSizeProperty,
                TypedBinding.Create(model, static m => m.UseSmallSize ? ThinkingOrbSize.Small : ThinkingOrbSize.Regular, nameof(model.UseSmallSize)));

            var tile = new DrawingStack { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
            tile.Children.Add(orb);
            tile.Children.Add(new DrawingTextBlock { Text = design.ToString(), HorizontalAlignment = HorizontalAlignment.Center });
            OrbGrid.Children.Add(tile);
        }
    }
}
