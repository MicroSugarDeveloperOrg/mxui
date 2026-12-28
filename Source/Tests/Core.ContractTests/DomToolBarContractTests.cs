using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomToolBarContractTests
{
    [TestMethod]
    public void FocusFollowsCommandsAcrossResizeAndOverflowReusesTheRegisteredParts()
    {
        using var scene = new DrawingScene(null) { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var bar = new DrawingToolBar { Height = 44, AutomationName = "Actions" };
        var called = 0;
        using var first = new DrawingButton { Content = "First", Width = 92, Command = new Command(() => called++) };
        using var disabled = new DrawingButton { Content = "Disabled", Width = 92, Command = new Command(() => called++, () => false) };
        using var last = new DrawingButton { Content = "Last", Width = 92, Command = new Command(() => called++) };
        bar.Items.Add(first);
        bar.Items.Add(disabled);
        bar.Items.Add(last);
        using var scroll = new DrawingScrollViewer { Content = bar };
        scene.Content = scroll;
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        void Layout(double width) { bar.Width = width; scene.Measure(700, 320); scene.Arrange(new Rect(0, 0, 700, 320)); scene.UpdateLayout(); }
        void Press(Key key) { scene.OnKeyDown(new KeyEventArgs(key)); scene.OnKeyUp(new KeyEventArgs(key)); }

        Layout(410);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(bar));
        Assert.IsFalse(bar.HasOverflowItems);
        Assert.IsTrue(first.Focus());
        Press(Key.Right);
        Assert.AreSame(last, scene.FocusedElement);
        Press(Key.Enter);
        Assert.AreEqual(1, called);
        Assert.IsFalse(disabled.InvokeSemantic());

        Layout(158);
        var trigger = bar.OverflowButton!;
        var popup = bar.OverflowPopup!;
        Assert.AreSame(bar, DomNativeControlPolicy.NativeToolBarTriggerOwner(trigger));
        Assert.AreSame(trigger, scene.FocusedElement);
        Assert.IsTrue(bar.OverflowItems.Contains(last));
        Press(Key.Enter);
        scene.UpdateLayout();
        Assert.AreSame(bar, DomNativeControlPolicy.NativeToolBarPopupOwner(popup));
        Assert.AreSame(last, scene.FocusedElement);
        Press(Key.Escape);
        Assert.IsNull(DomNativeControlPolicy.NativeToolBarPopupOwner(popup));
        Assert.AreSame(trigger, scene.FocusedElement);

        Press(Key.Enter);
        Layout(410);
        Assert.IsFalse(bar.IsOverflowOpen);
        Assert.AreSame(last, scene.FocusedElement);
        Assert.AreSame(bar, last.LogicalParent);

        Layout(158);
        Assert.IsFalse(bar.IsOverflowOpen);
        Assert.AreSame(trigger, scene.FocusedElement);
        Layout(410);
        Assert.IsFalse(bar.HasOverflowItems);
        Assert.AreSame(last, scene.FocusedElement);
        Press(Key.Enter);
        Assert.AreEqual(2, called);
    }
}
