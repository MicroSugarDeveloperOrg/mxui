using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingButtonContractTests
{
    [TestMethod]
    public void PlatformDefaultRendererAppliesOnlyWithoutApplicationDecorator()
    {
        using (var platform = new Fixture(provideDefaultRenderer: true))
            Assert.AreEqual(1, platform.Host.DefaultRendererDecorations);
        var explicitDecorations = 0;
        using (var application = new Fixture(provideDefaultRenderer: true, rendererDecorator: renderer =>
            {
                explicitDecorations++;
                return renderer;
            }))
        {
            Assert.AreEqual(1, explicitDecorations);
            Assert.AreEqual(0, application.Host.DefaultRendererDecorations);
        }
    }

    [TestMethod]
    public void ContentAdapterBindsAndClearsOptionalSemanticRoot()
    {
        using var fixture = new Fixture();
        Assert.AreSame(fixture.Scene, fixture.Host.SemanticRoot);
        Assert.AreSame(fixture.Button, DrawingSemanticTree.GetChildren(fixture.Host.SemanticRoot!).Single());
        fixture.Adapter.Dispose();
        Assert.IsNull(fixture.Host.SemanticRoot);
        Assert.IsFalse(fixture.Scene.IsDisposed);
    }

    [TestMethod]
    public void SemanticBridgeKeepsLiveIdentityAndRejectsStaleActivation()
    {
        using var first = new DrawingScene();
        using var firstButton = new DrawingButton { Content = "First" };
        firstButton.Arrange(new Rect(5, 7, 80, 24));
        first.Children.Add(firstButton);
        var changes = 0;
        using var bridge = new DrawingSemanticBridge(() => changes++);
        bridge.SetRoot(first);
        var firstNode = bridge.Snapshot().Single();
        Assert.AreEqual("First", firstNode.Name);
        Assert.AreEqual(new Rect(5, 7, 80, 24), firstNode.Bounds);
        Assert.AreEqual(firstNode.Id, bridge.Snapshot().Single().Id);
        firstButton.AutomationName = "Accessible first";
        Assert.AreEqual("Accessible first", bridge.Snapshot().Single().Name);
        var clicks = 0;
        firstButton.Click += (_, _) => clicks++;
        Assert.IsTrue(bridge.Invoke(firstNode.Id));
        Assert.AreEqual(1, clicks);
        firstButton.IsEnabled = false;
        Assert.IsFalse(bridge.Invoke(firstNode.Id));
        Assert.AreEqual(1, clicks);
        bridge.SetRoot(null);
        Assert.IsFalse(bridge.Invoke(firstNode.Id));
        using var second = new DrawingScene();
        using var secondButton = new DrawingButton { Content = "Second" };
        secondButton.Arrange(new Rect(0, 0, 40, 20));
        second.Children.Add(secondButton);
        bridge.SetRoot(second);
        var secondNode = bridge.Snapshot().Single();
        Assert.AreNotEqual(firstNode.Id, secondNode.Id);
        Assert.IsFalse(bridge.Invoke(firstNode.Id));
        second.Dispose();
        Assert.IsNull(bridge.Root);
        Assert.AreEqual(0, bridge.Snapshot().Count);
        Assert.IsTrue(changes >= 3);
    }

    [TestMethod]
    public void SemanticSnapshotFastBoundsMatchLiveGeometryForAffineTransforms()
    {
        using var scene = new DrawingScene(null);
        using var panel = new DrawingPanel();
        using var button = new DrawingButton { Content = "transformed" };
        scene.Children.Add(panel); panel.Children.Add(button);
        panel.Arrange(new Rect(13, 17, 200, 100));
        button.Arrange(new Rect(5, 7, 40, 20));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        foreach (var transform in new[] { DrawingTransform.Identity, DrawingTransform.Scaling(-2, 3),
            DrawingTransform.Rotation(0.35), new DrawingTransform(1, 0.2, 0.3, 1, 4, 6) })
        {
            panel.RenderTransform = transform;
            var expected = DrawingSemanticTree.GetBounds(scene, button)!.Value;
            var actual = bridge.Snapshot().Single().Bounds;
            Assert.AreEqual(expected.X, actual.X, 1e-9);
            Assert.AreEqual(expected.Y, actual.Y, 1e-9);
            Assert.AreEqual(expected.Width, actual.Width, 1e-9);
            Assert.AreEqual(expected.Height, actual.Height, 1e-9);
        }
    }

    [TestMethod]
    public void ImageAlternativeTextIsReadOnlySemanticsAndDecorativeImagesAreHidden()
    {
        using var scene = new DrawingScene();
        using var image = new DrawingImageView();
        image.Arrange(new Rect(4, 6, 30, 20));
        scene.Children.Add(image);
        using var bridge = new DrawingSemanticBridge(() => { });
        bridge.SetRoot(scene);

        Assert.AreEqual(0, bridge.Snapshot().Count); // An unnamed image must not be announced.
        image.AlternativeText = "Map of the route";
        var node = bridge.Snapshot().Single();
        Assert.AreEqual(DrawingSemanticRole.Image, node.Role);
        Assert.AreEqual("Map of the route", node.Name);
        Assert.AreEqual(new Rect(4, 6, 30, 20), node.Bounds);
        Assert.IsFalse(node.IsFocusable);
        Assert.IsFalse(bridge.Invoke(node.Id));
        Assert.AreEqual(new Rect(4, 6, 30, 20), DrawingSemanticTree.GetBounds(scene, image));

        image.IsDecorative = true;
        Assert.AreEqual(0, bridge.Snapshot().Count);
        Assert.IsNull(DrawingSemanticTree.GetBounds(scene, image));
        Assert.IsFalse(bridge.Invoke(node.Id));
        image.IsDecorative = false;
        Assert.AreEqual(node.Id, bridge.Snapshot().Single().Id);
        image.AlternativeText = "  ";
        Assert.AreEqual(0, bridge.Snapshot().Count);
    }

    [TestMethod]
    public void TextBoxSemanticsExposeLiveTextSelectionAndGuardEdits()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀B", AutomationName = "Search" };
        box.Arrange(new Rect(4, 5, 140, 28));
        scene.Children.Add(box);
        using var bridge = new DrawingSemanticBridge(() => { });
        bridge.SetRoot(scene);
        var node = bridge.Snapshot().Single();
        Assert.AreEqual(DrawingSemanticRole.TextBox, node.Role);
        Assert.AreEqual("Search", node.Name);
        Assert.IsFalse(bridge.TryGetTextGeometry(node.Id, out _));
        Assert.IsTrue(bridge.TryMapTextBounds(node.Id, new Rect(6, 2, 10, 8), out var mapped));
        Assert.AreEqual(new Rect(10, 7, 10, 8), mapped);
        Assert.IsTrue(bridge.TryGetTextEditor(node.Id, out var liveEditor));
        Assert.AreSame(box, liveEditor);
        Assert.IsTrue(bridge.SetSelection(node.Id, 1, 3));
        Assert.IsTrue(bridge.TryGetTextState(node.Id, out var state));
        Assert.AreEqual(new MicroSugar.Mxui.Input.TextSelection(1, 2), state.Selection);
        Assert.AreEqual(3, state.Caret);
        Assert.IsTrue(bridge.SetSelection(node.Id, 2, 2)); // Inside the surrogate pair.
        Assert.IsTrue(bridge.TryGetTextState(node.Id, out state));
        Assert.AreEqual(1, state.Caret);
        Assert.IsFalse(bridge.SetSelection(node.Id, -1, 0));
        Assert.IsTrue(bridge.SetSelection(node.Id, 1, 3));
        Assert.IsTrue(bridge.SetText(node.Id, "中文"));
        Assert.AreEqual("中文", box.Text);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("A😀B", box.Text);
        Assert.AreEqual(new MicroSugar.Mxui.Input.TextSelection(1, 2), box.Selection);

        box.IsReadOnly = true;
        Assert.IsTrue(bridge.TryGetTextState(node.Id, out state));
        Assert.IsTrue(state.IsReadOnly);
        Assert.IsFalse(bridge.SetText(node.Id, "blocked"));
        Assert.IsFalse(bridge.SetText(node.Id, "line\nbreak"));
        scene.Children.Remove(box);
        Assert.IsFalse(bridge.TryGetTextEditor(node.Id, out _));
        Assert.IsFalse(bridge.TryGetTextGeometry(node.Id, out _));
        Assert.IsFalse(bridge.TryMapTextBounds(node.Id, new Rect(0, 0, 1, 1), out _));
        Assert.IsFalse(bridge.TryGetTextState(node.Id, out _));
        Assert.IsFalse(bridge.SetSelection(node.Id, 0, 0));
        Assert.IsFalse(bridge.SetText(node.Id, "stale"));
    }

    [TestMethod]
    public void SemanticRangeReplacementIsAtomicAndKeepsUnicodeBoundaries()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀e\u0301B" };
        box.Arrange(new Rect(0, 0, 180, 30));
        scene.Children.Add(box);
        using var bridge = new DrawingSemanticBridge(() => { });
        bridge.SetRoot(scene);
        var id = bridge.Snapshot().Single().Id;
        Assert.IsTrue(bridge.ReplaceTextRange(id, 1, 4, "中文"));
        Assert.AreEqual("A中文B", box.Text);
        Assert.AreEqual(new MicroSugar.Mxui.Input.TextSelection(3, 0), box.Selection);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("A😀e\u0301B", box.Text);

        var before = box.Selection;
        Assert.IsFalse(bridge.ReplaceTextRange(id, 2, 1, "x")); // Half a surrogate pair.
        Assert.IsFalse(bridge.ReplaceTextRange(id, 1, 3, "x")); // Half a combining sequence.
        Assert.IsFalse(bridge.ReplaceTextRange(id, 1, 2, "line\nbreak"));
        Assert.AreEqual("A😀e\u0301B", box.Text);
        Assert.AreEqual(before, box.Selection);
        Assert.IsTrue(bridge.ReplaceTextRange(id, 1, 2, "😀")); // No-op keeps history clean.
        Assert.IsFalse(box.CanUndo);
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(box.Focus());
        box.OnTextComposition(new MicroSugar.Mxui.Input.TextCompositionEventArgs("拼"));
        Assert.IsFalse(bridge.ReplaceTextRange(id, 1, 2, "x"));
        box.OnTextComposition(new MicroSugar.Mxui.Input.TextCompositionEventArgs(string.Empty));
        box.IsReadOnly = true;
        Assert.IsFalse(bridge.ReplaceTextRange(id, 1, 2, "x"));
        box.IsReadOnly = false;
        scene.Children.Remove(box);
        Assert.IsFalse(bridge.ReplaceTextRange(id, 1, 2, "x"));
    }

    [TestMethod]
    public void VisibleRangeReplacementCommitsImePreviewAsOneUndoStep()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀BC" };
        box.Arrange(new Rect(0, 0, 180, 30));
        scene.Children.Add(box);
        using var bridge = new DrawingSemanticBridge(() => { });
        bridge.SetRoot(scene);
        var id = bridge.Snapshot().Single().Id;
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(box.Focus());
        box.Selection = new MicroSugar.Mxui.Input.TextSelection(1, 2);
        box.OnTextComposition(new MicroSugar.Mxui.Input.TextCompositionEventArgs("中文"));
        Assert.IsTrue(bridge.ReplaceTextEditingRange(id, 2, 1, "🌟"));
        Assert.AreEqual("A中🌟BC", box.Text);
        Assert.IsNull(box.EditingState!.Composition);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("A😀BC", box.Text);
        Assert.IsFalse(box.CanUndo);

        box.OnTextComposition(new MicroSugar.Mxui.Input.TextCompositionEventArgs("😀"));
        Assert.IsFalse(bridge.ReplaceTextEditingRange(id, 2, 1, "x"));
        Assert.AreEqual("A😀BC", box.Text);
        Assert.AreEqual("😀", box.CompositionText);
        box.OnTextComposition(new MicroSugar.Mxui.Input.TextCompositionEventArgs(string.Empty));
        Assert.IsTrue(bridge.ReplaceTextEditingRange(id, 1, 2, "中文"));
        Assert.AreEqual("A中文BC", box.Text);
        scene.Children.Remove(box);
        Assert.IsFalse(bridge.ReplaceTextEditingRange(id, 0, 1, "x"));
    }
}
