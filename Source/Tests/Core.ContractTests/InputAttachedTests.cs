using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard HotKeyManager.HotKey, KeyboardNavigation.TabOnceActiveElement and XYFocus engagement.</summary>
[TestClass]
public sealed class InputAttachedTests
{
    private static DrawingScene Scene(DrawingElement content)
    {
        var scene = new DrawingScene(null); scene.Children.Add(content);
        scene.Arrange(new Rect(0, 0, 600, 400)); content.Arrange(new Rect(0, 0, 600, 400));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        return scene;
    }
    private static DrawingButton Button(DrawingPanel parent, Rect rect)
    { var b = new DrawingButton { Theme = null, Width = rect.Width, Height = rect.Height }; parent.Children.Add(b); b.Arrange(rect); return b; }

    [TestMethod]
    public void HotKeyActivatesAButtonAnywhereInTheScene()
    {
        var root = new DrawingPanel(); var button = new DrawingButton { Theme = null }; root.Children.Add(button);
        var clicks = 0; button.Click += (_, _) => clicks++;
        DrawingHotKeyManager.SetHotKey(button, new KeyGesture(Key.S, ModifierKeys.Ctrl));
        using var scene = Scene(root);
        var press = new KeyEventArgs(Key.S, ModifierKeys.Ctrl); scene.OnKeyDown(press);
        Assert.AreEqual(1, clicks); Assert.IsTrue(press.Handled);
        scene.OnKeyDown(new KeyEventArgs(Key.D, ModifierKeys.Ctrl));
        Assert.AreEqual(1, clicks, "Other gestures do nothing.");
    }

    [TestMethod]
    public void TabOnceActiveElementIsTheOnceEntryPoint()
    {
        var root = new DrawingStack(); var before = new DrawingButton { Theme = null }; root.Children.Add(before);
        var group = new DrawingStack(); DrawingKeyboardNavigation.SetTabNavigation(group, KeyboardNavigationMode.Once); root.Children.Add(group);
        var first = new DrawingButton { Theme = null }; var second = new DrawingButton { Theme = null }; group.Children.Add(first); group.Children.Add(second);
        using var scene = Scene(root);
        second.Focus();
        Assert.AreSame(second, DrawingKeyboardNavigation.GetTabOnceActiveElement(group), "Focus updates the entry point.");
        DrawingKeyboardNavigation.SetTabOnceActiveElement(group, first);
        before.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Tab));
        Assert.AreSame(first, scene.FocusedElement, "A set entry point is used.");
    }

    [TestMethod]
    public void EngagementKeepsArrowsInsideUntilEscape()
    {
        var root = new DrawingPanel(); DrawingXYFocus.SetNavigationModes(root, XYFocusNavigationModes.Keyboard);
        var card = new DrawingPanel { Focusable = true }; root.Children.Add(card); card.Arrange(new Rect(0, 0, 300, 100));
        DrawingXYFocus.SetIsFocusEngagementEnabled(card, true);
        var inner = Button(card, new Rect(10, 10, 100, 40)); var innerRight = Button(card, new Rect(150, 10, 100, 40));
        var outside = Button(root, new Rect(400, 10, 100, 40));
        using var scene = Scene(root);
        card.Arrange(new Rect(0, 0, 300, 100)); inner.Arrange(new Rect(10, 10, 100, 40)); innerRight.Arrange(new Rect(150, 10, 100, 40)); outside.Arrange(new Rect(400, 10, 100, 40));
        card.Focus();
        scene.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreSame(outside, scene.FocusedElement, "Not engaged: the card is one stop.");
        card.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Return));
        Assert.IsTrue(DrawingXYFocus.GetIsFocusEngaged(card));
        scene.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreSame(inner, scene.FocusedElement, "Engaged: arrows enter the card.");
        scene.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreSame(innerRight, scene.FocusedElement);
        scene.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreSame(innerRight, scene.FocusedElement, "Arrows stay inside while engaged.");
        scene.OnKeyDown(new KeyEventArgs(Key.Escape));
        Assert.AreSame(card, scene.FocusedElement); Assert.IsFalse(DrawingXYFocus.GetIsFocusEngaged(card));
        card.Focus(); scene.OnKeyDown(new KeyEventArgs(Key.Return)); outside.Focus();
        Assert.IsFalse(DrawingXYFocus.GetIsFocusEngaged(card), "Focus leaving ends the engagement.");
    }
}

[TestClass]
public sealed class InputAttachedXamlTests
{
    [TestMethod]
    public void HotKeyAndEngagementCompileFromXaml()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" DrawingXYFocus.IsFocusEngagementEnabled="True">
              <DrawingButton Content="A" DrawingHotKeyManager.HotKey="Ctrl+S" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
