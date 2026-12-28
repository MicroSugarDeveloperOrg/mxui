using System.Reflection;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK4.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class Gtk4ScalarValueTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void ComboPeerKeepsNameRoleAndReadOnlyValueAcrossSelectionChanges()
    {
        Gtk.Module.Initialize(); if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        using var host = new Gtk4RenderSurfaceHost(); using var scene = new DrawingScene(null);
        using var picker = new DrawingTreeSelect { AutomationName = "地区", PlaceholderText = "请选择", Width = 320, Height = 32 };
        var leaf = new DrawingTreeViewItem { Header = "杭州😀" }; picker.ItemsSource = new[] { leaf };
        scene.Content = picker; scene.Arrange(new Rect(0, 0, 640, 480)); host.SetSemanticRoot(scene);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var update = typeof(Gtk4RenderSurfaceHost).GetMethod("UpdateSemantics", flags)!;
        var peers = (Dictionary<int, Gtk.Widget>)typeof(Gtk4RenderSurfaceHost).GetField("_semanticPeers", flags)!.GetValue(host)!;
        void Refresh() => update.Invoke(host, null);
        Refresh(); var peer = peers.Values.OfType<Gtk.Entry>().Single(); var editable = (Gtk.Editable)peer;
        Assert.AreEqual(Gtk.AccessibleRole.ComboBox, peer.AccessibleRole); Assert.AreEqual("", editable.GetText()); Assert.IsFalse(editable.Editable);
        picker.SelectedItem = leaf; Refresh(); Assert.AreEqual("杭州😀", editable.GetText());
        Assert.AreEqual(1, peers.Values.Count(item => item.AccessibleRole == Gtk.AccessibleRole.Option));
        Assert.AreSame(peer, peers.Values.OfType<Gtk.Entry>().Single());
        editable.SetText("unaccepted"); Assert.AreEqual("杭州😀", editable.GetText()); Assert.AreSame(leaf, picker.SelectedItem);
        picker.SelectedItem = null; Refresh(); Assert.AreEqual("", editable.GetText());
        Assert.AreEqual(0, peers.Values.Count(item => item.AccessibleRole == Gtk.AccessibleRole.Option));
        Assert.AreEqual("地区", picker.SemanticName); Assert.AreEqual(Gtk.AccessibleRole.ComboBox, peer.AccessibleRole);
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 30; i++) { picker.SelectedItem = i % 2 == 0 ? leaf : null; Refresh(); Assert.AreSame(peer, peers.Values.OfType<Gtk.Entry>().Single()); Assert.AreEqual(i % 2 == 0 ? "杭州😀" : "", editable.GetText()); }
        watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"GTK4 scalar publication, 30 updates, 640x480 arranged scene, native Entry: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B. Includes reflective test dispatch; no drawing/FPS claim.");
        Assert.IsLessThan(5000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(64L * 1024 * 1024, bytes);
    }
}
