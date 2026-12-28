using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: MenuItem StaysOpenOnClick / SubmenuOpened, DockPanel spacing, Switch content templates.</summary>
[TestClass]
public class P4SmallMembersContractTests
{
    [TestMethod]
    public void MenuItemStaysOpenOnClickAndReportsSubmenuOpening()
    {
        using var scene = new DrawingScene(null); using var anchor = new DrawingButton(); using var context = new DrawingContextMenu();
        using var keep = new DrawingMenuItem { Header = "Keep", StaysOpenOnClick = true, ToggleType = MenuItemToggleType.CheckBox, MinWidth = 90 };
        using var close = new DrawingMenuItem { Header = "Close", MinWidth = 90 };
        using var branch = new DrawingMenuItem { Header = "More", MinWidth = 90 }; using var leaf = new DrawingMenuItem { Header = "Leaf", MinWidth = 90 };
        branch.Items.Add(leaf);
        context.Items.Add(keep); context.Items.Add(close); context.Items.Add(branch); anchor.ContextMenu = context;
        var opened = 0; branch.SubmenuOpened += (_, _) => opened++;
        scene.Children.Add(anchor); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 360, 260)); anchor.Arrange(new Rect(20, 20, 100, 40)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);

        Assert.IsTrue(context.Open(anchor, new MicroSugar.Mxui.Point(10, 10)));
        keep.OnClick();
        Assert.IsTrue(keep.IsChecked); Assert.IsTrue(context.IsOpen, "StaysOpenOnClick keeps the menu open.");
        branch.IsSubMenuOpen = true;
        Assert.AreEqual(1, opened);
        branch.IsSubMenuOpen = false; branch.IsSubMenuOpen = true;
        Assert.AreEqual(2, opened, "Raised on every opening.");
        close.OnClick();
        Assert.IsFalse(context.IsOpen, "Ordinary items still close the menu.");
    }

    [TestMethod]
    public void DockPanelSpacingSeparatesDockedChildren()
    {
        using var panel = new DrawingDockPanel { HorizontalSpacing = 10, VerticalSpacing = 4 };
        var left = new DrawingBorder { Width = 30 }; DrawingDockPanel.SetDock(left, Dock.Left);
        var top = new DrawingBorder { Height = 20 }; DrawingDockPanel.SetDock(top, Dock.Top);
        var fill = new DrawingBorder();
        panel.Children.Add(left); panel.Children.Add(top); panel.Children.Add(fill);
        panel.Measure(200, 100); panel.Arrange(new Rect(0, 0, 200, 100));
        Assert.AreEqual(40, top.LayoutRect.X, 0.01, "The top child starts after the left child plus the horizontal gap.");
        Assert.AreEqual(24, fill.LayoutRect.Y, 0.01, "The fill child starts after the top child plus the vertical gap.");
        Assert.AreEqual(40, fill.LayoutRect.X, 0.01);
        Assert.AreEqual(76, fill.LayoutRect.Height, 0.01);
        Assert.AreEqual(30 + 10 + 0, panel.DesiredSize.Width, 0.01, "No gap after the last child.");
    }

    [TestMethod]
    public void SwitchContentTemplatesReachThePresenters()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        var template = new DrawingDataTemplate(item => new DrawingTextBlock { Text = "[" + item + "]" });
        using var toggle = new DrawingSwitch { CheckedContent = "on", UncheckedContent = "off", CheckedContentTemplate = template, UncheckedContentTemplate = template };
        scene.Children.Add(toggle); scene.Arrange(new Rect(0, 0, 200, 60)); toggle.Arrange(new Rect(0, 0, 80, 32)); scene.OnLoaded(); scene.UpdateLayout();
        var on = toggle.TemplateNameScope!.Get<DrawingContentPresenter>("PART_CheckedContent");
        var off = toggle.TemplateNameScope.Get<DrawingContentPresenter>("PART_UncheckedContent");
        Assert.AreSame(template, on.ContentTemplate); Assert.AreSame(template, off.ContentTemplate);
    }
}
