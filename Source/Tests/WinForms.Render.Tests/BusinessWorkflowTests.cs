using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms.DrawControls;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void BusinessWorkflowGalleryRouteRecreatesViewAndPreservesWindowBusinessState()
    {
        using var fixture = new InputRasterFixture();
        var shell = new GallerySample.ViewModels.GalleryWindowViewModel();
        Assert.IsNotNull(GallerySample.Navigation.GalleryCatalog.Find("business-workflow"));
        shell.SelectedKey = "business-workflow";
        var first = (RenderSampleBusinessWorkflow)GallerySample.Navigation.GalleryRoutes.Create(shell.CurrentPage!)!;
        fixture.Scene.Content = first; fixture.Paint(); first.Search.Text = "客户 2";
        first.Model.SearchCommand.Execute(null); first.Pager.CurrentPage = 2;
        fixture.Scene.Content = null; shell.SelectedKey = "overview"; shell.SelectedKey = "business-workflow";
        var second = (RenderSampleBusinessWorkflow)GallerySample.Navigation.GalleryRoutes.Create(shell.CurrentPage!)!;
        fixture.Scene.Content = second; fixture.Paint();
        Assert.AreNotSame(first, second); Assert.AreSame(first.Model, second.Model);
        Assert.AreEqual("客户 2", second.Search.Text); Assert.AreEqual(2, second.Pager.CurrentPage);
    }

    [TestMethod]
    public void BusinessWorkflowNavigationCancelsOpenEditorWithoutPageCleanupCalls()
    {
        using var fixture = new InputRasterFixture();
        var gate = new TaskCompletionSource();
        var model = new BusinessWorkflowModel((_, _) => gate.Task);
        var page = new RenderSampleBusinessWorkflow(model); fixture.Scene.Content = page; fixture.Paint();
        page.Rows.SelectedIndex = 0; fixture.Click(page.Edit); fixture.Paint();
        page.Customer.Text = "不应提交"; var save = model.SaveAsync();
        Assert.IsTrue(model.IsBusy);
        fixture.Scene.Content = null;
        Assert.IsFalse(page.Editor.IsOpen); Assert.IsFalse(model.IsEditorOpen);
        gate.SetResult(); Assert.IsTrue(save.IsCompleted); save.GetAwaiter().GetResult();
        Assert.AreEqual("客户 1", model.Rows[0].Customer);
        fixture.Scene.Content = page; fixture.Paint();
        Assert.IsFalse(model.IsBusy); Assert.IsFalse(page.Editor.IsOpen); Assert.IsFalse(page.IsDisposed);
    }

    [TestMethod]
    public void BusinessWorkflowDrawerTrapsKeyboardAndRestoresInvokerFocus()
    {
        using var fixture = new InputRasterFixture();
        var page = new RenderSampleBusinessWorkflow(); fixture.Scene.Content = page; fixture.Paint();
        page.Rows.SelectedIndex = 0; page.Edit.Focus();
        fixture.Scene.OnKeyDown(new KeyEventArgs(Input.Key.Space));
        fixture.Scene.OnKeyUp(new KeyEventArgs(Input.Key.Space)); fixture.Paint();
        Assert.IsTrue(page.Editor.IsOpen);
        for (var i = 0; i < 12; i++)
        {
            fixture.Scene.OnKeyDown(new KeyEventArgs(Input.Key.Tab, i % 2 == 0 ? Input.ModifierKeys.None : Input.ModifierKeys.Shift));
            Assert.IsTrue(DrawingFocus.IsFocusWithin(page.Editor), "Tab and Shift+Tab must stay in the modal editor.");
        }
        fixture.Scene.OnKeyDown(new KeyEventArgs(Input.Key.Escape)); fixture.Paint();
        Assert.IsFalse(page.Editor.IsOpen); Assert.IsFalse(page.Model.IsEditorOpen);
        Assert.AreSame(page.Edit, fixture.Scene.FocusedElement);
    }

    [TestMethod]
    public void BusinessWorkflowNativeAccessibilityCanOpenEditorAndEditTheBoundField() => WorkbenchSta(() =>
    {
        using var form = new System.Windows.Forms.Form { ClientSize = new System.Drawing.Size(1100, 800) };
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var theme = AntDesignStyles.Attach(scene);
        var page = new RenderSampleBusinessWorkflow(new BusinessWorkflowModel(static (_, _) => Task.CompletedTask)); scene.Content = page;
        using var mount = new WinFormsDrawingSceneMount(form, scene, new Rect(0, 0, 1100, 800));
        form.Show(); System.Windows.Forms.Application.DoEvents(); scene.OnGotFocus(EventArgs.Empty);
        page.Rows.SelectedIndex = 0; scene.UpdateLayout(); form.Refresh();
        var root = form.Controls[0].AccessibilityObject;
        var edit = Find(root, "编辑选中订单"); Assert.IsNotNull(edit);
        Assert.AreEqual(System.Windows.Forms.AccessibleRole.PushButton, edit.Role);
        edit.DoDefaultAction(); System.Windows.Forms.Application.DoEvents(); form.Refresh();
        Assert.IsTrue(page.Model.IsEditorOpen);
        var customer = Find(root, "客户名称"); Assert.IsNotNull(customer);
        customer.Value = "无障碍编辑"; Assert.AreEqual("无障碍编辑", page.Model.Customer);
        var save = Find(root, "保存订单"); Assert.IsNotNull(save); save.DoDefaultAction();
        System.Windows.Forms.Application.DoEvents();
        Assert.IsFalse(page.Model.IsEditorOpen);
        Assert.AreEqual("无障碍编辑", page.Model.Rows[0].Customer);
        Assert.IsTrue(page.FeedbackMessage.IsOpen);
        form.Close();
        static System.Windows.Forms.AccessibleObject? Find(System.Windows.Forms.AccessibleObject node, string name, int depth = 0)
        {
            if (node.Name == name) return node;
            if (depth >= 32) return null;
            for (var i = 0; i < node.GetChildCount(); i++)
                if (node.GetChild(i) is { } child && Find(child, name, depth + 1) is { } found) return found;
            return null;
        }
    });

    [TestMethod]
    public async Task BusinessWorkflowValidatesRetriesAndRejectsDuplicateOrCancelledSaves()
    {
        var calls = 0;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var model = new BusinessWorkflowModel(async (_, _) => { calls++; await gate.Task; });
        model.Selected = model.Rows[0]; model.EditCommand.Execute(null);
        model.Customer = ""; await model.SaveAsync(); Assert.AreEqual(0, calls); Assert.IsTrue(model.HasErrors);
        model.Customer = "更改客户";
        var first = model.SaveAsync(); await model.SaveAsync();
        Assert.AreEqual(1, calls); Assert.IsTrue(model.IsBusy); Assert.IsFalse(model.SaveCommand.CanExecute(null));
        model.CancelCommand.Execute(null); gate.SetResult(); await first;
        Assert.AreEqual("客户 1", model.Rows[0].Customer, "A provider ignoring cancellation must not commit a stale result.");
        Assert.IsFalse(model.IsBusy);
        model.EditCommand.Execute(null); model.Customer = "成功客户"; model.FailNextCommand.Execute(null);
        await model.SaveAsync(); Assert.IsTrue(model.IsEditorOpen); Assert.AreEqual("成功客户", model.Customer);
        Assert.AreEqual("客户 1", model.Rows[0].Customer);
        await model.SaveAsync(); Assert.IsFalse(model.IsEditorOpen); Assert.AreEqual("成功客户", model.Rows[0].Customer);
        model.Page = 7; Assert.AreEqual(4, model.Rows.Count);
        model.Query = "不存在的客户"; model.SearchCommand.Execute(null);
        Assert.AreEqual(0, model.Total); Assert.AreEqual(1, model.Page); Assert.AreEqual(0, model.Rows.Count);
    }

    [TestMethod]
    public void BusinessWorkflowPageBindsDrawerValidationAndRetainsStateOnRemount()
    {
        using var fixture = new InputRasterFixture();
        var page = new RenderSampleBusinessWorkflow(); fixture.Scene.Content = page; fixture.Paint();
        Snapshot("workflow-list");
        Assert.IsFalse(page.Search.HasValidationErrors, "Field errors must not be published as entity errors to unrelated inputs.");
        page.Rows.SelectedIndex = 0; fixture.Click(page.Edit); fixture.Paint();
        Assert.IsTrue(page.Editor.IsOpen); Assert.IsTrue(page.Model.IsEditorOpen);
        page.Customer.Text = "";
        Assert.IsTrue(page.Customer.HasValidationErrors);
        Assert.IsTrue(page.Model.HasErrors);
        Assert.IsFalse(page.Search.HasValidationErrors);
        fixture.Paint(); Snapshot("workflow-validation");
        page.Customer.Text = "保留草稿";
        Assert.IsFalse(page.Customer.HasValidationErrors);
        page.Model.CancelCommand.Execute(null); fixture.Paint();
        Assert.IsFalse(page.Editor.IsOpen);
        page.Search.Text = "客户 2"; page.Model.SearchCommand.Execute(null); page.Pager.CurrentPage = 2;
        fixture.Scene.Content = null; fixture.Scene.Content = page; fixture.Paint();
        Assert.AreEqual("客户 2", page.Search.Text); Assert.AreEqual(2, page.Pager.CurrentPage);
        Assert.AreEqual(2, page.Model.Page); Assert.AreEqual(11, page.Model.Total);
        Assert.IsFalse(page.IsDisposed);
        void Snapshot(string name)
        {
            if (Environment.GetEnvironmentVariable("MXUI_BUSINESS_RESULTS") is not { Length: > 0 } directory) return;
            Directory.CreateDirectory(directory);
            fixture.Bitmap.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
