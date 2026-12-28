using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML SplitView: display modes, placement, light dismiss and cancelable open/close.</summary>
[TestClass]
public class DrawingSplitViewContractTests
{
    private static (DrawingSplitView View, DrawingSplitViewPanel Panel, DrawingBorder Content, DrawingBorder Dismiss, DrawingBorder Pane) Build()
    {
        var view = new DrawingSplitView();
        var panel = new DrawingSplitViewPanel();
        var content = new DrawingBorder(); var dismiss = new DrawingBorder(); var pane = new DrawingBorder();
        DrawingSplitViewPanel.SetRole(dismiss, SplitViewPanelRole.DismissLayer);
        DrawingSplitViewPanel.SetRole(pane, SplitViewPanelRole.Pane);
        panel.Children.Add(content); panel.Children.Add(dismiss); panel.Children.Add(pane);
        DrawingTree.SetTemplatedParent(panel, view);
        return (view, panel, content, dismiss, pane);
    }

    private static void Layout(DrawingSplitViewPanel panel) { panel.Measure(1000, 600); panel.Arrange(new Rect(0, 0, 1000, 600)); }

    [TestMethod]
    public void ModesDecideThePaneLengthAndTheContentInset()
    {
        var (view, panel, content, dismiss, pane) = Build();
        using (view) using (panel)
        {
            view.OpenPaneLength = 300; view.CompactPaneLength = 50;
            Layout(panel);
            Assert.AreEqual(0d, pane.LayoutRect.Width, "Overlay, closed: no pane.");
            Assert.AreEqual(new Rect(0, 0, 1000, 600), content.LayoutRect);

            view.IsPaneOpen = true; Layout(panel);
            Assert.AreEqual(new Rect(0, 0, 300, 600), pane.LayoutRect, "Overlay, open: pane over the content.");
            Assert.AreEqual(1000d, content.LayoutRect.Width, "Overlay does not push the content.");
            Assert.AreEqual(1000d, dismiss.LayoutRect.Width, "The dismiss layer covers the content while light dismiss is active.");
            Assert.IsTrue(dismiss.IsHitTestVisible);

            view.DisplayMode = SplitViewDisplayMode.Inline; Layout(panel);
            Assert.AreEqual(new Rect(300, 0, 700, 600), content.LayoutRect, "Inline pushes the content aside.");
            Assert.AreEqual(0d, dismiss.LayoutRect.Width, "Inline has no light dismiss.");
            Assert.IsFalse(dismiss.IsHitTestVisible);

            view.DisplayMode = SplitViewDisplayMode.CompactInline; view.IsPaneOpen = false; Layout(panel);
            Assert.AreEqual(50d, pane.LayoutRect.Width, "Compact keeps the compact length while closed.");
            Assert.AreEqual(new Rect(50, 0, 950, 600), content.LayoutRect);

            view.DisplayMode = SplitViewDisplayMode.CompactOverlay; view.IsPaneOpen = true; Layout(panel);
            Assert.AreEqual(300d, pane.LayoutRect.Width);
            Assert.AreEqual(new Rect(50, 0, 950, 600), content.LayoutRect, "CompactOverlay insets only the compact part.");

            view.PanePlacement = SplitViewPanePlacement.Right; view.DisplayMode = SplitViewDisplayMode.Inline; Layout(panel);
            Assert.AreEqual(new Rect(700, 0, 300, 600), pane.LayoutRect);
            Assert.AreEqual(new Rect(0, 0, 700, 600), content.LayoutRect);

            view.PanePlacement = SplitViewPanePlacement.Top; Layout(panel);
            Assert.AreEqual(new Rect(0, 0, 1000, 300), pane.LayoutRect);
            Assert.AreEqual(new Rect(0, 300, 1000, 300), content.LayoutRect);
        }
    }

    [TestMethod]
    public void LightDismissClosesOverlayPanesOnly()
    {
        var (view, panel, _, dismiss, _) = Build();
        using (view) using (panel)
        {
            view.IsPaneOpen = true; Layout(panel);
            dismiss.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse));
            Assert.IsFalse(view.IsPaneOpen, "Pressing outside an overlay pane closes it.");

            view.IsPaneOpen = true;
            var escape = new KeyEventArgs(Key.Escape, ModifierKeys.None); view.OnKeyDown(escape);
            Assert.IsFalse(view.IsPaneOpen); Assert.IsTrue(escape.Handled);

            view.DisplayMode = SplitViewDisplayMode.Inline; view.IsPaneOpen = true;
            view.OnKeyDown(new KeyEventArgs(Key.Escape, ModifierKeys.None));
            Assert.IsTrue(view.IsPaneOpen, "Inline panes are not light-dismissed.");
        }
    }

    [TestMethod]
    public void OpeningAndClosingCanBeCanceledAndRaiseEvents()
    {
        using var view = new DrawingSplitView();
        var log = new List<string>();
        view.PaneOpening += (_, e) => { log.Add("opening"); e.Cancel = log.Count == 1; };
        view.PaneOpened += (_, _) => log.Add("opened");
        view.PaneClosing += (_, _) => log.Add("closing");
        view.PaneClosed += (_, _) => log.Add("closed");
        view.IsPaneOpen = true;
        Assert.IsFalse(view.IsPaneOpen, "The first open is canceled.");
        view.IsPaneOpen = true; view.IsPaneOpen = false;
        CollectionAssert.AreEqual(new[] { "opening", "opening", "opened", "closing", "closed" }, log);
    }

    [TestMethod]
    public void XamlPaneCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingSplitView xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" DisplayMode="CompactInline" IsPaneOpen="True" OpenPaneLength="240" PanePlacement="Right">
              <DrawingSplitView.Pane><DrawingStack><DrawingTextBlock Text="Menu" /></DrawingStack></DrawingSplitView.Pane>
              <DrawingTextBlock Text="Body" />
            </DrawingSplitView>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "SplitViewDisplayMode.CompactInline");
    }

    [TestMethod]
    public void PseudoClassesFollowTheState()
    {
        using var view = new DrawingSplitView { UseLightDismissOverlayMode = true };
        CollectionAssert.IsSubsetOf(new[] { "closed", "overlay", "left" }, view.StyleStates.ToList());
        view.IsPaneOpen = true;
        CollectionAssert.IsSubsetOf(new[] { "open", "lightdismiss" }, view.StyleStates.ToList());
        view.DisplayMode = SplitViewDisplayMode.CompactInline; view.PanePlacement = SplitViewPanePlacement.Bottom;
        CollectionAssert.IsSubsetOf(new[] { "compactinline", "bottom" }, view.StyleStates.ToList());
        CollectionAssert.DoesNotContain(view.StyleStates.ToList(), "lightdismiss");
        Assert.IsTrue(MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.CreateResources().TryFindResource(typeof(DrawingSplitView), out _));
    }
}
