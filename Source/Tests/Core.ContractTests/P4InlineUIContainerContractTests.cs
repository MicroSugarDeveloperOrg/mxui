using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: InlineUIContainer - an element flowing inside a text block's text.</summary>
[TestClass]
public class P4InlineUIContainerContractTests
{
    [TestMethod]
    public void HostedElementIsAChildAndIsPlacedWhereTheTextReservedItsSpace()
    {
        TestSnapshots.Capture(400, 200, drawingContext =>
        {
            using var box = new DrawingBorder { Width = 30, Height = 12, Background = new SolidColorBrush(Colors.Red) };
            using var text = new DrawingTextBlock { IsSelectable = true, FontSize = 16, Foreground = new SolidColorBrush(Colors.Black), DataContext = "context" };
            var container = new DrawingInlineUIContainer(box);
            text.Inlines.Add(new DrawingRun("Hello "));
            text.Inlines.Add(container);
            text.Inlines.Add(new DrawingRun(" world"));

            Assert.AreSame(text, box.VisualParent, "The text block hosts the element.");
            Assert.AreSame(text, box.LogicalParent);
            Assert.AreEqual("context", box.DataContext, "The element inherits the text block's DataContext.");

            void Pass()
            {
                text.Measure(400, double.PositiveInfinity); text.Arrange(new Rect(0, 0, 400, Math.Max(20, text.DesiredSize.Height)));
                text.Draw(drawingContext);
            }
            Pass(); Pass(); Pass(); // measure -> text layout + placeholder position -> arrange the child
            Assert.AreEqual(new Size(30, 12), container.ReservedSize);
            Assert.AreEqual(30, box.LayoutRect.Width, 0.01); Assert.AreEqual(12, box.LayoutRect.Height, 0.01);
            Assert.IsTrue(box.LayoutRect.X > 10, $"After \"Hello \" (x = {box.LayoutRect.X}).");
            Assert.IsTrue(box.LayoutRect.Right < text.LayoutRect.Width, "Before the end of the text.");
            var baseline = text.BaselineOffset ?? double.NaN;
            Assert.AreEqual(baseline, box.LayoutRect.Bottom, 1.0, "The element's bottom sits on the text baseline.");

            text.SelectAll();
            var copied = RichTextTransfer.Import(text.CreateTransferData());
            Assert.IsNotNull(copied);
            Assert.AreEqual("Hello \uFFFC world", copied.Text);
            Assert.IsTrue(copied.Runs.All(run => run.InlineObject is null));

            text.Inlines.Remove(container);
            Assert.IsNull(box.VisualParent, "Removing the inline releases the element.");
        });
    }

    [TestMethod]
    public void InlineUIContainerMarkupCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing">
              <DrawingRun Text="Press " />
              <DrawingInlineUIContainer><DrawingButton Content="OK" /></DrawingInlineUIContainer>
              <DrawingRun Text=" to continue." />
            </DrawingTextBlock>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
