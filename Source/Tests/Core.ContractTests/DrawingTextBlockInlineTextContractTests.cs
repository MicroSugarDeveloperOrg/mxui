using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>As in WPF, TextBlock.Text reads the plain text of its inlines and setting Text replaces them.</summary>
[TestClass]
public class DrawingTextBlockInlineTextContractTests
{
    [TestMethod]
    public void TextReadsInlinesAndNotifiesWhenTheyChange()
    {
        using var block = new DrawingTextBlock();
        var notified = new List<string?>();
        block.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingTextBlock.Text)) notified.Add(block.Text); };
        var value = new DrawingRun("21.5");
        var bold = new DrawingBold(); bold.Inlines.Add(new DrawingRun("Step 2"));
        block.Inlines.Add(bold);
        block.Inlines.Add(new DrawingRun(": "));
        block.Inlines.Add(value);
        block.Inlines.Add(new DrawingLineBreak());
        block.Inlines.Add(new DrawingRun("done"));
        Assert.AreEqual("Step 2: 21.5\ndone", block.Text);
        Assert.AreEqual("Step 2: 21.5\ndone", block.GetValue(DrawingTextBlock.TextProperty), "The property value, not only the accessor");
        value.Text = "22.0";
        Assert.AreEqual("Step 2: 22.0\ndone", block.Text);
        Assert.AreEqual("Step 2: 22.0\ndone", notified[^1], "Inline edits notify Text");
        block.Inlines.RemoveAt(0);
        Assert.AreEqual(": 22.0\ndone", block.Text);
        block.Inlines.Clear();
        Assert.IsNull(block.Text, "Without inlines Text has no value again");
        Assert.IsNull(block.RichText);
    }

    [TestMethod]
    public void InlineBindingsAndHostedElementsReadAsText()
    {
        using var panel = new DrawingPanel();
        using var block = new DrawingTextBlock();
        panel.Children.Add(block);
        panel.DataContext = new Model { Name = "Pump" };
        var run = new DrawingRun();
        block.Inlines.Add(new DrawingRun("Name: "));
        block.Inlines.Add(run);
        block.BindInline(run, DrawingRun.TextProperty, null,
            new DrawingBindingPathSegment(typeof(Model), static source => ((Model)source).Name, nameof(Model.Name)));
        Assert.AreEqual("Name: Pump", block.Text);
        panel.DataContext = new Model { Name = "Valve" };
        Assert.AreEqual("Name: Valve", block.Text);
        // A hosted element has no text of its own.
        using var icon = new DrawingBorder { Width = 8, Height = 8 };
        block.Inlines.Add(new DrawingInlineUIContainer { Child = icon });
        Assert.AreEqual("Name: Valve", block.Text);
    }

    [TestMethod]
    public void SettingTextReplacesInlines()
    {
        using var block = new DrawingTextBlock();
        block.Inlines.Add(new DrawingRun("old"));
        block.Text = "new";
        Assert.AreEqual(0, block.Inlines.Count);
        Assert.AreEqual("new", block.Text);
        Assert.IsNull(block.RichText, "The plain text renders again");
        // Adding inlines afterwards shows them; a local Text value keeps precedence for the property, as a local value does.
        block.ClearValue(DrawingTextBlock.TextProperty);
        block.Inlines.Add(new DrawingRun("again"));
        Assert.AreEqual("again", block.Text);
    }

    private sealed class Model { public string? Name { get; init; } }
}
