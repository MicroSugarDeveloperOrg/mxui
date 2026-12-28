using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.DrawControls;
using System.Reflection;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class GtkSemanticTextDeltaTests
{
    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void NativeAccessibleUnicodeUpdatesDoNotEmitUnsupportedSignals()
    {
        Gtk3DpiInterop.TryEnablePerMonitorAwareness();
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException) { Assert.Inconclusive("A GTK3 native runtime is required."); return; }
        catch (TypeInitializationException e) when (e.InnerException is DllNotFoundException)
        { Assert.Inconclusive("A GTK3 native runtime is required."); return; }
        using var window = new Gtk.Window { Title = "GTK Unicode accessible regression" };
        using var host = new GtkRenderSurfaceHost();
        using var scene = new DrawingScene();
        using var editor = new DrawingTextBox { Text = "initial", Width = 240, Height = 40 };
        scene.Children.Add(editor); scene.Arrange(new Rect(0, 0, 300, 100));
        editor.Arrange(new Rect(0, 0, 240, 40));
        host.SetSemanticRoot(scene);
        window.Add((Gtk.Widget)host.PlatformView.View!); window.ShowAll();
        var area = GtkHostWidgets.DrawingWidget(host);
        // Peers are normally published by the first rendered frame. This test has
        // no renderer, so publish the arranged semantic tree before querying ATK.
        var update = typeof(GtkRenderSurfaceHost).GetMethod("UpdateSemantics", BindingFlags.Instance | BindingFlags.NonPublic)!;
        update.Invoke(host, null);
        using var accessible = area.Accessible.RefAccessibleChild(0);
        var nativeText = Atk.TextAdapter.GetObject(accessible.Handle, false);
        Assert.IsNotNull(nativeText, "The native ATK Text interface must be registered, not just its managed wrapper.");
        try
        {
            editor.AcceptsReturn = true;
            editor.Text = "ab\r\n\r\n中文😀";
            update.Invoke(host, null);
            Assert.AreEqual("中文😀", nativeText.GetStringAtOffset(6, Atk.TextGranularity.Line, out var lineStart, out var lineEnd));
            Assert.AreEqual(6, lineStart); Assert.AreEqual(9, lineEnd);
            editor.AcceptsReturn = false;
            foreach (var value in new[] { "中文😀e\u0301", "中😀", "", "typing" })
            {
                editor.Text = value;
                update.Invoke(host, null);
                Assert.AreEqual(value, nativeText.GetText(0, -1));
            }
            scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(editor.Focus());
            editor.Text = "";
            var textInput = host.Surface.GetFeature<IRenderSurfaceTextInputFeature>()!;
            using var input = textInput.BindTextInput(scene.OnTextInput, scene.OnTextComposition);
            // Exercise the native IM signal, not just the managed Text setter.
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var context = (MicroSugar.Mxui.GTK.Native.Gtk.InputContext)input.GetType().GetField("_context", flags)!.GetValue(input)!;
            input.GetType().GetField("_focused", flags)!.SetValue(input, true);
            g_signal_emit_by_name(context.Handle, "commit", "中文😀");
            update.Invoke(host, null);
            Assert.AreEqual("中文😀", editor.Text);
            Assert.AreEqual(editor.Text, nativeText.GetText(0, -1));
        }
        finally { window.Destroy(); }
    }
    [TestMethod]
    [DataRow("A😀B", "A中B", 1, "😀", "中")]
    [DataRow("😀X", "😀YX", 1, "", "Y")]
    [DataRow("A😀e\u0301Z", "AZ", 1, "😀e\u0301", "")]
    [DataRow("same", "same", 4, "", "")]
    public void TextChangeUsesUnicodeScalarOffsets(string before, string after,
        int expectedStart, string expectedRemoved, string expectedInserted)
    {
        var delta = GtkRenderSurfaceHost.ChangedScalars(before, after);
        Assert.AreEqual(expectedStart, delta.Start);
        Assert.AreEqual(expectedRemoved, delta.Removed);
        Assert.AreEqual(expectedInserted, delta.Inserted);
    }
}
