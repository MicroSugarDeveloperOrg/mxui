using System.ComponentModel;
using System.Diagnostics;
using MicroSugar.Mxui;
using MicroSugar.Mxui.CSharpMarkup;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static MicroSugar.Mxui.CSharpMarkup.UI;
using static MarkupProbe.Generated.ProbeUI;
[assembly: GenerateMarkup(typeof(MarkupProbe.ProbeButton), Namespace = "MarkupProbe.Generated", ClassName = "ProbeUI")]
namespace MarkupProbe;
public sealed class ProbeButton : DrawingButton
{
    public static readonly BindableProperty<ProbeButton, double> LevelProperty = BindableProperty<ProbeButton, double>.Create(nameof(Level), 0);
    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public override Type StyleKey => typeof(DrawingButton);
}
[TestClass]
public class MarkupTests
{
    [TestMethod]
    public void FluentListProjectsAnItemWithoutReplacingIt()
    {
        var item = new Model { Value = "Alpha" };
        var binding = DrawingStyleBinding.DataContext(null,
            new DrawingBindingPathSegment(typeof(Model), static o => ((Model)o).Value, nameof(Model.Value)));
        using var list = new DrawingListBox()
            .Set(DrawingListBox.DisplayMemberBindingProperty, binding)
            .Set(DrawingListBox.AlternationCountProperty, 3);
        list.ItemsSource = new[] { item };
        list.SelectedIndex = 0;
        Assert.AreSame(item, list.SelectedItem);
        Assert.AreSame(binding, list.DisplayMemberBinding);
        Assert.AreEqual(3, list.AlternationCount);
    }

    [TestMethod] public void FluentTreeKeepsRealControlsAndStrongBinding()
    {
        var model = new Model();
        var input = Input().Width(220).Bind(DrawingTextBox.TextProperty, TypedBinding.Create(model, static m => m.Value, nameof(Model.Value), static (m, value) => m.Value = value));
        var tree = VStack(Text("name").FontSize(20), HStack(input, Button("save"))).Spacing(12);
        Assert.AreEqual(typeof(DrawingStack), tree.GetType()); Assert.AreSame(input, ((DrawingStack)tree.Children[1]).Children[0]);
        model.Value = "from VM"; Assert.AreEqual("from VM", input.Text);
        input.Text = "from editor"; Assert.AreEqual("from editor", model.Value);
    }
    [TestMethod]
    public void GeneratedFactoriesExposeInheritedLayoutProperties()
    {
        DrawingTextBox input = Input().UseLayoutRounding(true).Text("retained");

        Assert.IsTrue(input.UseLayoutRounding);
        Assert.AreEqual("retained", input.Text);
    }

    [TestMethod] public void ThirdPartyFactoryKeepsInheritedAndNewProperties()
    {
        ProbeButton button = ProbeButton().Content("custom").Width(150).Level(.75).IsLoading(false);
        Assert.AreEqual(.75, button.Level); Assert.AreEqual("custom", button.Content); Assert.AreEqual(typeof(DrawingButton), button.StyleKey);
    }
    [TestMethod] public void InvalidCompositionDoesNotAdoptEarlierChildren()
    {
        var child = Text("detached"); var parent = VStack();
        Assert.Throws<ArgumentException>(() => parent.Children(child, child)); Assert.IsNull(child.VisualParent); Assert.AreEqual(0, parent.Children.Count);
        var attached = VStack(child);
        Assert.Throws<ArgumentException>(() => parent.Children(Text("fresh"), child)); Assert.AreSame(attached, child.VisualParent); Assert.AreEqual(0, parent.Children.Count);
        Assert.Throws<ArgumentException>(() => attached.Children(attached));
    }
    [TestMethod] public void ResourceBindingTracksUpdatesAndLocalValueCanReplaceIt()
    {
        var text = Text().Resource("size", 18d).DynamicResource(DrawingElement.FontSizeProperty, "size");
        Assert.AreEqual(18d, text.FontSize); text.Resources["size"] = 24d; Assert.AreEqual(24d, text.FontSize);
        text.ClearBinding(DrawingElement.FontSizeProperty); text.FontSize(30); text.Resources["size"] = 36d; Assert.AreEqual(30d, text.FontSize);
    }
    [TestMethod] public void GridPlacementAndTypedTemplateUseExistingContracts()
    {
        var text = Text("cell").Cell(1, 1, 2, 1);
        var grid = Grid(text).Rows(GridLength.Auto, GridLength.Star(1)).Columns(GridLength.Pixels(80), GridLength.Star(1));
        Assert.AreEqual(1, DrawingGrid.GetRow(text)); Assert.AreEqual(2, DrawingGrid.GetRowSpan(text)); Assert.AreEqual(2, grid.RowDefinitions.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => text.Cell(2, -1)); Assert.AreEqual(1, DrawingGrid.GetRow(text));
        var template = Template<Model>(m => Text(m.Value)); Assert.IsTrue(template.Match(new Model())); Assert.IsFalse(template.Match("wrong"));
        Assert.AreEqual("", ((DrawingTextBlock)template.Create(new Model())).Text);
    }
    [TestMethod] public void ConstructionHasNoWrapperTreeOrDisproportionateAllocation()
    {
        static DrawingStack Manual() { var stack = new DrawingStack { Spacing = 8 }; for (int i = 0; i < 96; i++) stack.Children.Add(new DrawingButton { Content = "action" }); return stack; }
        static DrawingStack Fluent() => VStack().Spacing(8).Children(Enumerable.Range(0, 96).Select(_ => Button("action")));
        Manual(); Fluent();
        static (long Bytes, double Milliseconds) Run(Func<DrawingStack> create) { long start = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew(); for(int i=0;i<25;i++) Assert.AreEqual(96, create().Children.Count); clock.Stop(); return (GC.GetAllocatedBytesForCurrentThread()-start,clock.Elapsed.TotalMilliseconds); }
        var baseline = Run(Manual); var markup = Run(Fluent);
        Console.WriteLine($"96 buttons x25; manual={baseline}; markup={markup}");
        Assert.IsLessThan(baseline.Bytes * 1.5, markup.Bytes); Assert.IsLessThan(5000d, markup.Milliseconds);
    }
    private sealed class Model : INotifyPropertyChanged
    {
        private string value = "";
        public string Value { get => value; set { this.value = value; PropertyChanged?.Invoke(this, new(nameof(Value))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
