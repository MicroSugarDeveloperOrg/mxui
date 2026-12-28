using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML controls added in P1 batch 2 (thin additions over existing Mxui capability).</summary>
[TestClass]
public class AvaloniaP1Batch2ContractTests
{
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate() { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;

    [TestMethod]
    public void ToggleSplitAndHyperlinkButtonsExposeTheirStates()
    {
        using var toggle = new DrawingToggleSplitButton();
        var changed = 0; toggle.IsCheckedChanged += (_, _) => changed++;
        toggle.OnClick();
        Assert.IsTrue(toggle.IsChecked); Assert.AreEqual(1, changed);
        CollectionAssert.Contains(toggle.StyleStates.ToList(), "checked");
        toggle.OnClick(); Assert.IsFalse(toggle.IsChecked);

        using var link = new DrawingHyperlinkButton { NavigateUri = new Uri("https://example.com/docs") };
        Assert.IsFalse(link.IsVisited);
        link.OnClick();
        Assert.IsTrue(link.IsVisited, "Clicking a link marks it visited (opening goes through the external-open service).");
        CollectionAssert.Contains(link.StyleStates.ToList(), "visited");
    }

    [TestMethod]
    public void PathIconFillsWithForegroundUnlessFillIsSet()
    {
        using var icon = new DrawingPathIcon();
        Assert.AreEqual(ImageStretch.Uniform, icon.Stretch);
        var red = new SolidColorBrush(Color.FromArgb(255, 255, 0, 0)); var blue = new SolidColorBrush(Color.FromArgb(255, 0, 0, 255));
        icon.Foreground = red; Assert.AreSame(red, icon.Fill);
        icon.Fill = blue; icon.Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 255, 0));
        Assert.AreSame(blue, icon.Fill, "An explicit Fill wins.");
    }

    [TestMethod]
    public void ReversibleStackPanelArrangesInReverse()
    {
        using var stack = new DrawingReversibleStackPanel { ReverseOrder = true };
        var a = new DrawingBorder { Height = 10 }; var b = new DrawingBorder { Height = 20 };
        stack.Children.Add(a); stack.Children.Add(b);
        stack.Arrange(new Rect(0, 0, 100, 100)); stack.UpdateLayout();
        Assert.AreEqual(0d, b.LayoutRect.Y, "The last child comes first.");
        Assert.AreEqual(20d, a.LayoutRect.Y);
        stack.ReverseOrder = false; stack.UpdateLayout();
        Assert.AreEqual(0d, a.LayoutRect.Y);
    }

    [TestMethod]
    public void ArcAndSectorProduceGeometryWithinTheirBounds()
    {
        var arc = new ProbeArc { StartAngle = 0, SweepAngle = 270, StrokeThickness = 2 };
        var sector = new ProbeSector { StartAngle = -90, SweepAngle = 90 };
        foreach (var (shape, geometry) in new (DrawingShape, MicroSugar.Mxui.Rendering.DrawingGeometry?)[] { (arc, arc.Geometry(new Size(40, 20))), (sector, sector.Geometry(new Size(40, 20))) })
        {
            Assert.IsNotNull(geometry, shape.GetType().Name + " has geometry.");
            var bounds = geometry.Path.Bounds ?? throw new AssertFailedException(shape.GetType().Name + " geometry is empty.");
            Assert.IsTrue(bounds.X >= -0.01 && bounds.Y >= -0.01 && bounds.Right <= 40.01 && bounds.Bottom <= 20.01, $"{shape.GetType().Name} bounds {bounds}");
        }
    }

    private sealed class ProbeArc : DrawingArc { public MicroSugar.Mxui.Rendering.DrawingGeometry? Geometry(Size size) => CreateGeometry(size); }
    private sealed class ProbeSector : DrawingSector { public MicroSugar.Mxui.Rendering.DrawingGeometry? Geometry(Size size) => CreateGeometry(size); }

    public sealed class Task_ : System.ComponentModel.INotifyPropertyChanged
    {
        private bool _done;
        public bool Done { get => _done; set { _done = value; PropertyChanged?.Invoke(this, new(nameof(Done))); } }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    public void CheckBoxColumnReadsWritesAndRespectsReadOnly()
    {
        var items = new ObservableCollection<Task_> { new() { Done = true }, new() { Done = false } };
        var column = new DrawingDataGridCheckBoxColumn { Header = "Done",
            Binding = new DrawingDataGridValueAccessor<Task_, bool>(t => t.Done, (t, v) => t.Done = v, DrawingDataGridValueParsers.Boolean, nameof(Task_.Done)) };
        var first = (DrawingCheckBox)column.CellTemplate!.Create(items[0]);
        var second = (DrawingCheckBox)column.CellTemplate.Create(items[1]);
        Assert.AreEqual(true, first.IsChecked); Assert.AreEqual(false, second.IsChecked);
        second.IsChecked = true;
        Assert.IsTrue(items[1].Done, "Toggling writes through the column binding.");
        items[0].Done = false;
        Assert.AreEqual(false, first.IsChecked, "The cell follows item changes.");
        column.IsReadOnly = true;
        var locked = (DrawingCheckBox)column.CellTemplate.Create(items[0]);
        Assert.IsFalse(locked.IsEnabled, "Read-only columns cannot be toggled.");
        first.Dispose(); second.Dispose(); locked.Dispose();
    }

    [TestMethod]
    public void PipsPagerWindowsTheSelectionAndDrivesItsThemedParts()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); scene.OnLoaded();
        using var pager = new DrawingPipsPager { NumberOfPages = 10, MaxVisiblePips = 5 };
        scene.Children.Add(pager); pager.Arrange(new Rect(0, 0, 300, 40)); pager.UpdateLayout();
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, pager.VisiblePips.ToArray());
        Assert.IsFalse(pager.CanGoPrevious); Assert.IsTrue(pager.CanGoNext);
        CollectionAssert.Contains(pager.StyleStates.ToList(), "first-page");
        pager.SelectedPageIndex = 7;
        CollectionAssert.AreEqual(new[] { 5, 6, 7, 8, 9 }, pager.VisiblePips.ToArray(), "The window follows the selection.");
        var names = pager.TemplateNameScope!;
        var list = names.Get<DrawingListBox>("PART_PipsPagerList");
        Assert.AreEqual(2, list.SelectedIndex, "Page 7 is the third visible pip.");
        names.Get<DrawingButton>("PART_NextButton").OnClick();
        Assert.AreEqual(8, pager.SelectedPageIndex);
        list.SelectedIndex = 0;
        Assert.AreEqual(5, pager.SelectedPageIndex, "Selecting a pip selects its page.");
        pager.SelectedPageIndex = 99;
        Assert.AreEqual(9, pager.SelectedPageIndex, "Coerced to the last page.");
        CollectionAssert.Contains(pager.StyleStates.ToList(), "last-page");
        scene.Children.Remove(pager);
    }

    [TestMethod]
    public void ConvertedMarkupForTheNewControlsCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingDropDownButton Content="More" />
              <DrawingToggleSplitButton Content="Bold" IsChecked="True" />
              <DrawingHyperlinkButton Content="Docs" NavigateUri="https://example.com" />
              <DrawingPathIcon Data="M0,0 L10,10" />
              <DrawingReversibleStackPanel ReverseOrder="True" />
              <DrawingPipsPager NumberOfPages="5" />
              <DrawingArc StartAngle="0" SweepAngle="90" Width="20" Height="20" />
              <DrawingSector StartAngle="0" SweepAngle="90" Width="20" Height="20" />
              <DrawingSelectableTextBlock Text="copy" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

    [TestMethod]
    public void NewControlsGetAntThemesAndCheckBoxColumnsCompile()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); scene.OnLoaded();
        foreach (var control in new DrawingControl[] { new DrawingDropDownButton { Content = "More" }, new DrawingHyperlinkButton { Content = "Docs" },
            new DrawingToggleSplitButton { Content = "Bold" }, new DrawingSelectableTextBlock { Text = "x" }, new DrawingPathIcon() })
        {
            scene.Children.Add(control); control.Arrange(new Rect(0, 0, 120, 32)); control.UpdateLayout();
            if (control is DrawingTemplatedControl templated) Assert.IsNotNull(templated.TemplateNameScope, control.GetType().Name + " gets its Ant template."); if (control is DrawingPathIcon icon) Assert.AreEqual(16d, icon.Width, "PathIcon gets its Ant size.");
            scene.Children.Remove(control); control.Dispose();
        }
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingDataGrid><DrawingDataGrid.Columns><DrawingDataGridCheckBoxColumn Header="Done" IsThreeState="True" /></DrawingDataGrid.Columns></DrawingDataGrid>
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "new global::MicroSugar.Mxui.DrawControls.DrawingDataGridCheckBoxColumn()");
    }
}
