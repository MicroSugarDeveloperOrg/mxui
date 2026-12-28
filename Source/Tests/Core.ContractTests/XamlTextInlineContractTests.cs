using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML text inlines (Run, Span, Bold, Italic, Underline, LineBreak) on a text block.</summary>
[TestClass]
public class XamlTextInlineContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private const string Head = """<DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">""";

    private (int Code, string Generated, string Errors) Probe(string body)
    {
        var result = TemplatePartAliasContractTests.Compile(Head + body + "</DrawingStack>");
        TestContext.WriteLine(result.Code == 0 ? "OK" : result.Errors.Split('\n').FirstOrDefault(line => line.Contains("MXUI")) ?? result.Errors);
        return result;
    }

    [TestMethod]
    public void InlineMarkupCompilesIntoInlines()
    {
        var nested = Probe("""<DrawingTextBlock><DrawingRun Text="Hello " /><DrawingBold><DrawingRun Text="world" /></DrawingBold></DrawingTextBlock>""");
        Assert.AreEqual(0, nested.Code, nested.Errors);
        StringAssert.Contains(nested.Generated, ".Inlines.Add(");
        StringAssert.Contains(nested.Generated, "new global::MicroSugar.Mxui.DrawControls.DrawingBold()");

        var mixed = Probe("""<DrawingTextBlock>  Hello   <DrawingBold>big  world</DrawingBold><DrawingLineBreak /><DrawingItalic>there</DrawingItalic>  </DrawingTextBlock>""");
        Assert.AreEqual(0, mixed.Code, mixed.Errors);
        StringAssert.Contains(mixed.Generated, ".Inlines.Add(\"Hello \");", "Bare text becomes a run; whitespace collapses and the outer edges trim.");
        StringAssert.Contains(mixed.Generated, ".Inlines.Add(\"big world\");");

        var formatted = Probe("""<DrawingTextBlock><DrawingRun Text="x" FontWeight="Bold" FontSize="18" Foreground="Red" TextDecorations="Underline, Strikethrough" /></DrawingTextBlock>""");
        Assert.AreEqual(0, formatted.Code, formatted.Errors);
        StringAssert.Contains(formatted.Generated, "TextDecorationKind.Underline | global::MicroSugar.Mxui.Rendering.TextDecorationKind.Strikethrough");

        var bound = Probe("""<DrawingTextBlock x:DataType="DrawingTextBlock"><DrawingRun Text="{Binding Text}" /></DrawingTextBlock>""");
        Assert.AreEqual(0, bound.Code, bound.Errors);
        StringAssert.Contains(bound.Generated, ".BindInline(", "Run bindings use the text block's DataContext.");

        Assert.AreNotEqual(0, Probe("""<DrawingTextBlock Text="x"><DrawingRun Text="y" /></DrawingTextBlock>""").Code, "Text and inline content conflict.");
        Assert.AreNotEqual(0, Probe("""<DrawingTextBlock><DrawingRun Text="x" TextDecorations="Baseline" /></DrawingTextBlock>""").Code, "Unsupported decorations are build errors.");
    }

    [TestMethod]
    public void UnderlineAndStrikethroughAreDrawnWithTheText()
    {
        int[] InkRows(TextDecorationKind decorations)
        {
            var pixels = TestSnapshots.Capture(160, 40, ctx =>
            {
                ctx.FillRectangle(new Rect(0, 0, 160, 40), MicroSugar.Mxui.Media.Colors.White);
                using var block = new DrawingTextBlock { Foreground = new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Colors.Black), TextStyle = new FontDescriptor(null, 20) };
                block.Inlines.Add(new DrawingRun("Mxui") { TextDecorations = decorations });
                block.Measure(160, 40); block.Arrange(new Rect(0, 0, 160, 40));
                block.Draw(ctx);
            }).CopyRgba32Pixels();
            var rows = new int[40];
            for (var y = 0; y < 40; y++) for (var x = 0; x < 160; x++) if (pixels[(y * 160 + x) * 4] < 96) rows[y]++;
            return rows;
        }
        var plain = InkRows(TextDecorationKind.None);
        var underline = InkRows(TextDecorationKind.Underline);
        var strike = InkRows(TextDecorationKind.Strikethrough);
        Assert.IsTrue(underline.Sum() > plain.Sum(), $"The underline adds ink (plain {plain.Sum()}, underline {underline.Sum()}, strike {strike.Sum()}).");
        Assert.IsTrue(strike.Sum() > plain.Sum(), "The strikethrough adds ink.");
        int Lowest(int[] rows, int[] baseline) => Enumerable.Range(0, 40).Where(y => rows[y] - baseline[y] > 10).DefaultIfEmpty(-1).Max();
        Assert.IsTrue(Lowest(underline, plain) > Lowest(strike, plain), "The underline sits below the strikethrough.");
    }

    [TestMethod]
    public void TextBlockTextDecorationsDecorateThePlainText()
    {
        int Ink(TextDecorationKind decorations)
        {
            var pixels = TestSnapshots.Capture(160, 40, ctx =>
            {
                ctx.FillRectangle(new Rect(0, 0, 160, 40), MicroSugar.Mxui.Media.Colors.White);
                using var block = new DrawingTextBlock { Text = "Mxui", TextDecorations = decorations, Foreground = new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Colors.Black), TextStyle = new FontDescriptor(null, 20) };
                block.Measure(160, 40); block.Arrange(new Rect(0, 0, 160, 40));
                block.Draw(ctx);
            }).CopyRgba32Pixels(); var ink = 0;
            for (var i = 0; i < 160 * 40; i++) if (pixels[i * 4] < 96) ink++;
            return ink;
        }
        Assert.IsTrue(Ink(TextDecorationKind.Underline) > Ink(TextDecorationKind.None), "TextBlock.TextDecorations underlines plain text.");
        Assert.IsTrue(Ink(TextDecorationKind.Underline | TextDecorationKind.Strikethrough) > Ink(TextDecorationKind.Underline));
        var compiled = Probe("""<DrawingTextBlock Text="x" TextDecorations="Strikethrough" />""");
        Assert.AreEqual(0, compiled.Code, compiled.Errors);
    }

    [TestMethod]
    public void ConvertedInlineMarkupCompiles()
    {
        // Converter output for: <TextBlock>Hello <Bold>bold</Bold>, <Italic>italic</Italic> and <Underline>…</Underline><LineBreak/><Run …/></TextBlock>
        var result = Probe("""<DrawingTextBlock>Hello <DrawingBold>bold</DrawingBold>, <DrawingItalic>italic</DrawingItalic> and <DrawingUnderline>underlined</DrawingUnderline><DrawingLineBreak /><DrawingRun Text="red" Foreground="Red" FontSize="18" TextDecorations="Strikethrough" /></DrawingTextBlock>""");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, ".Inlines.Add(\", \");", "Text between inlines keeps its spaces.");
        StringAssert.Contains(result.Generated, ".Inlines.Add(\" and \");");
    }

    [TestMethod]
    public void RunBindingsFollowTheTextBlockDataContext()
    {
        using var block = new DrawingTextBlock();
        var run = new DrawingRun(); block.Inlines.Add("Hi "); block.Inlines.Add(run);
        block.BindInline(run, DrawingRun.TextProperty, null,
            new DrawingBindingPathSegment(typeof(Person), person => ((Person)person).Name, nameof(Person.Name)));
        var model = new Person { Name = "Ada" };
        block.DataContext = model;
        Assert.AreEqual("Hi Ada", block.RichText!.Text);
        model.Name = "Grace";
        Assert.AreEqual("Hi Grace", block.RichText!.Text, "A bound run updates the text block.");
    }

    private sealed class Person : System.ComponentModel.INotifyPropertyChanged
    {
        private string _name = "";
        public string Name { get => _name; set { _name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); } }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    public void InlinesFlattenIntoRichTextWithInheritedFormatting()
    {
        using var block = new DrawingTextBlock { TextStyle = new FontDescriptor(null, 14) };
        var bold = new DrawingBold(); bold.Inlines.Add("world"); var underline = new DrawingUnderline(); underline.Inlines.Add("!"); bold.Inlines.Add(underline);
        block.Inlines.Add("Hello "); block.Inlines.Add(bold); block.Inlines.Add(new DrawingLineBreak()); block.Inlines.Add(new DrawingRun("next") { FontSize = 20 });
        var document = block.RichText!;
        Assert.AreEqual("Hello world!\nnext", document.Text);
        Assert.IsNull(document.Runs[0].Style.Font, "Plain runs use the text block font.");
        Assert.AreEqual(FontWeight.Bold, document.Runs[1].Style.Font!.Weight);
        Assert.AreEqual(FontWeight.Bold, document.Runs[2].Style.Font!.Weight, "Nested runs inherit the span's weight.");
        Assert.AreEqual(TextDecorationKind.Underline, document.Runs[2].Style.Decorations);
        Assert.AreEqual(20d, document.Runs[^1].Style.Font!.FontSize);
        ((DrawingRun)bold.Inlines[0]).Text = "everyone";
        Assert.AreEqual("Hello everyone!\nnext", block.RichText!.Text, "Changing an inline rebuilds the text.");
        block.Inlines.Clear();
        Assert.IsNull(block.RichText, "Without inlines the text block uses Text / RichText again.");
    }
}
