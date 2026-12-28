#define MXUI_SOURCE_MAPS
using System.ComponentModel;
using System.Diagnostics;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class TemplateDeclarationWorkTests
{
    private const string Path = "/themes/ThirdParty/Card.mxaml";
    private static readonly string Hash = new('A', 64);
    private static void Register(object node, int line = 1, string? hash = null) =>
        DrawingSourceMap.Register(node, Path, hash ?? Hash, line, 2, line, 12, "element");

    [TestMethod]
    public void DeclarationReuseKeepsTargetsResourcesAndHotReloadVersionsIndependent()
    {
        var first = new object(); var second = new object();
        Register(first); Register(second);
        var previous = DrawingSourceMap.Get(first)!;
        Assert.AreSame(previous, DrawingSourceMap.Get(second));
        Register(second, hash: new string('B', 64));
        Assert.AreSame(previous, DrawingSourceMap.Get(first));
        Assert.AreNotSame(previous, DrawingSourceMap.Get(second));
        Assert.AreEqual(Hash, previous.ContentHash);
        var resources = new DrawingResourceDictionary { ["accent"] = Brushes.Red };
        DrawingSourceMap.RegisterResource(resources, "accent", Path, Hash, 1, 2, 1, 12, "element");
        Assert.AreSame(previous, DrawingSourceMap.GetResource(resources, "accent"));
        resources["accent"] = Brushes.Blue;
        Assert.IsNull(DrawingSourceMap.GetResource(resources, "accent"));
        Assert.AreSame(previous, DrawingSourceMap.Get(first));
        Assert.ThrowsExactly<ArgumentException>(() => Register(new object(), hash: "bad digest"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Register(new object(), -1));
        // Bounded metadata retention: eviction cannot change a published span.
        for (var line = 20; line < 1120; line++) Register(new object(), line);
        Register(second);
        Assert.AreEqual(previous, DrawingSourceMap.Get(second));
        Assert.AreNotSame(previous, DrawingSourceMap.Get(second));
        Assert.AreSame(previous, DrawingSourceMap.Get(first));
    }

    private sealed class Model(string text) : INotifyPropertyChanged
    {
        public string Text { get; private set; } = text;
        public event PropertyChangedEventHandler? PropertyChanged;
        public void Change(string text) { Text = text; PropertyChanged?.Invoke(this, new(nameof(Text))); }
    }

    [TestMethod]
    public void BindingOwnsOnePathSnapshotAndStillRebindsDetachesAndWritesBack()
    {
        var source = new Model("first"); var replacement = new Model("second");
        using var target = new DrawingTextBox { Theme = null, DataContext = source };
        DrawingBindingPathSegment[] path = [new(typeof(Model), value => ((Model)value).Text,
            nameof(Model.Text), (value, text) => ((Model)value).Change((string)text!))];
        var binding = new DrawingDataContextBinding(new(false, null, false, null, mode: BindingMode.TwoWay), path);
        path[0] = new(typeof(Model), _ => "caller mutation", "wrong");
        target.SetBinding(DrawingTextBox.TextProperty, binding);
        Assert.AreEqual("first", target.Text);
        source.Change("updated"); Assert.AreEqual("updated", target.Text);
        target.DataContext = replacement; source.Change("stale");
        Assert.AreEqual("second", target.Text);
        target.Text = "written"; Assert.AreEqual("written", replacement.Text);
        target.ClearBinding(DrawingTextBox.TextProperty);
        var cleared = target.Text;
        replacement.Change("detached"); Assert.AreEqual(cleared, target.Text);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedTemplateDeclarationsHaveBoundedAllocationAndKeepFreshTargets()
    {
        var nodes = new object[95 * 13];
        for (var index = 0; index < nodes.Length; index++) nodes[index] = new object();
        for (var line = 1; line <= 13; line++) Register(new object(), line);
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew();
        for (var index = 0; index < nodes.Length; index++) Register(nodes[index], index % 13 + 1);
        clock.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"95 x 13 declaration registrations: {clock.Elapsed.TotalMilliseconds:F3} ms, {allocated} B.");
        for (var index = 0; index < 13; index++)
            Assert.AreSame(DrawingSourceMap.Get(nodes[index]), DrawingSourceMap.Get(nodes[index + 13]));
        Assert.IsTrue(allocated < nodes.Length * 256L, "Registration must not revalidate and allocate each source span.");
    }
}
