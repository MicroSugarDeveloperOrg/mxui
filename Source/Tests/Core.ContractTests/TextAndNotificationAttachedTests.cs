using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard inline Background, TextSearch.Text and NotificationCard.CloseOnClick.</summary>
[TestClass]
public sealed class TextAndNotificationAttachedTests
{
    [TestMethod]
    public void InlineBackgroundHighlightsOnlyItsRun()
    {
        var block = new DrawingTextBlock { Theme = null, Foreground = new SolidColorBrush(Colors.Black) };
        block.Inlines.Add(new DrawingRun { Text = "plain " });
        block.Inlines.Add(new DrawingRun { Text = "marked", Background = new SolidColorBrush(Color.FromRgb(255, 255, 0)) });
        block.Measure(300, 60); block.Arrange(new Rect(0, 0, 300, 60));
        var pixels = TestSnapshots.Capture(300, 60, ctx => block.Draw(ctx)).CopyRgba32Pixels();
        int left = int.MaxValue, count = 0;
        for (var y = 0; y < 60; y++) for (var x = 0; x < 300; x++)
        { var i = (y * 300 + x) * 4; if (pixels[i] > 240 && pixels[i + 1] > 240 && pixels[i + 2] < 30) { count++; left = Math.Min(left, x); } }
        Assert.IsTrue(count > 100, "The run is highlighted.");
        Assert.IsTrue(left > 20, "Only the marked run, after the plain text.");
    }

    [TestMethod]
    public void TextSearchTextIsTheItemsSearchText()
    {
        var item = new DrawingButton { Content = "🍎" };
        DrawingItemTextSearch.SetText(item, "Apple");
        Assert.AreEqual("Apple", DrawingItemTextSearch.GetText(item));
    }

    [TestMethod]
    public void ACloseOnClickButtonClosesItsCard()
    {
        using var scene = new DrawingScene { IsReducedMotionPreferred = true };
        using var theme = AntDesignStyles.Attach(scene);
        var manager = new DrawingNotificationManager(); scene.Children.Add(manager);
        scene.Arrange(new(0, 0, 800, 600)); scene.OnLoaded();
        var dismiss = new DrawingButton { Content = "Dismiss" };
        DrawingNotificationCard.SetCloseOnClick(dismiss, true);
        var card = manager.Show(dismiss, expiration: TimeSpan.Zero)!;
        Assert.IsFalse(card.IsClosed);
        dismiss.OnClick();
        Assert.IsTrue(card.IsClosed, "Clicking the marked button closes the card.");
    }
}

[TestClass]
public sealed class TextAndNotificationXamlTests
{
    [TestMethod]
    public void ConvertedTextAndCardSettingsCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing">
              <DrawingButton Content="x" DrawingItemTextSearch.Text="Apple" DrawingNotificationCard.CloseOnClick="True" />
              <DrawingTextBlock><DrawingRun Text="a" Background="Yellow" /></DrawingTextBlock>
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
