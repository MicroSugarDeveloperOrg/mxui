using System.Reflection;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class GtkScalarValueTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void ComboValueUsesNativeAtkTextWithoutChangingNameOrAllowingEdits()
    {
        Gtk.Application.Init();
        using var window = new Gtk.Window { Title = "GTK scalar value" }; using var host = new GtkRenderSurfaceHost();
        using var scene = new DrawingScene(null);
        using var picker = new DrawingTreeSelect { AutomationName = "地区", PlaceholderText = "请选择", Width = 320, Height = 32 };
        var leaf = new DrawingTreeViewItem { Header = "杭州😀" }; picker.ItemsSource = new[] { leaf };
        scene.Content = picker; scene.Arrange(new Rect(0, 0, 640, 480)); host.SetSemanticRoot(scene);
        window.Add((Gtk.Widget)host.PlatformView.View!); window.ShowAll();
        var area = GtkHostWidgets.DrawingWidget(host);
        var update = typeof(GtkRenderSurfaceHost).GetMethod("UpdateSemantics", BindingFlags.Instance | BindingFlags.NonPublic)!;
        void Refresh() => update.Invoke(host, null);
        try
        {
            Refresh(); using var peer = area.Accessible.RefAccessibleChild(0);
            var text = Atk.TextAdapter.GetObject(peer.Handle, false); Assert.IsNotNull(text);
            Assert.AreEqual(Atk.Role.ComboBox, peer.Role); Assert.AreEqual("地区", peer.Name); Assert.AreEqual("", text.GetText(0, -1));
            picker.SelectedItem = leaf; Refresh();
            var selection = Atk.SelectionAdapter.GetObject(peer.Handle, false); Assert.IsNotNull(selection);
            Assert.AreEqual(1, selection.SelectionCount); using var selected = selection.RefSelection(0); Assert.AreEqual("杭州😀", selected.Name);
            Assert.AreEqual("杭州😀", text.GetText(0, -1)); Assert.AreEqual("地区", peer.Name);
            using var states = peer.RefStateSet(); Assert.IsTrue(states.ContainsState(Atk.StateType.ReadOnly));
            var editable = Atk.EditableTextAdapter.GetObject(peer.Handle, false); Assert.IsNotNull(editable);
            editable.TextContents = "unaccepted"; Assert.AreSame(leaf, picker.SelectedItem);
            picker.SelectedItem = null; Refresh(); Assert.AreEqual("", text.GetText(0, -1));
            Assert.AreEqual(0, selection.SelectionCount);
            var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 30; i++) { picker.SelectedItem = i % 2 == 0 ? leaf : null; Refresh(); Assert.AreEqual(i % 2 == 0 ? "杭州😀" : "", text.GetText(0, -1)); }
            watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            Console.WriteLine($"GTK3 scalar publication, 30 updates, 640x480 arranged scene, native ATK: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B. Includes reflective test dispatch; no drawing/FPS claim.");
            Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(64L * 1024 * 1024, bytes);
        }
        finally { window.Destroy(); }
    }
}
