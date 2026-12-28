using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.GTK4;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class TextBoxEditingTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, TestCategory("GtkDisplay")]
    public void NativeEntryEditsAndReportsSelection()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp<ResizeApplication>()
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var box = new TextBox { Text = "alpha beta gamma" };
            var native = (Gtk.Entry)box.Handler!.PlatformView!.View!;
            Assert.IsTrue(box.IsEditingSupported);
            int changes = 0;
            box.SelectionChanged += (_, _) => changes++;
            box.Select(6, 4);
            Assert.AreEqual("beta", box.SelectedText);
            Assert.IsTrue(changes > 0);
            box.CaretIndex = 10;
            Assert.IsTrue(Input.EditingCommands.SelectLeftByWord.Execute(null, box, null));
            Assert.AreEqual(6, box.CaretIndex);
            Assert.AreEqual("beta", box.SelectedText);
            box.CaretIndex = 10;
            Assert.IsTrue(Input.EditingCommands.DeletePreviousWord.Execute(null, box, null));
            Assert.AreEqual("alpha  gamma", box.Text);
            box.Text = "A😀B";
            changes = 0;
            ((Gtk.Editable)native).SelectRegion(2, 1);
            Assert.IsTrue(changes > 0);
            Assert.AreEqual((1, 2, 1), (box.SelectionStart, box.SelectionLength, box.CaretIndex));
            box.Select(1, 2);
            box.MaxLength = 5;
            Assert.IsTrue(box.ReplaceSelection("12345"));
            Assert.AreEqual("A123B", box.Text);
            Assert.AreEqual(4, box.CaretIndex);
            box.CaretIndex = 0;
            var before = box.Text;
            Assert.IsTrue(box.ReplaceSelection("x"));
            Assert.AreEqual(before, box.Text);
            box.Select(1, 3);
            Assert.IsTrue(box.ReplaceSelection("xyz"));
            Assert.IsTrue(box.Undo());
            Assert.AreEqual("AB", box.Text);
            Assert.IsTrue(box.Undo());
            Assert.AreEqual(before, box.Text);
            Assert.IsTrue(box.Redo());
            Assert.AreEqual("AB", box.Text);
            Assert.IsTrue(box.Redo());
            Assert.AreEqual("AxyzB", box.Text);
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    private sealed class ResizeApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
