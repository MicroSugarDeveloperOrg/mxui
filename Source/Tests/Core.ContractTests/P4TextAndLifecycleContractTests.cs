using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: SelectableTextBlock standard members; Initialized / ActualThemeVariantChanged / ResourcesChanged.</summary>
[TestClass]
public class P4TextAndLifecycleContractTests
{
    private sealed class Clipboard : ITextClipboard
    {
        public bool IsTextSupported => true;
        internal readonly List<string?> Writes = new();
        public Task<bool> SetTextAsync(string? text) { Writes.Add(text); return Task.FromResult(true); }
        public Task<string?> GetTextAsync() => Task.FromResult<string?>(null);
    }

    [TestMethod]
    public async Task SelectionMembersNotifyAndCopyCanBeIntercepted()
    {
        using var scene = new DrawingScene();
        using var block = new DrawingSelectableTextBlock { Text = "Hello world", Width = 300, Height = 40 };
        var clipboard = new Clipboard(); scene.TextClipboard = clipboard;
        scene.Children.Add(block); scene.Arrange(new Rect(0, 0, 300, 40)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        block.Arrange(new Rect(0, 0, 300, 40)); Assert.IsTrue(block.Focus());
        var changed = new List<string?>(); ((INotifyPropertyChanged)block).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.IsFalse(block.CanCopy);

        block.SelectionStart = 0; block.SelectionEnd = 5;
        Assert.AreEqual("Hello", block.SelectedText);
        Assert.IsTrue(block.CanCopy);
        CollectionAssert.Contains(changed, nameof(DrawingTextBlock.SelectionEnd));
        CollectionAssert.Contains(changed, nameof(DrawingTextBlock.CanCopy));

        var handle = true;
        block.CopyingToClipboard += (_, e) => e.Handled = handle;
        Assert.IsFalse(await block.CopyAsync(), "A handled CopyingToClipboard skips the default copy.");
        Assert.AreEqual(0, clipboard.Writes.Count);
        handle = false;
        Assert.IsTrue(await block.CopyAsync());
        Assert.AreEqual("Hello", clipboard.Writes.Single());
    }

    [TestMethod]
    public void SelectionForegroundBrushRecolorsTheSelectedText()
    {
        using var scene = new DrawingScene();
        using var block = new DrawingSelectableTextBlock { Text = "MMMM MMMM", FontSize = 24, Foreground = new SolidColorBrush(Colors.Black),
            SelectionBrush = new SolidColorBrush(Colors.Transparent), SelectionForegroundBrush = new SolidColorBrush(Colors.Red) };
        scene.Children.Add(block); scene.Arrange(new Rect(0, 0, 200, 40)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        block.Measure(200, 40); block.Arrange(new Rect(0, 0, 200, 40)); Assert.IsTrue(block.Focus());
        var pixels = TestSnapshots.Capture(200, 40, ctx =>
        {
            block.Draw(ctx);
            block.SelectText(0, 4);
            block.Draw(ctx); block.Draw(ctx);
        }).CopyRgba32Pixels();
        bool Red(int x, int y) { var i = (y * 200 + x) * 4; return pixels[i] > 150 && pixels[i + 1] < 90 && pixels[i + 2] < 90 && pixels[i + 3] > 100; }
        bool AnyRed(int fromX, int toX) { for (var x = fromX; x < toX; x++) for (var y = 0; y < 40; y++) if (Red(x, y)) return true; return false; }
        Assert.IsTrue(AnyRed(0, 40), "The selected word is drawn in the selection foreground.");
        Assert.IsFalse(AnyRed(120, 200), "Unselected text keeps its foreground.");
    }

    [TestMethod]
    public void InitializedThemeVariantAndResourcesEvents()
    {
        using var root = new DrawingScene(); root.OnLoaded();
        using var child = new DrawingBorder();
        int initialized = 0, theme = 0, resources = 0;
        child.Initialized += (_, _) => initialized++;
        child.ActualThemeVariantChanged += (_, _) => theme++;
        child.ResourcesChanged += (_, _) => resources++;
        Assert.IsFalse(child.IsInitialized);

        root.Children.Add(child);
        Assert.IsTrue(child.IsInitialized); Assert.AreEqual(1, initialized, "Initialized when it first joins a logical tree.");
        root.Children.Remove(child); root.Children.Add(child);
        Assert.AreEqual(1, initialized, "Only once.");

        // Joining / leaving may already change the actual variant when the ambient application theme is not the default.
        theme = 0;
        root.ThemeVariant = "Dark";
        Assert.AreEqual(1, theme, "An inherited variant change is reported.");
        Assert.AreEqual("Dark", child.ActualThemeVariant.Key);

        var before = resources;
        child.Resources["accent"] = new SolidColorBrush(Colors.Red);
        Assert.IsTrue(resources > before, "A change in the element's own resources is reported.");
    }
}
