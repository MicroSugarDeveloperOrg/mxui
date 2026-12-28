using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: TextBox SelectionForegroundBrush; ComboBox SelectionBoxItemTemplate; AutoCompleteBox
/// CaretIndex / ClearSelectionOnLostFocus.</summary>
[TestClass]
public class P4EditorMembersContractTests
{
    private sealed class Surface(IDrawingContext drawing) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(240, 40), 240, 40, 1, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Session(drawing);
        private sealed class Session(IDrawingContext context) : IDrawingSession { public IDrawingContext Context => context; public void Dispose() { } }
    }

    [TestMethod]
    public void TextBoxSelectedTextUsesTheSelectionForeground()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingTextBox { Text = "MMMM MMMM", FontSize = 24, Foreground = new SolidColorBrush(Colors.Black),
            SelectionBrush = new SolidColorBrush(Colors.Transparent), SelectionForegroundBrush = new SolidColorBrush(Colors.Red), Padding = Thickness.Zero };
        // Compare foreground colors, not RGB fringes of subpixel glyph masks.
        DrawingRenderOptions.SetTextRenderingMode(box, TextRenderingMode.Alias);
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 240, 40)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        box.Measure(240, 40); box.Arrange(new Rect(0, 0, 240, 40)); Assert.IsTrue(box.Focus());
        box.Selection = new TextSelection(0, 4);
        Rect first = default, second = default, last = default;
        var pixels = TestSnapshots.Capture(240, 40, drawing =>
        {
            var renderer = scene.CreateRenderer(); var surface = new Surface(drawing);
            renderer.Attach(surface); renderer.Resize(surface.Info);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.IsTrue(box.TryGetSemanticTextGeometry(out var geometry));
            Assert.IsTrue(geometry.TryGetCaretBounds(0, out first));
            Assert.IsTrue(geometry.TryGetCaretBounds(5, out second));
            Assert.IsTrue(geometry.TryGetCaretBounds(9, out last));
            renderer.Detach();
        }).CopyRgba32Pixels();
        bool Red(int x, int y) { var i = (y * 240 + x) * 4; return pixels[i] > 150 && pixels[i + 1] < 90 && pixels[i + 2] < 90 && pixels[i + 3] > 100; }
        bool AnyRed(int fromX, int toX) { for (var x = fromX; x < toX; x++) for (var y = 0; y < 40; y++) if (Red(x, y)) return true; return false; }
        var inked = 0; for (var i = 3; i < pixels.Length; i += 4) if (pixels[i] > 100) inked++;
        Assert.IsTrue(AnyRed(0, 50));
        Assert.IsFalse(AnyRed(140, 240), "Unselected text keeps its foreground.");
        Assert.IsTrue(first.X < second.X && second.X < last.X);
        Assert.IsTrue(AnyRed(Math.Max(0, (int)first.X), Math.Min(240, (int)second.X)), $"The selected word is drawn in the selection foreground (inked pixels {inked}, focused {box.IsFocused}, selection {box.Selection.Start}-{box.Selection.End}).");
        Assert.IsFalse(AnyRed(Math.Max(0, (int)Math.Ceiling(second.X)), Math.Min(240, (int)Math.Ceiling(last.X))), "Unselected text keeps its foreground.");
    }

    [TestMethod]
    public void ComboSelectionBoxUsesItsOwnTemplate()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        var boxTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Text = "[" + item + "]" });
        using var combo = new DrawingComboBox { ItemsSource = new[] { "a", "b" }, SelectionBoxItemTemplate = boxTemplate, SelectedIndex = 1 };
        scene.Children.Add(combo); scene.Arrange(new Rect(0, 0, 300, 100)); combo.Arrange(new Rect(0, 0, 200, 32)); scene.OnLoaded(); scene.UpdateLayout();
        var selection = combo.TemplateNameScope!.Get<DrawingDataContentPresenter>("PART_SelectionBox");
        Assert.AreSame(boxTemplate, selection.ContentTemplate);
        Assert.AreEqual("b", selection.Content);
    }

    [TestMethod]
    public void AutoCompleteForwardsEditorMembers()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingAutoCompleteBox { ClearSelectionOnLostFocus = false };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 300, 100)); box.Arrange(new Rect(0, 0, 200, 32)); scene.OnLoaded(); scene.UpdateLayout();
        var editor = box.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox");
        Assert.IsFalse(editor.ClearSelectionOnLostFocus);
        box.ClearSelectionOnLostFocus = true;
        Assert.IsTrue(editor.ClearSelectionOnLostFocus);
        editor.Text = "hello";
        box.CaretIndex = 3;
        Assert.AreEqual(3, editor.CaretIndex); Assert.AreEqual(3, box.CaretIndex);
    }
}
