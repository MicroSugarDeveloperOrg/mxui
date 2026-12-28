using System.Diagnostics;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace DataGrid.Spans.Tests;
[TestClass] public sealed partial class SpanTests
{
    private sealed class Item { public string A = "anchor", B = "covered", C = "third"; }
    private static (DrawingDataGrid Grid,DrawingDataGridPresenter Part,Item[] Items) Create(int count = 100)
    {
        var items = Enumerable.Range(0,count).Select(_=>new Item()).ToArray();
        var grid = new DrawingDataGrid { Theme = null, IsReadOnly = true, ItemsSource = items };
        grid.Columns.Add(new DrawingDataGridTextColumn { Header="A",Width=new GridLength(120),Binding=new DrawingDataGridValueAccessor<Item,string>(item=>item.A,(item,value)=>item.A=value,DrawingDataGridValueParsers.String) });
        grid.Columns.Add(new DrawingDataGridTextColumn { Header="B",Width=new GridLength(120),Binding=new DrawingDataGridValueAccessor<Item,string>(item=>item.B,(item,value)=>item.B=value,DrawingDataGridValueParsers.String) });
        grid.Columns.Add(new DrawingDataGridTextColumn { Header="C",Width=new GridLength(300),Binding=new DrawingDataGridValueAccessor<Item,string>(item=>item.C) });
        var part = new DrawingDataGridPresenter();
        grid.Template = new DrawingControlTemplate(_=>part,context=>context.RegisterName("PART_DataGridPresenter",part));
        grid.Measure(400,260);grid.Arrange(new Rect(0,0,400,260)); return (grid,part,items);
    }
    [TestMethod] public void MergeRealizesOneAnchorWithFullGeometryAndCanonicalSemanticCell()
    {
        var (grid,part,_) = Create();using var _grid=grid;
        grid.SetMergedCells(new[]{new DrawingDataGridMerge(0,0,3,2)});
        var cell = part.FindCell(2,1)!;Assert.AreSame(part.FindCell(0,0),cell);Assert.AreEqual(0,cell.RowIndex);Assert.AreEqual(240d,cell.LayoutRect.Width);Assert.AreEqual(108d,cell.LayoutRect.Height);
        Assert.AreEqual(3,((IDrawingSemanticSpannedCell)cell).SemanticRowSpan);Assert.AreEqual(2,cell.SemanticColumnSpan);
        Assert.AreSame(cell,grid.GetSemanticCell(2,1));Assert.AreEqual(1,part.RealizedMergedCells.Count);
        Assert.IsFalse(part.RealizedRows.SelectMany(row=>row.RealizedCells).Any(cell=>cell.RowIndex<3&&cell.ColumnIndex<2));
    }
    [TestMethod] public void AnchorOutsideVerticalAndHorizontalViewportRemainsRealized()
    {
        var (grid,part,_) = Create();using var _grid=grid;grid.SetMergedCells(new[]{new DrawingDataGridMerge(0,0,10,2)});
        part.ScrollTo(100,180);var cell=part.FindCell(7,1)!;Assert.IsNotNull(cell);Assert.IsTrue(cell.LayoutRect.Y<0);Assert.IsTrue(cell.LayoutRect.X<0);Assert.AreEqual("anchor",cell.DisplayText);
        part.ScrollTo(0,800);Assert.AreEqual(0,part.RealizedMergedCells.Count);
    }
    [TestMethod] public void SelectionExpandsTransitivelyAndCopyWritesOnlyAnchorValue()
    {
        var (grid,_,_) = Create();using var _grid=grid;grid.SetMergedCells(new[]{new DrawingDataGridMerge(0,0,2,2),new DrawingDataGridMerge(1,2,2,1)});
        grid.SelectCells(0,1,1,2);var range=grid.SelectedCellRange!.Value;Assert.AreEqual(2,range.LastRow);Assert.AreEqual(0,range.FirstColumn);
        var text=grid.CopySelectionText();Assert.AreEqual(2,text.Split("anchor").Length-1);Assert.AreEqual(1,text.Split("covered").Length-1);
    }
    [TestMethod] public void InvalidOverlapHiddenFrozenAndOutOfRangeAreAtomic()
    {
        var (grid,_,_) = Create();using var _grid=grid;var first=new DrawingDataGridMerge(0,0,2,1);grid.SetMergedCells(new[]{first});
        Assert.ThrowsExactly<ArgumentException>(()=>grid.SetMergedCells(new[]{first,new DrawingDataGridMerge(1,0,2,2)}));Assert.AreSame(first,grid.MergedCells.Single());
        grid.FrozenColumnCount=1;Assert.AreEqual(0,grid.MergedCells.Count);Assert.ThrowsExactly<ArgumentException>(()=>grid.SetMergedCells(new[]{new DrawingDataGridMerge(0,0,1,2)}));
        grid.Columns[1].IsVisible=false;Assert.ThrowsExactly<ArgumentException>(()=>grid.SetMergedCells(new[]{new DrawingDataGridMerge(0,1,2,1)}));
        Assert.ThrowsExactly<ArgumentException>(()=>grid.SetMergedCells(new[]{new DrawingDataGridMerge(99,2,2,1)}));
    }
    [TestMethod] public void SourceProjectionAndColumnMovesRetirePositionalMerges()
    {
        var (grid,_,_) = Create();using var _grid=grid;grid.SetMergedCells(new[]{new DrawingDataGridMerge(0,0,2,1)});grid.SortBy(grid.Columns[0]);Assert.AreEqual(0,grid.MergedCells.Count);
        grid.SetMergedCells(new[]{new DrawingDataGridMerge(0,0,2,1)});grid.Columns.Move(0,1);Assert.AreEqual(0,grid.MergedCells.Count);
    }
    [TestMethod] public void ArrowNavigationLeavesWholeMergeAndPasteRejectsCoveredValues()
    {
        var (grid,part,items) = Create();using var _grid=grid;grid.IsReadOnly=false; using var scene=new DrawingScene(); scene.Children.Add(grid); scene.Arrange(new Rect(0,0,400,260)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); grid.Focus(); grid.SetMergedCells(new[]{new DrawingDataGridMerge(0,0,2,2)});grid.SelectCells(0,0,0,0);
        grid.OnKeyDown(new KeyEventArgs(Key.Down));Assert.AreEqual(2,grid.CurrentRowIndex);
        grid.SelectCells(0,0,0,0); Assert.IsNotNull(grid.GetMerge(0,0)); Assert.IsTrue(grid.IsFocused,"Grid focus before right arrow"); grid.OnKeyDown(new KeyEventArgs(Key.Right));Assert.AreEqual(2,grid.CurrentColumnIndex);
        Assert.IsFalse(grid.PasteText("one\tbad\n\t",0,0).Success);Assert.AreEqual("anchor",items[0].A);
        Assert.IsTrue(grid.PasteText("one\t\n\t",0,0).Success);Assert.AreEqual("one",items[0].A);
    }
    [TestMethod] public void HeaderGroupsIncreaseHeaderViewportAndKeepLeafOperations()
    {
        var (grid,part,_) = Create();using var _grid=grid;
        grid.Columns[0].HeaderGroups=new[]{"Identity","Name"};grid.Columns[1].HeaderGroups=new[]{"Identity","Name"};grid.Columns[2].HeaderGroups=new[]{"Value"};
        grid.Measure(400,260);grid.Arrange(new Rect(0,0,400,260));Assert.AreEqual(108d,grid.TotalColumnHeaderHeight);Assert.AreEqual(152d,part.BodyHeight);
        
    }
    [TestMethod] public void ThousandMergesKeepViewportBoundedWhileScrolling()
    {
        var (grid,part,_) = Create(10000);using var _grid=grid;grid.SetMergedCells(Enumerable.Range(0,1000).Select(index=>new DrawingDataGridMerge(index*3,0,2,2)));
        var watch=Stopwatch.StartNew();for(var index=0;index<50;index++){part.ScrollTo(0,index*140);Assert.IsTrue(part.RealizedCellCount<60);}watch.Stop();
        Console.WriteLine($"1000 merges / 50 scroll windows: {watch.Elapsed.TotalMilliseconds:F1}ms");Assert.IsTrue(watch.Elapsed<TimeSpan.FromSeconds(4));
    }
}