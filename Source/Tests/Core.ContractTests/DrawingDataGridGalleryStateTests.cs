using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataGridGalleryStateTests
{
    private sealed class Gallery : IDisposable
    {
        public readonly DrawingScene Scene = new();
        public readonly RenderSampleDataGrid Page = new();
        private readonly IDisposable _styles;
        public DrawingDataGrid Grid => Page.Table;
        public DrawingDataGridPresenter Part => Grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        public RenderSampleDataGridModel Model => (RenderSampleDataGridModel)Page.DataContext!;
        public Gallery()
        {
            _styles = AntDesignStyles.Attach(Scene); Scene.Content = Page;
            Scene.Measure(1280, 720); Scene.Arrange(new Rect(0, 0, 1280, 720)); Scene.OnLoaded();
            Scene.OnGotFocus(EventArgs.Empty);
        }
        public void Dispose() { Scene.Dispose(); Page.Dispose(); _styles.Dispose(); }
    }

    [TestMethod]
    public void EmptyAndRestoreCommandsKeepHeadersAndTemplateAndClampTheOldViewport()
    {
        using var gallery = new Gallery(); var grid = gallery.Grid; var model = gallery.Model;
        var template = grid.TemplateRoot; var columns = grid.Columns.ToArray();
        Assert.IsFalse(model.RetryRowsCommand!.CanExecute(null));
        grid.SelectedIndex = 19999; grid.CurrentColumnIndex = 31; grid.ScrollIntoView(19999, 31);
        Assert.IsTrue(gallery.Part.VerticalOffset > 0);
        var stale = gallery.Part.RealizedRows.SelectMany(row => row.RealizedCells).First();
        model.ClearRowsCommand!.Execute(null); grid.UpdateLayout();
        Assert.AreEqual(0, grid.SemanticRowCount); Assert.AreEqual(0, grid.RealizedRowCount);
        Assert.AreEqual(0d, gallery.Part.VerticalOffset); Assert.AreEqual(-1, grid.SelectedIndex);
        CollectionAssert.Contains(grid.StyleStates.ToList(), "empty-rows");
        Assert.IsNull(grid.GetSemanticCell(0, 0)); Assert.IsFalse(stale.SetSemanticValue("retired"));
        CollectionAssert.AreEqual(columns, grid.Columns.ToArray()); Assert.AreSame(template, grid.TemplateRoot);
        model.RestoreRowsCommand!.Execute(null); grid.UpdateLayout();
        Assert.AreSame(model.Rows, grid.ItemsSource); Assert.AreEqual(20000, grid.SemanticRowCount);
        Assert.IsTrue(grid.RealizedRowCount is > 0 and < 20);
        CollectionAssert.DoesNotContain(grid.StyleStates.ToList(), "empty-rows");
        Assert.AreSame(template, grid.TemplateRoot); Assert.AreEqual(0d, gallery.Part.VerticalOffset);
        Assert.AreEqual("Item 1 中文", gallery.Part.FindCell(0, 1)!.DisplayText);
    }

    [TestMethod]
    public void InvalidGalleryAmountKeepsTheModelAndPublishesAnAccessibleErrorUntilCorrected()
    {
        using var gallery = new Gallery(); var grid = gallery.Grid;
        var item = (RenderSampleDataGridRowModel)gallery.Model.Rows[0]!; var original = item.Amount;
        grid.SelectedIndex = 0; grid.CurrentColumnIndex = 2;
        Assert.IsTrue(grid.BeginEdit());
        var cell = gallery.Part.FindCell(0, 2)!;
        var editor = (DrawingTextBox)cell.Content!; editor.Text = "-1";
        Assert.IsFalse(grid.CommitEdit()); Assert.AreEqual(original, item.Amount);
        Assert.IsTrue(grid.IsEditing); Assert.IsTrue(cell.HasError); Assert.AreEqual(new Thickness(1d), cell.BorderThickness);
        Assert.IsNotNull(cell.ValidationMessage);
        StringAssert.Contains(cell.SemanticName!, cell.ValidationMessage);
        CollectionAssert.Contains(grid.StyleStates.ToList(), "invalid");
        editor.Text = "12.50";
        Assert.IsTrue(grid.CommitEdit()); Assert.AreEqual(12.50m, item.Amount);
        Assert.IsFalse(grid.IsEditing); Assert.IsFalse(cell.HasError); Assert.IsNull(grid.EditError);
        CollectionAssert.DoesNotContain(grid.StyleStates.ToList(), "invalid");
    }

    [TestMethod]
    public void ClearingAnInvalidEditorWithdrawsItsErrorAndRecoveryDoesNotCommitItsDraft()
    {
        using var gallery = new Gallery(); var grid = gallery.Grid;
        var item = (RenderSampleDataGridRowModel)gallery.Model.Rows[0]!; var original = item.Amount;
        grid.SelectedIndex = 0; grid.CurrentColumnIndex = 2; Assert.IsTrue(grid.BeginEdit());
        ((DrawingTextBox)gallery.Part.FindCell(0, 2)!.Content!).Text = "-1";
        Assert.IsFalse(grid.CommitEdit());
        gallery.Model.ClearRowsCommand!.Execute(null); grid.UpdateLayout();
        Assert.IsFalse(grid.IsEditing); Assert.IsNull(grid.EditError); Assert.AreEqual(0, grid.SemanticRowCount);
        CollectionAssert.DoesNotContain(grid.StyleStates.ToList(), "invalid");
        gallery.Model.RestoreRowsCommand!.Execute(null); grid.UpdateLayout();
        Assert.AreEqual(original, item.Amount); Assert.IsFalse(grid.IsReadOnly);
        Assert.IsFalse(gallery.Model.RetryRowsCommand!.CanExecute(null));
    }
}
