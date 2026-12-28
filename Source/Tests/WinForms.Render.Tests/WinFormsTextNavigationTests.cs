using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class WinFormsTextNavigationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, DataRow("Arial", 14d, 1d), DataRow("Arial", 14d, 1.5d), DataRow("Arial", 24d, 2d)]
    [DataRow("Segoe UI", 14d, 1d), DataRow("Alibaba PuHuiTi 3.0", 14d, 1d)]
    public void PlainTextEveryArrowAdvancesOneCharacterWithNativeGeometry(string font, double size, double scale)
    {
        using var bitmap = new Bitmap(1280, 840); using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(1280 / scale, 840 / scale), 1280, 840, scale, 1), () => { });
        var context = (IMultilineTextGeometryContext)session.Context;
        using var layout = context.CreateTextLayout(new("abcdef", new FontDescriptor(font, size)));
        for (var i = 1; i < 6; i++)
            Assert.AreEqual(context.GetCaretBounds(layout, new TextCaretPosition(i)).X,
                context.GetCaretBounds(layout, new TextCaretPosition(i, TextCaretAffinity.Upstream)).X, 0.0001);
        var navigation = new TextVisualNavigation(context, layout); var current = new TextCaretPosition(0);
        for (var i = 1; i <= 6; i++)
        {
            var next = navigation.Move(current, true);
            TestContext.WriteLine($"{font}: {current} ({context.GetCaretBounds(layout, current).X:R}) -> {next} ({context.GetCaretBounds(layout, next).X:R})");
            Assert.AreEqual(i, next.TextPosition); current = next;
        }
        for (var i = 5; i >= 0; i--) { current = navigation.Move(current, false); Assert.AreEqual(i, current.TextPosition); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void ConsecutiveSceneArrowsAdvanceWithOrWithoutPaintBetweenKeys(bool paintBetween)
    {
        using var bitmap = new Bitmap(1280, 840); using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(1280, 840), 1280, 840, 1, 1), () => { });
        using var scene = new DrawingScene(); using var box = new DrawingTextBox { Text = "abcdef", TextStyle = new FontDescriptor("Arial", 14) };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 1280, 840)); box.Arrange(new Rect(0, 0, 320, 32));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); box.Focus(); box.DrawTemplateContent(session.Context);
        scene.OnKeyDown(new(Key.Home));
        for (var i = 1; i <= 6; i++)
        {
            scene.OnKeyDown(new(Key.Right)); scene.OnKeyUp(new(Key.Right));
            if (paintBetween) box.DrawTemplateContent(session.Context);
            Assert.AreEqual(i, box.Selection.Start); Assert.AreEqual(0, box.Selection.Length);
        }
        scene.OnKeyDown(new(Key.Home));
        scene.OnKeyDown(new(Key.Right)); scene.OnKeyDown(new(Key.Right, isRepeat: true));
        Assert.AreEqual(2, box.Selection.Start);
        scene.OnKeyDown(new(Key.Right, ModifierKeys.Shift)); scene.OnKeyDown(new(Key.Right, ModifierKeys.Shift, isRepeat: true));
        Assert.AreEqual(new TextSelection(2, 2), box.Selection);
    }

    [TestMethod]
    public void NativeNavigationKeepsBidiSidesAndGraphemes()
    {
        using var bitmap = new Bitmap(1280, 840); using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(1280, 840), 1280, 840, 1, 1), () => { });
        var context = (IMultilineTextGeometryContext)session.Context;
        foreach (var value in new[] { "abc אבג xyz", "a e\u0301👩‍💻 אבג", "a\u200db" })
        {
            using var layout = context.CreateTextLayout(new(value, new FontDescriptor("Arial", 14)));
            var navigation = new TextVisualNavigation(context, layout); var current = new TextCaretPosition(0);
            var boundaries = System.Globalization.StringInfo.ParseCombiningCharacters(value).Append(value.Length).ToHashSet();
            var points = new List<Rect> { context.GetCaretBounds(layout, current) };
            for (var i = 0; i < value.Length * 2; i++)
            {
                var next = navigation.Move(current, true); if (next == current) break;
                var bounds = context.GetCaretBounds(layout, next);
                Assert.IsTrue(bounds.X > points[^1].X); Assert.IsTrue(boundaries.Contains(next.TextPosition));
                points.Add(bounds); current = next;
            }
            var rightEdge = boundaries.SelectMany(p => new[] { TextCaretAffinity.Downstream, TextCaretAffinity.Upstream }
                .Select(affinity => context.GetCaretBounds(layout, new TextCaretPosition(p, affinity)).X)).Max();
            Assert.AreEqual(rightEdge, points[^1].X, 0.0001, "A trailing RTL run ends at its visual edge, not necessarily at the logical text length.");
            for (var i = points.Count - 2; i >= 0; i--)
            { current = navigation.Move(current, false); Assert.AreEqual(points[i].X, context.GetCaretBounds(layout, current).X, 0.0001); }
        }
        using var mixed = context.CreateTextLayout(new("abc אבג xyz", new FontDescriptor("Arial", 14)));
        Assert.IsTrue(Math.Abs(context.GetCaretBounds(mixed, new TextCaretPosition(4)).X -
            context.GetCaretBounds(mixed, new TextCaretPosition(4, TextCaretAffinity.Upstream)).X) > 1);
    }

    [TestMethod, TestCategory("Performance")]
    public void FullInputsPageArrowRoundTripsKeepBoundedWork()
    {
        using var bitmap = new Bitmap(1280, 840); using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(1280, 840), 1280, 840, 1, 1), () => { });
        using var scene = new DrawingScene(); using var page = new RenderSampleInputs(); using var styles = AntDesignStyles.Attach(scene);
        scene.Content = page; scene.Measure(1280, 840); scene.Arrange(new Rect(0, 0, 1280, 840)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var box = Walk(page).OfType<DrawingTextBox>().Single(x => x.Placeholder == "Small"); box.Text = "abcdef"; box.Focus();
        box.DrawTemplateContent(session.Context); scene.OnKeyDown(new(Key.Home)); var root = box.TemplateRoot;
        void Cycle()
        {
            for (var i = 1; i <= 6; i++) { scene.OnKeyDown(new(Key.Right)); Assert.AreEqual(i, box.Selection.Start); }
            for (var i = 5; i >= 0; i--) { scene.OnKeyDown(new(Key.Left)); Assert.AreEqual(i, box.Selection.Start); }
        }
        for (var i = 0; i < 10; i++) Cycle();
        var before = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 50; i++) Cycle();
        watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.WriteLine($"1280x840 full Inputs page, GDI geometry, 10 warmups, 50 six-character arrow round trips: {watch.Elapsed.TotalMilliseconds:F2} ms, {bytes} B.");
        Assert.AreSame(root, box.TemplateRoot); Assert.AreSame(box, scene.FocusedElement); Assert.AreEqual("abcdef", box.Text);
        Assert.IsTrue(watch.Elapsed.TotalSeconds < 10); Assert.IsTrue(bytes < 128L * 1024 * 1024);
    }

    private static IEnumerable<IDrawingElement> Walk(IDrawingElement node)
    { yield return node; if (node is IDrawingContainer container) foreach (var child in container.Children) foreach (var nested in Walk(child)) yield return nested; }
}
