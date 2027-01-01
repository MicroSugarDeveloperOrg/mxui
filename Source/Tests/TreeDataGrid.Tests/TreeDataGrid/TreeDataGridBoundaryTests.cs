using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class TreeDataGridBoundaryTests
{
    private static DrawingHierarchicalTreeDataGridSource<TreeDataGridSourceTests.Node> Tree(params TreeDataGridSourceTests.Node[] rows)
    {
        var source = new DrawingHierarchicalTreeDataGridSource<TreeDataGridSourceTests.Node>(new ObservableCollection<TreeDataGridSourceTests.Node>(rows));
        source.Columns.Add(new DrawingTreeDataGridHierarchicalExpanderColumn { Inner = new DrawingTreeDataGridTextColumn { Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(node => node.Name) }, ChildrenBinding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, ObservableCollection<TreeDataGridSourceTests.Node>>(node => node.Children) });
        return source;
    }

    [TestMethod]
    public void MovingBranchesPreservesOccurrenceSelectionAndManualExpansion()
    {
        var a = new TreeDataGridSourceTests.Node("A");
        a.Children.Add(new("A.0"));
        var b = new TreeDataGridSourceTests.Node("B");
        var c = new TreeDataGridSourceTests.Node("C");
        using var source = Tree(a, b, c);
        using var grid = new DrawingTreeDataGrid
        {
            Source = source
        };
        source.Expand(0);
        source.RowSelection!.SelectedIndex = new(0, 0);
        Assert.IsTrue(grid.MoveRows(new DrawingTreeDataGridIndexPath[] { 0 }, 2, DrawingTreeDataGridRowDropPosition.After));
        CollectionAssert.AreEqual(new[] { "B", "C", "A", "A.0" }, source.Rows.Select(row => ((TreeDataGridSourceTests.Node)row.Model!).Name).ToArray());
        Assert.IsTrue(source.IsExpanded(2));
        Assert.AreEqual(new DrawingTreeDataGridIndexPath(2, 0), source.RowSelection.SelectedIndex);
        Assert.AreEqual("A.0", source.RowSelection.SelectedItem!.Name);
        Assert.IsTrue(grid.MoveRows(new DrawingTreeDataGridIndexPath[] { 2 }, 0, DrawingTreeDataGridRowDropPosition.Inside));
        source.Expand(0);
        Assert.AreEqual(new DrawingTreeDataGridIndexPath(0, 0, 0), source.RowSelection.SelectedIndex);
        Assert.IsTrue(source.IsExpanded(new(0, 0)));
    }

    [TestMethod]
    public void MovingAnOccurrenceIntoTheSameModelThroughAnotherBranchRejectsCycles()
    {
        var repeated = new TreeDataGridSourceTests.Node("same");
        using var source = Tree(repeated, repeated);
        using var grid = new DrawingTreeDataGrid
        {
            Source = source
        };
        Assert.IsFalse(grid.MoveRows(new DrawingTreeDataGridIndexPath[] { 0 }, 1, DrawingTreeDataGridRowDropPosition.Inside));
        Assert.AreEqual(2, source.Rows.Count);
        Assert.AreEqual(0, repeated.Children.Count);
    }

    [TestMethod]
    public void CellSelectionFollowsColumnReorderAndRemovedRowsRetainTheOldEventPayload()
    {
        var a = new TreeDataGridSourceTests.Node("a");
        var rows = new ObservableCollection<TreeDataGridSourceTests.Node>
        {
            a,
            new("b")
        };
        using var source = new DrawingFlatTreeDataGridSource<TreeDataGridSourceTests.Node>(rows);
        source.Columns.Add(new DrawingTreeDataGridTextColumn());
        source.Columns.Add(new DrawingTreeDataGridTextColumn());
        var selection = new DrawingTreeDataGridCellSelectionModel<TreeDataGridSourceTests.Node>(source);
        source.Selection = selection;
        selection.SelectedIndex = new(0, 0);
        source.Columns.Move(0, 1);
        Assert.AreEqual(new DrawingTreeDataGridCellIndex(1, 0), selection.SelectedIndex);
        DrawingTreeDataGridSelectionChangedEventArgs<TreeDataGridSourceTests.Node>? change = null;
        selection.SelectionChanged += (_, args) => change = args;
        rows.RemoveAt(0);
        Assert.IsNotNull(change);
        Assert.AreSame(a, change.DeselectedItems.Single());
        Assert.AreEqual(0, selection.Count);
    }

    // as in WPF, FallbackValue and TargetNullValue are shown as given; StringFormat only formats source values.
    [TestMethod]
    public void BindingStringFormatSkipsFallbackAndTargetNullValues()
    {
        var model = new TreeDataGridSourceTests.Node("12.5");
        var binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(node => node.Name).WithOptions(new DrawingBindingValueOptions(true, "--", true, "N/A", stringFormat: "{0} °C"));
        Assert.AreEqual("12.5 °C", binding.Read(model));
        Assert.AreEqual("--", binding.Read(null));
        model.Name = null!;
        Assert.AreEqual("N/A", binding.Read(model));
    }

    [TestMethod]
    public void BindingFallbackNullConversionAndOneTimeRemainStaticAndReversible()
    {
        var model = new TreeDataGridSourceTests.Node("12");
        var binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(node => node.Name, (node, value) => node.Name = value).WithOptions(new DrawingBindingValueOptions(true, "missing", true, "empty", new DrawingBindingValueConverter(value => "[" + value + "]", value => ((string)value!)[1..^1]), mode: BindingMode.TwoWay));
        Assert.AreEqual("[12]", binding.Read(model));
        Assert.AreEqual("missing", binding.Read(null));
        binding.Write(model, "[updated]");
        Assert.AreEqual("updated", model.Name);
        var once = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(node => node.Name).WithOptions(new(false, null, false, null, mode: BindingMode.OneTime));
        Assert.AreEqual("updated", once.Read(model));
        model.Name = "later";
        Assert.AreEqual("updated", once.Read(model));
    }

    [TestMethod]
    public void SourceSelectionConfigurationSurvivesControlAttachment()
    {
        using var source = new DrawingFlatTreeDataGridSource<string>(new[] { "a", "b" });
        source.Columns.Add(new DrawingTreeDataGridTextColumn());
        var cells = new DrawingTreeDataGridCellSelectionModel<string>(source)
        {
            SingleSelect = false
        };
        source.Selection = cells;
        cells.SelectedIndex = new(0, 1);
        using var grid = new DrawingTreeDataGrid
        {
            Source = source
        };
        Assert.AreSame(cells, grid.Selection);
        Assert.IsFalse(cells.SingleSelect);
        Assert.AreEqual(new DrawingTreeDataGridIndexPath(1), grid.SelectedIndex);
    }

    [TestMethod]
    public void RowMoveRemapsUnselectedAnchorsAndCancelsWithRollbackWhenSourceIsReplaced()
    {
        var roots = new ObservableCollection<string>
        {
            "a",
            "b",
            "c"
        };
        using var source = new DrawingFlatTreeDataGridSource<string>(roots);
        using var grid = new DrawingTreeDataGrid
        {
            Source = source
        };
        source.RowSelection!.AnchorIndex = 2;
        Assert.IsTrue(grid.MoveRows(new DrawingTreeDataGridIndexPath[] { 0 }, 2, DrawingTreeDataGridRowDropPosition.After));
        Assert.AreEqual(new DrawingTreeDataGridIndexPath(1), source.RowSelection.AnchorIndex);
        var before = roots.ToArray();
        var replaced = false;
        roots.CollectionChanged += (_, _) =>
        {
            if (!replaced)
            {
                replaced = true;
                source.Items = new[]
                {
                    "replacement"
                };
            }
        };
        Assert.IsFalse(grid.MoveRows(new DrawingTreeDataGridIndexPath[] { 0 }, 2, DrawingTreeDataGridRowDropPosition.After));
        CollectionAssert.AreEqual(before, roots.ToArray());
        Assert.AreEqual("replacement", source.Items.Single());
    }

    [TestMethod]
    public void ResourceFallbackAndConverterParametersFollowTheActiveScope()
    {
        using var host = new DrawingTreeDataGrid();
        host.Resources["fallback"] = "first";
        host.Resources["prefix"] = "[";
        var binding = new DrawingTreeDataGridBinding<string, object?>(_ => DrawingTreeDataGridBinding.UnsetValue).WithOptions(new(true, new DrawingBindingDynamicResource("fallback"), false, null), host);
        var changes = 0;
        using var observation = binding.Observe("row", () => changes++);
        Assert.AreEqual("first", binding.Read("row"));
        host.Resources["fallback"] = "second";
        Assert.IsTrue(changes > 0);
        Assert.AreEqual("second", binding.Read("row"));
        var converted = new DrawingTreeDataGridBinding<string, string>(value => value).WithOptions(new(false, null, false, null, new DrawingBindingValueConverter((value, parameter) => parameter + value!.ToString()), true, new DrawingBindingDynamicResource("prefix")), host);
        Assert.AreEqual("[row", converted.Read("row"));
        host.Resources["prefix"] = "(";
        Assert.AreEqual("(row", converted.Read("row"));
    }

    [TestMethod]
    public void ExternalOneTimeBindingFreezesAfterFirstResolvedHostValue()
    {
        using var host = new DrawingTreeDataGrid();
        var first = new TreeDataGridSourceTests.Node("first");
        var second = new TreeDataGridSourceTests.Node("second");
        var binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(node => node.Name).WithOptions(new(false, null, false, null, mode: BindingMode.OneTime)).WithHost(host, static element => element.DataContext);
        Assert.AreSame(DrawingTreeDataGridBinding.UnsetValue, binding.Read(null));
        host.DataContext = first;
        Assert.AreEqual("first", binding.Read(null));
        host.DataContext = second;
        Assert.AreEqual("first", binding.Read(null));
    }

    private sealed class NotifyOnlyList : System.Collections.ObjectModel.Collection<string>, System.Collections.Specialized.INotifyCollectionChanged
    {
        public event System.Collections.Specialized.NotifyCollectionChangedEventHandler? CollectionChanged;
        protected override void SetItem(int index, string item)
        {
            var old = this[index];
            base.SetItem(index, item);
            CollectionChanged?.Invoke(this, new(System.Collections.Specialized.NotifyCollectionChangedAction.Replace, item, old, index));
        }
    }

    [TestMethod]
    public void IndexerBindingObservesCollectionsWithoutPropertyNotificationsAndReleasesItsLease()
    {
        var items = new NotifyOnlyList
        {
            "before"
        };
        var changed = 0;
        var binding = new DrawingTreeDataGridBinding<NotifyOnlyList, string>(list => list[0], path: new[] { new DrawingTreeDataGridBindingSegment("Item[]", static item => item) });
        var lease = binding.Observe(items, () => changed++);
        items[0] = "after";
        Assert.AreEqual(1, changed);
        Assert.AreEqual("after", binding.Read(items));
        lease.Dispose();
        items[0] = "retired";
        Assert.AreEqual(1, changed);
    }

    [TestMethod]
    public void SourceOnlyBindingWritesWithoutPullingOrObservingBusinessValues()
    {
        var item = new TreeDataGridSourceTests.Node("model");
        var reads = 0;
        var changes = 0;
        var binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(node =>
        {
            reads++;
            return node.Name;
        }, (node, value) => node.Name = value).WithOptions(new(false, null, false, null, mode: BindingMode.OneWayToSource));
        using var lease = binding.Observe(item, () => changes++);
        Assert.IsNull(binding.Read(item));
        binding.Write(item, "target");
        Assert.AreEqual("target", item.Name);
        Assert.AreEqual("target", binding.Read(item));
        Assert.AreEqual(0, reads);
        Assert.AreEqual(0, changes);
    }

    private sealed class IntRowModel
    {
        public int Count { get; set; } = 72;
    }

    [TestMethod]
    public void TreeDataGridImplicitTextWritebackProducesZeroFirstChanceExceptions()
    {
        using var host = new DrawingTreeDataGrid();
        using var editor = new DrawingTextBox();
        var model = new IntRowModel();
        var converter = new DrawingBindingValueConverter(
            static value => BindingText.Format(value),
            static value => BindingText.TryConvertBack(value, TypeCode.Int32, false));
        var options = new DrawingBindingValueOptions(false, null, false, null, converter, mode: BindingMode.TwoWay);

        foreach (var useHost in new[] { false, true })
        {
            model.Count = 72;
            var raw = new DrawingTreeDataGridBinding<IntRowModel, int>(r => r.Count, (r, v) => r.Count = v);
            var bound = (useHost ? raw.WithOptions(options, host) : raw.WithOptions(options)).WithHost(host, static e => e.DataContext);
            host.DataContext = model;
            editor.SetBinding(DrawingTextBox.TextProperty, bound.ToPropertyBinding());
            try
            {
                Assert.AreEqual("72", editor.Text);

                var firstChance = 0;
                var threadId = Environment.CurrentManagedThreadId;
                void OnFirstChance(object? _, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs args)
                {
                    if (Environment.CurrentManagedThreadId == threadId) firstChance++;
                }
                AppDomain.CurrentDomain.FirstChanceException += OnFirstChance;
                try
                {
                    editor.Text = "";
                    Assert.AreEqual(72, model.Count);
                    Assert.AreEqual(DataValidationErrorKind.SourceWrite, editor.ValidationErrors.Single().Kind);
                    Assert.AreEqual("A value is required.", editor.ValidationErrors[0].Message);

                    editor.Text = "abc";
                    Assert.AreEqual(72, model.Count);
                    Assert.AreEqual(DataValidationErrorKind.SourceWrite, editor.ValidationErrors.Single().Kind);

                    editor.Text = "99999999999999999999";
                    Assert.AreEqual(72, model.Count);
                    Assert.AreEqual(DataValidationErrorKind.SourceWrite, editor.ValidationErrors.Single().Kind);

                    editor.Text = "128";
                    Assert.AreEqual(128, model.Count);
                    Assert.IsFalse(editor.HasValidationErrors);
                }
                finally
                {
                    AppDomain.CurrentDomain.FirstChanceException -= OnFirstChance;
                }
                Assert.AreEqual(0, firstChance, $"TreeDataGrid writeback (useHost={useHost}) must not throw any FirstChanceException.");
            }
            finally
            {
                editor.ClearBinding(DrawingTextBox.TextProperty);
            }
        }
    }
}
