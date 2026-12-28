using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class AntDesignInputAppearanceWorkTests
{
    [TestMethod]
    public void OneThemeTransactionDoesNotReapplyTheEntireInputForEveryPaletteToken()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingTextBox { Text = "中文 😀" };
        scene.Children.Add(box); scene.OnLoaded(); box.Measure(400, 100);
        var heightWrites = 0;
        box.BindablePropertySetCompleted += property => { if (property == DrawingElement.HeightProperty) heightWrites++; };
        foreach (var variant in new[] { "dark", "light", "dark" })
        {
            heightWrites = 0;
            using (DrawingStyles.BeginUpdate()) scene.ThemeVariant = variant;
            Console.WriteLine($"Appearance {variant}: Height writes={heightWrites}");
            Assert.IsLessThanOrEqualTo(2, heightWrites,
                $"{variant}: {heightWrites} repeated Height contributions for one settled appearance.");
            Assert.AreEqual(32d, box.Height);
            Assert.IsTrue(box.TryFindResource("antd.text", out var ink));
            Assert.AreSame(ink, box.Foreground);
            Assert.AreEqual("中文 😀", box.Text);
        }
    }

    [TestMethod]
    public void DirectInputStateAndLocalOverridesRemainSynchronous()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingTextBox { Text = "editable" };
        scene.Children.Add(box); scene.OnLoaded(); box.Measure(400, 100);
        box.IsEnabled = false;
        Assert.IsTrue(box.TryFindResource("antd.text-disabled", out var disabled));
        Assert.AreSame(disabled, box.Foreground);
        box.IsEnabled = true;
        box.Height = 77; box.Padding = new Thickness(19, 2);
        using (DrawingStyles.BeginUpdate())
        {
            InputAssist.SetSize(box, InputSize.Large);
            scene.ThemeVariant = "dark";
            InputAssist.SetSize(box, InputSize.Small);
        }
        Assert.AreEqual(77d, box.Height); Assert.AreEqual(new Thickness(19, 2), box.Padding);
        box.ClearValue(DrawingElement.HeightProperty); Assert.AreEqual(24d, box.Height);
        box.ClearValue(DrawingTextBox.PaddingProperty); Assert.AreEqual(7d, box.Padding.Left);
        box.Text = "";
        Assert.IsFalse(box.TemplateNameScope!.Get<DrawingButton>("PART_ClearButton").IsVisible);
    }

    [TestMethod]
    public void PendingAppearanceDoesNotResurrectAnUnloadedTemplateAndRemountKeepsText()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingTextBox { Text = "keep" };
        scene.Children.Add(box); scene.OnLoaded(); box.Measure(400, 100);
        using (DrawingStyles.BeginUpdate())
        {
            InputAssist.SetSize(box, InputSize.Large);
            scene.Children.Remove(box);
        }
        Assert.IsTrue(double.IsNaN(box.Height), "An unloaded presenter must withdraw its appearance.");
        scene.Children.Add(box); box.Measure(400, 100);
        Assert.AreEqual("keep", box.Text); Assert.AreEqual(40d, box.Height);
        Assert.IsFalse(box.TemplateRoot!.IsDisposed);
    }
}
