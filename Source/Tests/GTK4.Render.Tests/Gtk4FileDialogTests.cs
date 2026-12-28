using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.GTK4;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class Gtk4FileDialogTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void FolderModeClearsNativeFiltersAndFileModesRestoreThem()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");

        var dialog = new TestFileDialog();
        var handler = new FileDialogHandler();
        handler.SetVirtualView(dialog);
        try
        {
            var native = handler.PlatformView.View!;
            dialog.Filters.Add(FileTypeFilter.FromExtensions("Text", "txt"));
            Assert.AreEqual(1u, native.Filters!.GetNItems());
            native.DefaultFilter = (Gtk.FileFilter)native.Filters.GetObject(0)!;

            dialog.Mode = FileDialogMode.SelectFolder;
            handler.UpdateValue(nameof(IFileDialog.Mode));
            Assert.AreEqual(0u, native.Filters!.GetNItems());
            Assert.IsNull(native.DefaultFilter);

            dialog.Filters.Add(FileTypeFilter.FromExtensions("PDF", "pdf"));
            Assert.AreEqual(0u, native.Filters!.GetNItems());

            dialog.Mode = FileDialogMode.Open;
            handler.UpdateValue(nameof(IFileDialog.Mode));
            Assert.AreEqual(2u, native.Filters!.GetNItems());
            Assert.AreEqual("Text", ((Gtk.FileFilter)native.Filters.GetObject(0)!).Name);

            dialog.Mode = FileDialogMode.SelectFolder;
            handler.UpdateValue(nameof(IFileDialog.Mode));
            dialog.Mode = FileDialogMode.Save;
            handler.UpdateValue(nameof(IFileDialog.Mode));
            Assert.AreEqual(2u, native.Filters!.GetNItems());
        }
        finally
        {
            ((IViewHandler)handler).DisconnectHandler();
        }
    }

    private sealed class TestFileDialog : IFileDialog
    {
        public TestFileDialog() => Filters = new FileTypeFilterCollection(this);

        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
        public FileDialogMode Mode { get; set; }
        public string? Title { get; set; }
        public FileTypeFilterCollection Filters { get; }
        public bool AllowMultiple { get; set; }
        public string? InitialDirectory { get; set; }
        public FilePickerLocation SuggestedStartLocation { get; set; }
        public string? SuggestedFileName { get; set; }
        public FilePickerViewMode ViewMode { get; set; }
        public string? CommitButtonText { get; set; }
    }
}
