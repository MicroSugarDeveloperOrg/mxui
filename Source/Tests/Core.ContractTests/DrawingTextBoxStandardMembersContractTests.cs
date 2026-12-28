using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 TextBox: standard members Mxui did not have under another name.</summary>
[TestClass]
public class DrawingTextBoxStandardMembersContractTests
{
    private static (DrawingScene Scene, DrawingTextBox Box) Focused(string text = "")
    {
        var scene = new DrawingScene();
        var box = new DrawingTextBox { Text = text };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 300, 100)); scene.OnLoaded();
        box.Arrange(new Rect(0, 0, 300, 100)); scene.OnGotFocus(EventArgs.Empty); box.Focus();
        return (scene, box);
    }

    [TestMethod]
    public void AssignedTextKeepsTheCaretAndANewBoxStartsAtItsBeginning()
    {
        using var box = new DrawingTextBox { Text = "A long line that does not fit" };
        Assert.AreEqual(0, box.CaretIndex, "The start of the text is shown first.");
        box.CaretIndex = 6; box.Text = "a long line that does not fit";
        Assert.AreEqual(6, box.CaretIndex, "A corrected value does not move the caret of the person typing.");
        box.Text = "abc"; Assert.AreEqual(3, box.CaretIndex);
        box.Text = "abcdef"; Assert.AreEqual(3, box.CaretIndex);
        box.RichText = RichTextDocument.FromText("ab"); Assert.AreEqual(2, box.CaretIndex);
    }

    [TestMethod]
    public void MaxLengthCutsTypedAndPastedTextButNotAssignedText()
    {
        var (scene, box) = Focused();
        using (scene)
        {
            box.MaxLength = 5;
            box.OnTextInput(new TextInputEventArgs("abc"));
            box.OnTextInput(new TextInputEventArgs("defgh"));
            Assert.AreEqual("abcde", box.Text, "Typed input is cut to MaxLength.");
            box.OnTextInput(new TextInputEventArgs("x"));
            Assert.AreEqual("abcde", box.Text);
            box.SelectionStart = 0; box.SelectionEnd = 2;
            box.OnTextInput(new TextInputEventArgs("XYZ"));
            Assert.AreEqual("XYcde", box.Text, "Replacing a selection frees its length.");
            box.Text = "assigned longer text";
            Assert.AreEqual("assigned longer text", box.Text, "Like the standard control, MaxLength limits input only.");
        }
    }

    [TestMethod]
    public void CaretAndSelectionMembers()
    {
        var (scene, box) = Focused("hello world");
        using (scene)
        {
            box.CaretIndex = 5;
            Assert.AreEqual(5, box.CaretIndex); Assert.AreEqual(0, box.Selection.Length);
            box.SelectionStart = 6; box.SelectionEnd = 11;
            Assert.AreEqual("world", box.SelectedText);
            Assert.IsTrue(box.CanCopy); Assert.IsTrue(box.CanCut); Assert.IsTrue(box.CanPaste);
            box.CaretIndex = 999;
            Assert.AreEqual(11, box.CaretIndex, "Indices clamp to the text.");
        }
    }

    [TestMethod]
    public void TabNewLineAndUndoSettings()
    {
        var (scene, box) = Focused();
        using (scene)
        {
            box.AcceptsReturn = true; box.AcceptsTab = true; box.NewLine = "\r\n";
            box.OnTextInput(new TextInputEventArgs("a"));
            box.OnKeyDown(new KeyEventArgs(Key.Tab, ModifierKeys.None));
            box.OnKeyDown(new KeyEventArgs(Key.Return, ModifierKeys.None));
            Assert.AreEqual("a\t\r\n", box.Text);

            box.IsUndoEnabled = false;
            box.OnTextInput(new TextInputEventArgs("b"));
            Assert.IsFalse(box.Undo(), "With undo disabled nothing is recorded.");
            box.IsUndoEnabled = true; box.UndoLimit = 1;
            box.OnTextInput(new TextInputEventArgs("c"));
            box.OnTextInput(new TextInputEventArgs(" d"));
            Assert.IsTrue(box.Undo()); Assert.IsFalse(box.Undo(), "UndoLimit keeps one step.");
        }
    }

    [TestMethod]
    public void ClipboardEventsCanCancelAndTextChangingPrecedesTextChanged()
    {
        var (scene, box) = Focused("abc");
        using (scene)
        {
            var log = new List<string>();
            box.TextChanging += (_, _) => log.Add("changing");
            box.TextChanged += (_, _) => log.Add("changed");
            box.CuttingToClipboard += (_, e) => { log.Add("cutting"); e.Handled = true; };
            box.SelectionStart = 0; box.SelectionEnd = 3;
            Assert.IsFalse(box.CutAsync().GetAwaiter().GetResult(), "A handled event cancels the cut.");
            Assert.AreEqual("abc", box.Text);
            box.OnTextInput(new TextInputEventArgs("z"));
            CollectionAssert.AreEqual(new[] { "cutting", "changing", "changed" }, log);
        }
    }

    [TestMethod]
    public void FocusLossSelectionAndLineLimits()
    {
        var (scene, box) = Focused("hello");
        using (scene)
        {
            box.SelectionStart = 0; box.SelectionEnd = 5;
            var other = new DrawingTextBox(); scene.Children.Add(other); other.Arrange(new Rect(0, 0, 10, 10));
            other.Focus();
            Assert.AreEqual(5, box.Selection.Length, "Mxui keeps the selection by default.");
            box.ClearSelectionOnLostFocus = true; box.Focus(); box.SelectionStart = 0; box.SelectionEnd = 5; other.Focus();
            Assert.AreEqual(0, box.Selection.Length);

            box.LineHeight = 20;
            box.MinLines = 4; box.Measure(300, 1000);
            Assert.IsTrue(box.DesiredSize.Height >= 80, "MinLines raises the height to four lines.");
            box.MinLines = 0; box.AcceptsReturn = true; box.MaxLines = 1; box.Measure(300, 1000);
            Assert.IsTrue(box.DesiredSize.Height < 60, "MaxLines caps the height (one 20px line plus chrome, below the 80px multiline default).");
        }
    }

    [TestMethod]
    public void XamlSetsTheNewMembers()
    {
        var result = TemplatePartAliasContractTests.Compile("""<DrawingTextBox xmlns="urn:mxui:drawing" MaxLength="10" AcceptsTab="True" MinLines="2" MaxLines="5" UndoLimit="20" CaretBlinkInterval="0:0:0.5" />""");
        Assert.AreEqual(0, result.Code, result.Errors);
        // Converter output for <TextBox Watermark=… TextWrapping=… RevealPassword=… CaretIndex=…> and a TextBlock with standard enum values.
        result = TemplatePartAliasContractTests.Compile("""<DrawingStack xmlns="urn:mxui:drawing"><DrawingTextBox Placeholder="Name" MaxLength="20" AcceptsTab="True" Wrapping="Wrap" IsPasswordRevealed="False" CaretIndex="2" /><DrawingTextBlock Text="a" Wrapping="Wrap" Trimming="CharacterEllipsis" TextAlignment="End" /></DrawingStack>""");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, ".CaretIndex = 2;");
        // Element-valued object slots also reach built-in controls (Expander.Header with an element).
        result = TemplatePartAliasContractTests.Compile("""<DrawingExpander xmlns="urn:mxui:drawing"><DrawingExpander.Header><DrawingStack><DrawingTextBlock Text="H" /></DrawingStack></DrawingExpander.Header></DrawingExpander>""");
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}

/// <summary>P4 ScrollViewer: size-style members over the per-axis offsets.</summary>
[TestClass]
public class DrawingScrollViewerStandardMembersContractTests
{
    [TestMethod]
    public void OffsetExtentAndChangesReflectTheScrollState()
    {
        using var viewer = new DrawingScrollViewer { Content = new DrawingBorder { Width = 500, Height = 1000 }, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        viewer.Measure(200, 100); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        Assert.AreEqual(1000d, viewer.Extent.Height, 1);
        Assert.AreEqual(new Size(viewer.ViewportWidth, viewer.ViewportHeight), viewer.LargeChange);
        viewer.Offset = new Point(50, 300);
        Assert.AreEqual(300d, viewer.Offset.Y, 0.5);
        Assert.AreEqual(viewer.ScrollableExtent, viewer.ScrollBarMaximum.Y, 1e-9);
    }
}
