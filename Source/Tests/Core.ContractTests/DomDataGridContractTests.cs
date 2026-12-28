using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed partial class DomDataGridContractTests
{
    private sealed class Mount : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly RenderSampleDataGridModel Model = new();
        internal readonly DrawingDataGrid Grid = new() { Width = 640, Height = 300, FrozenColumnCount = 2 };
        internal readonly DrawingSemanticBridge Bridge = new(() => { });
        private readonly IDisposable _styles;
        internal Mount()
        {
            Grid.Columns.Add(new DrawingDataGridTextColumn { Header = "ID", Width = new GridLength(90), IsReadOnly = true,
                Binding = new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, int>(m => m.Id) });
            Grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Name", Width = new GridLength(180),
                Binding = new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, string>(m => m.Name, (m, v) => m.Name = v, DrawingDataGridValueParsers.String, nameof(RenderSampleDataGridRowModel.Name)) });
            for (var i = 2; i < 32; i++) Grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Extra " + i, Width = new GridLength(130),
                Binding = new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, string>(m => m.Status) });
            Grid.ItemsSource = Model.Rows; Scene.Content = Grid;
            _styles = AntDesignStyles.Attach(Scene); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Bridge.SetRoot(Scene); Layout();
        }
        internal void Layout() { Scene.Measure(1280, 840); Scene.Arrange(new(0, 0, 1280, 840)); Scene.UpdateLayout(); }
        public void Dispose() { Bridge.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    [TestMethod]
    public void BrowserScrollStateFollowsTheBuiltInPresenterLayoutAndEdit()
    {
        using var m = new Mount();
        m.Grid.Columns[0].HeaderGroups = m.Grid.Columns[1].HeaderGroups = new[] { "Identity" };
        m.Layout();
        var groupHeader = Visuals(m.Grid).OfType<DrawingDataGridColumnHeader>().Single(header => header.SemanticName == "Identity");
        var frozenPane = groupHeader.VisualParent;
        var part = m.Grid.Presenter!;
        Assert.IsTrue(part.TryGetNativeScrollState(out var initial));
        Assert.IsTrue(initial.AllowsInput && initial.MaximumX > 160 && initial.MaximumY > 510);
        m.Grid.ScrollTo(160, 510);
        Assert.IsTrue(part.TryGetNativeScrollState(out var scrolled));
        Assert.AreEqual(initial.RequestVersion + 1, scrolled.RequestVersion);
        Assert.AreEqual(160d, part.HorizontalOffset);
        Assert.AreEqual(510d, part.VerticalOffset);

        m.Grid.FrozenColumnCount = 0;
        m.Layout();
        Assert.IsTrue(part.TryGetNativeScrollState(out var unfrozen));
        Assert.AreNotEqual(scrolled.ColumnLayoutVersion, unfrozen.ColumnLayoutVersion);
        Assert.IsNotNull(groupHeader.VisualParent);
        Assert.AreNotSame(frozenPane, groupHeader.VisualParent);

        m.Grid.ScrollTo(0, 0);
        m.Grid.SelectedIndex = 0; m.Grid.CurrentColumnIndex = 1; m.Grid.Focus();
        Assert.IsTrue(m.Grid.BeginEdit());
        Assert.IsTrue(part.TryGetNativeScrollState(out var editing));
        Assert.IsFalse(editing.AllowsInput);
        m.Grid.CancelEdit();
        Assert.IsTrue(part.TryGetNativeScrollState(out var resumed) && resumed.AllowsInput);

        m.Grid.ItemsSource = new[] { new RenderSampleDataGridRowModel { Id = 1, Name = "replacement" } };
        m.Layout();
        Assert.IsTrue(part.TryGetNativeScrollState(out var replaced));
        Assert.AreNotEqual(resumed.DataRevision, replaced.DataRevision);
        Assert.AreEqual(0d, replaced.MaximumY);

        m.Grid.Template = new DrawingControlTemplate(_ => new DerivedPresenter(),
            context => context.RegisterName("PART_DataGridPresenter", context.Root));
        m.Layout();
        Assert.IsFalse(part.TryGetNativeScrollState(out _), "The retired built-in presenter cannot submit input.");
        Assert.IsInstanceOfType<DerivedPresenter>(m.Grid.Presenter);
        Assert.IsFalse(m.Grid.Presenter!.TryGetNativeScrollState(out _), "A custom presenter keeps its Drawing input policy.");
    }

    private sealed class DerivedPresenter : DrawingDataGridPresenter { }

    [TestMethod]
    public void NativeTableMapsLiveHeadersRowsAndCellsWithoutRealizingTheSource()
    {
        using var m = new Mount();
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(m.Grid));
        var parts = Visuals(m.Grid).OfType<IDrawingSemanticTablePartElement>().ToArray();
        Assert.IsTrue(parts.Length > 20); Assert.IsTrue(parts.Where(p => p.IsVisible && p is not IDrawingSemanticVisibility { IsSemanticVisible: false }).All(p => DomNativeControlPolicy.IsSupported(p)),
            string.Join("; ", parts.Where(p => p.IsVisible && p is not IDrawingSemanticVisibility { IsSemanticVisible: false } && !DomNativeControlPolicy.IsSupported(p)).Select(p => p.GetType().Name + ": " + p.SemanticRowIndex + "," + p.SemanticColumnIndex + " hit=" + p.IsHitTestVisible)));
        Assert.IsTrue(m.Model.Rows.CreatedRowCount < 100);
        Assert.IsTrue(m.Grid.RealizedRowCount < 20 && m.Grid.RealizedCellCount < 200);
        var nodes = m.Bridge.Snapshot(); Assert.IsTrue(nodes.Any(n => n.Role == DrawingSemanticRole.ColumnHeader));
        Assert.AreEqual(20000, nodes.Single(n => n.Role == DrawingSemanticRole.DataGrid).RowCount);
        m.Grid.IsEnabled = false; Assert.IsTrue(DomNativeControlPolicy.IsSupported(m.Grid));
        Assert.IsFalse(m.Bridge.Invoke(m.Bridge.GetElementId(m.Grid)));
    }
    [TestMethod]
    public void TwoAxisHandoffKeepsFrozenGeometryAndRetiresOldOccurrenceIds()
    {
        using var m = new Mount();
        m.Grid.Focus(); m.Layout();
        var first = Visuals(m.Grid).OfType<DrawingDataGridCell>().First(c => c.ColumnIndex == 0);
        var x = DrawingVisualGeometry.GetBounds(m.Scene, first)!.Value.X;
        var old = Visuals(m.Grid).OfType<DrawingDataGridCell>().First(c => c.ColumnIndex == 1);
        m.Bridge.Snapshot(); var oldId = m.Bridge.GetElementId(old);
        m.Grid.SelectedIndex = 19999; m.Grid.CurrentColumnIndex = 31; m.Grid.ScrollIntoView(19999, 31); m.Layout();
        var cells = Visuals(m.Grid).OfType<DrawingDataGridCell>().ToArray();
        Assert.IsTrue(cells.Any(c => c.ColumnIndex == 31 && c.RowIndex == 19999));
        Assert.AreEqual(x, DrawingVisualGeometry.GetBounds(m.Scene, cells.Single(c => c.ColumnIndex == 0 && c.RowIndex == 19999))!.Value.X, .001);
        Assert.IsTrue(m.Grid.RealizedRowCount < 20 && m.Grid.RealizedCellCount < 200);
        Assert.IsTrue(m.Model.Rows.CreatedRowCount < 100); m.Bridge.Snapshot();
        Assert.IsFalse(m.Bridge.SetTableCellValue(oldId, "stale"));
        var version = m.Grid.SemanticTableVersion;
        m.Grid.ItemsSource = new[] { new RenderSampleDataGridRowModel { Id = 1, Name = "replacement" } }; m.Layout();
        Assert.IsTrue(m.Grid.SemanticTableVersion > version); Assert.IsFalse(m.Bridge.SetTableCellValue(oldId, "stale"));
    }
    [TestMethod]
    public void NativeCellSelectionAndActualEditorShareCommitCancelAndFocus()
    {
        using var m = new Mount(); m.Grid.SelectedIndex = 0; m.Grid.CurrentColumnIndex = 1; m.Grid.Focus();
        Assert.IsTrue(m.Grid.BeginEdit()); m.Layout();
        var editor = Visuals(m.Grid).OfType<DrawingTextBox>().Single();
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor(editor));
        editor.Text = "native edit 中文"; m.Scene.OnKeyDown(new(Key.Enter)); m.Layout();
        Assert.AreEqual("native edit 中文", ((RenderSampleDataGridRowModel)m.Model.Rows[0]!).Name);
        Assert.IsFalse(m.Grid.IsEditing); Assert.IsTrue(m.Grid.IsFocused);
        Assert.IsTrue(m.Grid.BeginEdit()); m.Layout(); editor = Visuals(m.Grid).OfType<DrawingTextBox>().Single(); editor.Text = "cancelled";
        m.Scene.OnKeyDown(new(Key.Escape)); m.Layout();
        Assert.AreEqual("native edit 中文", ((RenderSampleDataGridRowModel)m.Model.Rows[0]!).Name);
        m.Grid.IsReadOnly = true; Assert.IsFalse(m.Grid.BeginEdit());
        var detached = new DrawingDataGridCell(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(detached)); detached.Dispose();
    }
}
