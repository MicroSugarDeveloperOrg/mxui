using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomPaginationContractTests
{
    [TestMethod]
    public void PageButtonsFollowCurrentPageAndReleaseDisabledBoundaryFocus()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var pager = new DrawingPagination { TotalItems = 20000, AutomationName = "Results", ShowQuickJumper = true };
        scene.Content = pager;
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);

        void Layout() { scene.Measure(940, 320); scene.Arrange(new Rect(0, 0, 940, 320)); scene.UpdateLayout(); }
        void Press(Key key) { scene.OnKeyDown(new KeyEventArgs(key)); scene.OnKeyUp(new KeyEventArgs(key)); Layout(); }
        Layout();
        var parts = pager.TemplateNameScope!;
        var strip = parts.Get<DrawingPaginationPresenter>("PART_Pages");
        var next = parts.Get<DrawingButton>("PART_Next");
        var previous = parts.Get<DrawingButton>("PART_Previous");
        DrawingPaginationPageButton Current() => strip.Children.OfType<DrawingPaginationPageButton>().Single(button => button.IsVisible && button.IsCurrent);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(pager));
        Assert.AreEqual("Results", pager.SemanticName);
        Assert.IsTrue(strip.Children.OfType<DrawingPaginationPageButton>().Where(button => button.IsVisible).All(DomNativeControlPolicy.IsSupported));

        Assert.IsTrue(next.Focus());
        next.OnClick();
        Assert.AreEqual(2, pager.CurrentPage);
        Assert.AreSame(next, scene.FocusedElement);
        Press(Key.End);
        Assert.AreEqual(2000, pager.CurrentPage);
        Assert.IsFalse(next.IsInputEnabled);
        Assert.AreSame(Current(), scene.FocusedElement);
        Press(Key.PageUp);
        Assert.AreEqual(1999, pager.CurrentPage);
        Assert.AreSame(Current(), scene.FocusedElement);
        Press(Key.Home);
        Assert.AreEqual(1, pager.CurrentPage);
        Assert.IsFalse(previous.IsInputEnabled);
        Assert.AreSame(Current(), scene.FocusedElement);

        var jump = parts.Get<DrawingNumericUpDown>("PART_Jump");
        Assert.IsTrue(jump.Focus());
        var editor = jump.EditorPart;
        Assert.AreSame(editor, scene.FocusedElement);
        jump.Text = "37";
        Press(Key.Enter);
        Assert.AreEqual(37, pager.CurrentPage);
        Assert.AreSame(editor, scene.FocusedElement);
    }
}
