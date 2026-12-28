using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P5 pages: Avalonia 12 pages mapped onto existing controls; the navigation view's optional bar.</summary>
[TestClass]
public class P5PageNavigationContractTests
{
    [TestMethod]
    public void ConvertedPageShellCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingNavigationView xmlns="urn:mxui:drawing" HasNavigationBar="True">
              <DrawingTabControl>
                <DrawingTabItem Header="Home">
                  <DrawingUserControl DrawingNavigationView.Header="Home">
                    <DrawingDockPanel>
                      <DrawingCommandBar DrawingDockPanel.Dock="Top"><DrawingCommandBarButton Label="Add" /></DrawingCommandBar>
                      <DrawingTextBlock Text="Welcome" />
                    </DrawingDockPanel>
                  </DrawingUserControl>
                </DrawingTabItem>
                <DrawingTabItem Header="Browse">
                  <DrawingSplitView IsPaneOpen="True" OpenPaneLength="260" PanePlacement="Left" DisplayMode="CompactInline">
                    <DrawingSplitView.Pane><DrawingStack><DrawingTextBlock Text="Menu" /></DrawingStack></DrawingSplitView.Pane>
                    <DrawingTextBlock Text="Body" />
                  </DrawingSplitView>
                </DrawingTabItem>
                <DrawingTabItem Header="Tour">
                  <DrawingCarousel><DrawingUserControl><DrawingTextBlock Text="1" /></DrawingUserControl><DrawingUserControl><DrawingTextBlock Text="2" /></DrawingUserControl></DrawingCarousel>
                </DrawingTabItem>
              </DrawingTabControl>
            </DrawingNavigationView>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

    [TestMethod]
    public void NavigationBarFollowsTheCurrentPage()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var nav = new DrawingNavigationView { HasNavigationBar = true };
        nav.Register("home", _ => { var page = new DrawingUserControl(); DrawingNavigationView.SetHeader(page, "Home"); return page; });
        nav.Register("detail", _ => { var page = new DrawingUserControl(); DrawingNavigationView.SetHeader(page, "Detail"); return page; });
        scene.Children.Add(nav); nav.Arrange(new Rect(0, 0, 400, 300)); nav.UpdateLayout();
        Assert.IsTrue(nav.Navigate("home"));
        Assert.AreEqual("Home", nav.CurrentHeader);
        var header = nav.TemplateNameScope!.Get<DrawingContentPresenter>("PART_HeaderPresenter");
        Assert.AreEqual("Home", header.Content);
        Assert.IsTrue(header.PresentedContent is DrawingTextBlock { Text: "Home" });
        Assert.IsFalse(nav.IsBackButtonVisible, "Nothing to go back to.");
        Assert.IsTrue(nav.Navigate("detail"));
        Assert.AreEqual("Detail", nav.CurrentHeader);
        Assert.IsTrue(nav.IsBackButtonVisible);
        Assert.IsTrue(nav.GoBackCommand.CanExecute(null));
        nav.GoBackCommand.Execute(null);
        Assert.AreEqual("Home", nav.CurrentHeader);
        nav.HasBackButton = false; nav.Navigate("detail");
        Assert.IsFalse(nav.IsBackButtonVisible, "HasBackButton false hides it.");
        var back = DrawingTemplatedControl.EnumerateGeneratedTree(nav).OfType<DrawingButton>().FirstOrDefault();
        Assert.IsNotNull(back, "The Ant theme provides PART_BackButton.");
        Assert.AreSame(nav.GoBackCommand, back.Command);
    }
}
