using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass]
public sealed class HarmonyOSAccessibilityTests
{
    [TestMethod]
    public void NavigationIsScopedAndIndependentOfInputFocus()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var first = new DrawingButton { Content = "First" };
        using var second = new DrawingTextBox { AutomationName = "Search" };
        using var third = new DrawingButton { Content = "Third" };
        scene.Children.Add(first);
        scene.Children.Add(second);
        scene.Children.Add(third);
        scene.Arrange(new Rect(0, 0, 1280, 840));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        first.Arrange(new Rect(10, 10, 150, 40));
        second.Arrange(new Rect(170, 10, 150, 40));
        third.Arrange(new Rect(10, 60, 150, 40));
        using var tree = new OhosAccessibilityTree();
        tree.Bridge.SetRoot(scene);
        int a = tree.Bridge.GetElementId(first), b = tree.Bridge.GetElementId(second), c = tree.Bridge.GetElementId(third);
        CollectionAssert.AreEqual(new[] { 0, a, b, c }, tree.FindById(0, 8).ToArray());
        CollectionAssert.AreEqual(new[] { b, 0, a, c }, tree.FindById(b, 3).ToArray());
        Assert.AreEqual(b, tree.Next(a, 16));
        Assert.AreEqual(a, tree.Next(b, 32));
        Assert.AreEqual(b, tree.Next(a, 8));
        Assert.AreEqual(a, tree.Next(b, 4));
        Assert.AreEqual(c, tree.Next(a, 2));
        Assert.AreEqual(a, tree.Next(c, 1));
        Assert.AreEqual(0, tree.Next(c, 16));
        Assert.IsTrue(tree.Execute(b, AccessibilityAction.Click));
        Assert.IsTrue(tree.Execute(a, AccessibilityAction.GainFocus));
        Assert.AreEqual(b, tree.Focused(0, 1));
        Assert.AreEqual(a, tree.Focused(0, 2));
        Assert.AreEqual(0, tree.Focused(c, 2));
        Assert.IsFalse(tree.Execute(b, AccessibilityAction.ClearFocus));
        var events = new List<AccessibilityEvent>();
        tree.Notify += (kind, _, _) => events.Add(kind);
        first.Content = "Renamed";
        third.Content = "Other";
        tree.Bridge.FlushUpdates();
        tree.Bridge.FlushUpdates();
        CollectionAssert.AreEqual(new[] { AccessibilityEvent.ContentUpdate }, events);
        CollectionAssert.AreEqual(new[] { a }, tree.Bridge.FindByText(0, "renamed"));
        scene.Children.Remove(first);
        tree.Bridge.FlushUpdates();
        Assert.AreEqual(0, tree.FocusId);
        Assert.IsTrue(events.Contains(AccessibilityEvent.FocusCleared));
        Assert.IsFalse(tree.Execute(a, AccessibilityAction.Click));
        Assert.IsFalse(tree.FindById(a, 15).Any());
    }

    [TestMethod]
    public void TextActionsHonorSelectionReadOnlyAndPassword()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var box = new DrawingTextBox { AutomationName = "Search" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 1280, 840));
        scene.OnLoaded();
        box.Arrange(new Rect(10, 10, 220, 44));
        using var tree = new OhosAccessibilityTree();
        tree.Bridge.SetRoot(scene);
        var id = tree.Bridge.GetElementId(box);
        Assert.IsTrue(tree.Execute(id, AccessibilityAction.SetText, "A😀B"));
        Assert.IsTrue(tree.Execute(id, AccessibilityAction.SelectText, start: 1, end: 3));
        Assert.AreEqual("😀", box.SelectedText);
        Assert.IsFalse(tree.Execute(id, AccessibilityAction.SetCursor, start: 5));
        Assert.IsTrue(tree.Execute(id, AccessibilityAction.SetCursor, start: 3));
        Assert.IsTrue(tree.Bridge.TryGetTextState(id, out var state));
        Assert.AreEqual(3, state.Caret);
        box.IsReadOnly = true;
        Assert.IsFalse(tree.Execute(id, AccessibilityAction.SetText, "replaced"));
        box.IsPassword = true;
        Assert.IsTrue(tree.Bridge.TryGetTextState(id, out state));
        Assert.IsTrue(state.IsPassword);
        Assert.AreNotEqual(box.Text, state.Text);
        Assert.AreEqual(0, tree.Bridge.FindByText(0, "😀").Length);
    }

    [TestMethod]
    public void SurfaceReplacementClearsFocusAndRejectsOldIds()
    {
        var input = new OhosSurfaceInput();
        using var scene = new DrawingScene();
        using var check = new DrawingCheckBox { Content = "Check" };
        scene.Children.Add(check);
        scene.Arrange(new Rect(0, 0, 1280, 840));
        scene.OnLoaded();
        check.Arrange(new Rect(10, 10, 220, 44));
        input.SetSemanticRoot(scene);
        using var tree = input.Semantics!;
        var id = tree.Bridge.GetElementId(check);
        Assert.IsTrue(tree.Execute(id, AccessibilityAction.Click));
        Assert.IsTrue(check.IsChecked == true);
        Assert.IsTrue(tree.Execute(id, AccessibilityAction.GainFocus));
        using var next = new DrawingScene();
        input.SetSemanticRoot(next);
        Assert.AreEqual(0, tree.FocusId);
        Assert.IsFalse(tree.Execute(id, AccessibilityAction.Click));
        input.SetSemanticRoot(null);
        Assert.IsFalse(tree.Exists(0));
    }

    [TestMethod]
    public void RangeActionsAndLiveRegionsRespectEnabledStateAndDetach()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var slider = new DrawingSlider { Minimum = 0, Maximum = 100, Value = 20, AutomationName = "Volume" };
        DrawingAutomation.SetLiveSetting(slider, AutomationLiveSetting.Polite);
        scene.Children.Add(slider);
        scene.Arrange(new Rect(0, 0, 1280, 840));
        scene.OnLoaded();
        slider.Arrange(new Rect(10, 10, 300, 48));
        using var tree = new OhosAccessibilityTree();
        var spoken = new List<string>();
        tree.Notify += (kind, _, text) =>
        {
            if (kind == AccessibilityEvent.Announce) spoken.Add(text!);
        };
        tree.Bridge.SetRoot(scene);
        var id = tree.FindById(0, 4).Last();
        Assert.IsTrue(tree.Execute(id, AccessibilityAction.Forward));
        Assert.IsTrue(slider.Value > 20);
        Assert.IsTrue(tree.Execute(id, AccessibilityAction.Backward));
        Assert.AreEqual(20d, slider.Value);
        slider.AutomationName = "Playback volume";
        tree.Bridge.FlushUpdates();
        Assert.IsTrue(scene.Announce(slider, "Playing"));
        slider.IsEnabled = false;
        Assert.IsFalse(tree.Execute(id, AccessibilityAction.Forward));
        tree.Bridge.SetRoot(null);
        scene.Announce(slider, "Detached");
        CollectionAssert.AreEqual(new[] { "Playback volume", "Playing" }, spoken);
    }

    [TestMethod]
    public void ScrollActionsPageTheScrollableAxisAndRespectModalScope()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var content = new DrawingBorder { MinHeight = 3000 };
        using var scroll = new DrawingScrollViewer { Content = content };
        using var anchor = new DrawingButton { Content = "Open" };
        scene.Children.Add(scroll);
        scene.Children.Add(anchor);
        scene.Arrange(new Rect(0, 0, 1280, 840));
        scene.OnLoaded();
        anchor.Arrange(new Rect(10, 10, 200, 48));
        scroll.Measure(800, 600);
        scroll.Arrange(new Rect(10, 80, 800, 600));
        using var tree = new OhosAccessibilityTree();
        tree.Bridge.SetRoot(scene);
        var id = tree.Bridge.GetElementId(scroll);
        Assert.IsTrue(tree.Execute(id, AccessibilityAction.Forward));
        Assert.IsTrue(scroll.VerticalOffset > 0);
        Assert.IsTrue(tree.Execute(id, AccessibilityAction.Backward));
        Assert.AreEqual(0d, scroll.VerticalOffset);
        Assert.IsTrue(tree.Execute(id, AccessibilityAction.GainFocus));
        using var modal = new DrawingDrawer { Content = new DrawingButton { Content = "Dialog" } };
        Assert.IsTrue(modal.Show(anchor));
        scene.UpdateLayout();
        tree.Bridge.FlushUpdates();
        Assert.AreEqual(0, tree.FocusId);
        Assert.IsFalse(tree.Exists(id));
        Assert.IsFalse(tree.Execute(id, AccessibilityAction.Forward));
        modal.Close();
        scene.UpdateLayout();
        Assert.IsTrue(tree.Exists(id));
    }

    [TestMethod]
    public void BoundsRoundOutwardsInSurfacePixelsWithoutAddingWindowInsets()
    {
        Assert.AreEqual(0, OhosAccessibilityProvider.LocalId(-1));
        var root = OhosAccessibilityProvider.RootNode(new Size(1280, 840));
        Assert.AreEqual(0, root.Id);
        Assert.AreEqual(-2100000, root.ParentId);
        Assert.IsTrue(root.IsEnabled && !root.IsOffscreen);
        Assert.AreEqual(1000, OhosAccessibilityProvider.LocalId(1000));
        Span<int> rect = stackalloc int[4];
        OhosAccessibilityProvider.SurfaceRect(new Rect(1.1, 2.1, 10, 10),
            new RenderSurfaceInfo(new Size(1280, 840), 1920, 1680, 1.5, 2, 1), rect);
        CollectionAssert.AreEqual(new[] { 1, 4, 17, 25 }, rect.ToArray());
        Assert.AreEqual("Checkbox", OhosAccessibilityProvider.Component(DrawingSemanticRole.CheckBox));
    }

    [TestMethod, TestCategory("Performance")]
    public void PrefetchDoesNotExpandLogicalCollectionAndSearchIncludesOffscreenItems()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var list = new DrawingListBox { Theme = null,
            ItemsSource = Enumerable.Range(0, 10000).Select(i => "item " + i).ToArray() };
        scene.Children.Add(list);
        scene.Arrange(new Rect(0, 0, 1280, 840));
        scene.OnLoaded();
        list.Arrange(new Rect(10, 60, 500, 600));
        using var tree = new OhosAccessibilityTree();
        tree.Bridge.SetRoot(scene);
        var owner = tree.Bridge.GetElementId(list);
        var before = tree.FindById(0, 8).ToArray();
        Assert.IsTrue(before.Contains(owner) && before.Length < 500);
        var found = tree.Bridge.FindByText(owner, "item 9999");
        Assert.AreEqual(1, found.Length);
        Assert.IsFalse(before.Contains(found[0]));
        CollectionAssert.AreEqual(before, tree.FindById(0, 8).ToArray());
        var clock = Stopwatch.StartNew();
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        int hits = 0;
        for (var i = 0; i < 10000; i++)
            if (tree.Exists(owner)) hits++;
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        clock.Stop();
        Console.WriteLine($"10000 cached accessibility queries, {before.Length} presented: {clock.Elapsed.TotalMilliseconds:F3} ms, {bytes} bytes");
        Assert.AreEqual(10000, hits);
        Assert.IsTrue(bytes < 1024 * 1024);
    }
}
