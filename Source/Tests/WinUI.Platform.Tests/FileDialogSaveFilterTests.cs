extern alias MxuiWinUI;

using System.Runtime.ExceptionServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Windows.Storage.Pickers;
using FileDialogHandler = MxuiWinUI::MicroSugar.Mxui.WinUI.FileDialogHandler;

namespace MicroSugar.Mxui.WinUI.Platform.Tests;

[TestClass]
public sealed class FileDialogSaveFilterTests
{
    [TestMethod]
    public void WinRtSavePickerAcceptsModeBeforeFiltersAndNeverReceivesWildcard()
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var dialog = new TestFileDialog();
                var handler = new FileDialogHandler();
                handler.SetVirtualView(dialog);

                dialog.Mode = FileDialogMode.Save;
                handler.UpdateValue(nameof(IFileDialog.Mode));
                Assert.IsInstanceOfType<FileSavePicker>(handler.PlatformView.View?.Native);
                var picker = (FileSavePicker)handler.PlatformView.View!.Native!;
                Assert.HasCount(0, picker.FileTypeChoices);

                dialog.SuggestedFileName = "preview.pdf";
                handler.UpdateValue(nameof(IFileDialog.SuggestedFileName));
                CollectionAssert.AreEqual(new[] { ".pdf" }, picker.FileTypeChoices[".pdf"].ToArray());

                dialog.Filters.Add(new FileTypeFilter("All"));
                dialog.Filters.Add(FileTypeFilter.FromExtensions("Images", "png"));
                dialog.Filters.Add(FileTypeFilter.FromExtensions("Images", ".jpg"));
                Assert.HasCount(1, picker.FileTypeChoices);
                CollectionAssert.AreEqual(new[] { ".png", ".jpg" }, picker.FileTypeChoices["Images"].ToArray());

                dialog.Filters.Clear();
                dialog.SuggestedFileName = "report";
                handler.UpdateValue(nameof(IFileDialog.SuggestedFileName));
                Assert.HasCount(0, picker.FileTypeChoices);

                dialog.Mode = FileDialogMode.Open;
                handler.UpdateValue(nameof(IFileDialog.Mode));
                Assert.IsInstanceOfType<FileOpenPicker>(handler.PlatformView.View?.Native);
                var open = (FileOpenPicker)handler.PlatformView.View!.Native!;
                CollectionAssert.AreEqual(new[] { "*" }, open.FileTypeFilter.ToArray());
                ((IViewHandler)handler).DisconnectHandler();
            }
            catch (Exception error)
            {
                failure = ExceptionDispatchInfo.Capture(error);
            }
        }) { IsBackground = true };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(15)));
        failure?.Throw();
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
