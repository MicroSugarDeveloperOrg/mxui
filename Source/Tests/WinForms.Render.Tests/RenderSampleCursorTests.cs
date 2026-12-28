using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample.ViewModels;
using MicroSugar.Mxui.RenderSample.Views.Pages;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinForms.Render.Tests;

[TestClass]
public sealed class RenderSampleCursorTests
{
    [TestMethod]
    public void CompiledPageStylesFollowViewModelStateWithoutLocalCursorOverrides()
    {
        using var page = new RenderSampleCursors();
        var model = (CursorViewModel)page.DataContext!;
        Assert.AreEqual(CursorShape.Wait, page.CustomButton.Cursor);
        Assert.AreEqual(CursorShape.Hand, page.DragHandle.Cursor);
        model.IsBusy = false;
        Assert.AreEqual(CursorShape.Cross, page.CustomButton.Cursor);
        model.IsEnabled = false;
        Assert.AreEqual(CursorShape.Help, page.CustomButton.Cursor);
        model.IsEnabled = true;
        Assert.AreEqual(CursorShape.Cross, page.CustomButton.Cursor);
    }
}
