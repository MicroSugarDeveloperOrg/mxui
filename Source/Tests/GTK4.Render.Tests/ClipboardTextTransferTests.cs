using System.Diagnostics;
using System.Text;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.PlatformState;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class ClipboardTextTransferTests
{
    [TestMethod]
    [DataRow(DataTransferPackage.Text)]
    [DataRow(DataTransferPackage.Html)]
    [DataRow(DataTransferPackage.Rtf)]
    [DataRow("text/uri-list")]
    public void NativeTextTerminatorIsNotDocumentContent(string format)
    {
        var data = Encoding.UTF8.GetBytes("a\0你😀\0\0");
        var result = GtkClipboardTransfer.Read(format, data, data.Length);
        Assert.AreEqual("a\0你😀", Encoding.UTF8.GetString(result), "Embedded NUL must remain data.");
        Assert.AreEqual((byte)0, data[^1], "Reading must not mutate the native input buffer.");
    }

    [TestMethod]
    [DataRow("application/vnd.mxui.binary")]
    [DataRow("text/x-binary")]
    public void CustomMimeRetainsZeroBytesAndNativeSelectionLengthIsAuthoritative(string format)
    {
        byte[] data = [1, 0, 2, 0, 0];
        CollectionAssert.AreEqual(data, GtkClipboardTransfer.Read(format, data, data.Length));
        CollectionAssert.AreEqual(new byte[] { 1, 0, 2, 0 }, GtkClipboardTransfer.Read(format, data, 4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GtkClipboardTransfer.Read(format, data, 6));
    }

    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow("a")]
    [DataRow("你😀")]
    public void NativeClipboardStreamCanBeInsertedAndPaintedInFocusedEditor(string value)
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        // On Wayland the compositor offers the selection to the keyboard focus.
        var wayland = Gdk.Display.GetDefault()?.GetName().StartsWith("wayland", StringComparison.Ordinal) == true;
        var window = wayland ? Gtk.Window.New() : null;
        try
        {
            if (window is not null)
            {
                window.Present();
                if (!Gtk4TestFrames.WaitUntil(() => window.GetMapped() && window.IsActive))
                    Assert.Inconclusive("Wayland did not grant keyboard focus to the clipboard test window.");
            }
            AssertClipboardRoundTrip(value);
        }
        finally { window?.Destroy(); }
    }

    private static void AssertClipboardRoundTrip(string value)
    {
        const string binary = "application/vnd.mxui.clipboard-regression";
        using var clipboard = new Gtk4ClipboardPlatform();
        var content = DataTransferPackage.Empty.WithBytes(DataTransferPackage.Text, Encoding.UTF8.GetBytes(value + "\0"))
            .WithBytes(binary, [1, 0, 2, 0]);
        Assert.IsTrue(clipboard.SetDataAsync(content).GetAwaiter().GetResult());
        var operation = clipboard.GetDataAsync(new[] { DataTransferPackage.Text, binary });
        var timer = Stopwatch.StartNew();
        while (!operation.IsCompleted && timer.Elapsed < TimeSpan.FromSeconds(5))
        {
            while (GLib.MainContext.Default().Pending()) GLib.MainContext.Default().Iteration(false);
            Thread.Sleep(1);
        }
        Assert.IsTrue(operation.IsCompleted, "The actual GDK clipboard stream did not complete.");
        var incoming = operation.GetAwaiter().GetResult();
        Assert.IsNotNull(incoming);
        Assert.AreEqual(value, incoming.GetText());
        CollectionAssert.AreEqual(new byte[] { 1, 0, 2, 0 }, incoming.GetBytes(binary));

        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 320, 80);
        using var native = new Cairo.Context(target);
        using var session = new Gtk4DrawingSession(native,
            new RenderSurfaceInfo(new Size(320, 80), 320, 80, 1, 1), () => { });
        using var scene = new DrawingScene(null);
        var presenter = new DrawingTextBoxPresenter();
        var editor = new DrawingTextBox { Width = 300, Height = 44, Foreground = Brushes.Black,
            Template = new DrawingControlTemplate(_ => presenter, names => names.RegisterName("PART_TextPresenter", presenter)) };
        scene.Children.Add(editor); scene.Arrange(new Rect(0, 0, 320, 80)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        editor.Arrange(new Rect(0, 0, 300, 44)); Assert.IsTrue(editor.Focus());
        editor.OnTextInput(new TextInputEventArgs(incoming.GetText()!));
        presenter.Draw(session.Context);
        Assert.AreEqual(value, editor.Text);
        Assert.IsTrue(editor.TryGetSemanticTextGeometry(out var geometry));
        Assert.IsTrue(geometry.TryGetCaretBounds(value.Length, out var caret));
        Assert.IsTrue(caret.Height > 0);
    }
}
