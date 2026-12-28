using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: ContextMenu / MenuFlyout ItemContainerTheme, PipsPager Previous / NextButtonTheme.</summary>
[TestClass]
public class P4ThemeMembersContractTests
{
    [TestMethod]
    public void MenuItemContainerThemeAppliesToUnthemedItemsAndLaterItems()
    {
        using var menu = new DrawingMenuFlyout();
        var own = new DrawingControlTheme(typeof(DrawingMenuItem));
        var plain = new DrawingMenuItem { Header = "Plain" }; var themed = new DrawingMenuItem { Header = "Own", Theme = own };
        menu.Items.Add(plain); menu.Items.Add(themed);
        var theme = new DrawingControlTheme(typeof(DrawingMenuItem));
        menu.ItemContainerTheme = theme;
        Assert.AreSame(theme, plain.Theme); Assert.AreSame(own, themed.Theme, "An item keeps its own theme.");
        var replacement = new DrawingControlTheme(typeof(DrawingMenuItem));
        menu.ItemContainerTheme = replacement;
        Assert.AreSame(replacement, plain.Theme, "Changing the theme re-applies it.");

        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var target = new DrawingButton { Content = "Open" };
        scene.Children.Add(target); scene.Arrange(new Rect(0, 0, 400, 300)); target.Arrange(new Rect(0, 0, 80, 30)); scene.OnLoaded();
        var later = new DrawingMenuItem { Header = "Later" }; menu.Items.Add(later);
        menu.ShowAt(target);
        Assert.AreSame(replacement, later.Theme, "Items added later take the theme before opening.");
    }

    [TestMethod]
    public void PipsPagerButtonThemesReachTheParts()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); scene.OnLoaded();
        var previous = new DrawingControlTheme(typeof(DrawingButton));
        using var pager = new DrawingPipsPager { NumberOfPages = 5, PreviousButtonTheme = previous };
        scene.Children.Add(pager); pager.Arrange(new Rect(0, 0, 300, 40)); pager.UpdateLayout();
        var names = pager.TemplateNameScope!;
        Assert.AreSame(previous, names.Get<DrawingButton>("PART_PreviousButton").Theme);
        var next = new DrawingControlTheme(typeof(DrawingButton));
        pager.NextButtonTheme = next;
        Assert.AreSame(next, names.Get<DrawingButton>("PART_NextButton").Theme);
    }
}
