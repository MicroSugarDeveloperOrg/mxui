using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingThemeRetirementWorkTests
{
    [TestMethod]
    public void ExplicitNullThemeDoesNotRebuildImplicitObserversOnEveryAncestryNotification()
    {
        using var target = new DrawingButton { Theme = null };
        var subscriptions = 0; var thread = Environment.CurrentManagedThreadId;
        using var sink = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Resources.Subscribe.Theme") subscriptions++; });
        using (DrawingStyles.BeginUpdate())
            for (var i = 0; i < 100; i++) target.OnAncestryChanged();
        Console.WriteLine($"Explicit-null theme observer rebuilds: {subscriptions}");
        Assert.AreEqual(0, subscriptions, "Explicit-null presentation has no implicit lookup observers to rewire.");
        Assert.IsNull(target.TemplateRoot);
    }

    [TestMethod]
    public void SuspendedPresentationCoalescesObserversAndRemountReadsTheNewScope()
    {
        using var first = new DrawingScene(null); using var second = new DrawingScene(null);
        first.Resources[typeof(DrawingButton)] = Theme(17);
        second.Resources[typeof(DrawingButton)] = Theme(29);
        using var target = new DrawingButton(); first.Children.Add(target); first.OnLoaded(); second.OnLoaded();
        Assert.AreEqual(17d, target.Width);
        first.Children.Remove(target);
        var subscriptions = 0; var thread = Environment.CurrentManagedThreadId;
        using var sink = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Resources.Subscribe.Theme") subscriptions++; });
        using (DrawingStyles.BeginUpdate())
            for (var i = 0; i < 100; i++) target.OnAncestryChanged();
        Console.WriteLine($"Suspended theme observer rebuilds: {subscriptions}");
        Assert.IsLessThanOrEqualTo(1, subscriptions);
        first.Resources[typeof(DrawingButton)] = Theme(23);
        Assert.AreEqual(17d, target.Width, "A suspended presentation retains its existing theme instance.");
        second.Children.Add(target);
        Assert.AreEqual(29d, target.Width);
        second.Resources[typeof(DrawingButton)] = Theme(31);
        Assert.AreEqual(31d, target.Width, "The new lookup scope must remain observed after remount.");
    }

    private sealed class KeyButton : DrawingButton
    { internal Type? Key; public override Type StyleKey => Key ?? typeof(DrawingButton); }

    [TestMethod]
    public void ExplicitThemeStillValidatesAChangedCustomStyleKey()
    {
        using var target = new KeyButton { Theme = Theme(17) };
        Assert.AreEqual(17d, target.Width);
        target.Key = typeof(DrawingTextBox);
        Assert.Throws<Exception>(target.OnAncestryChanged);
        target.Key = typeof(DrawingButton); target.OnAncestryChanged();
        Assert.AreEqual(17d, target.Width);
    }

    private static DrawingControlTheme Theme(double width) => new(typeof(DrawingButton),
        new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new DrawingStyleSetter(DrawingElement.WidthProperty, width)])]));
}
