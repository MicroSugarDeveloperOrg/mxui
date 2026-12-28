using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Backend = MicroSugar.Mxui.GTK4.Rendering.Gtk4DrawingSnapshotBackend;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class MountedTextSnapshotTests
{
    [ClassInitialize]
    public static void InitializeNativeModules(TestContext _) => Gtk.Module.Initialize();

    [TestMethod, DoNotParallelize, TestCategory("GtkDisplay")]
    public void SurfaceFormatterResumesWithDifferentWidthsAfterFrame()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        using var window = Gtk.Window.New();
        using var host = new GTK4.Rendering.Gtk4RenderSurfaceHost();
        window.SetDefaultSize(640, 480);
        window.SetChild((Gtk.Widget)host.PlatformView.View!);
        try
        {
            host.SetFrame(new Rect(0, 0, 640, 480));
            host.Frame += (_, _) => host.BeginDraw().Dispose();
            window.Present();
            host.RequestFrame();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (host.GetFeature<IRenderSurfaceTextLayoutFeature>() is null && clock.ElapsedMilliseconds < 3000)
            {
                GLib.MainContext.Default().Iteration(false);
                Thread.Sleep(2);
            }
            var provider = host.GetFeature<IRenderSurfaceTextLayoutFeature>() as ITextLayoutProvider;
            Assert.IsNotNull(provider);
            const string text = "one two three four five six seven eight nine ten eleven twelve thirteen fourteen";
            using var formatter = provider.CreateTextFormatter(new TextLayoutRequest(text, new FontDescriptor(fontSize: 16)));
            using var first = formatter.FormatLine(0, 52)!;
            using var second = formatter.FormatLine(first.Length, 240, first)!;
            using var third = formatter.FormatLine(second.Start + second.Length, 64, second)!;
            Assert.IsTrue(first.Length > 0 && second.Length > first.Length);
            Assert.AreEqual(first.Length, second.Start);
            Assert.AreEqual(second.Start + second.Length, third.Start);
            Assert.IsTrue(third.Length > 0 && third.Length < second.Length);
            Assert.AreEqual(third.Start, third.HitTestPoint(new Point(0, 2)).Position.TextPosition);
        }
        finally
        {
            window.SetChild(null);
            window.Destroy();
        }
    }

    [TestMethod]
    public void SnapshotQueriesDoNotNeedAnActiveFrame()
    {
        var backend = new Backend();
        Assert.IsTrue(backend.TryGetTextLayoutProvider(1.5, out var provider));
        using var formatter = provider!.CreateTextFormatter(new TextLayoutRequest(
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen",
            new FontDescriptor(fontSize: 16)));
        using var first = formatter.FormatLine(0, 52)!;
        using var second = formatter.FormatLine(first.Length, 240, first)!;
        using var third = formatter.FormatLine(second.Start + second.Length, 64, second)!;
        Assert.IsTrue(first.Length > 0 && second.Length > first.Length && third.Length > 0);
        Assert.AreEqual(first.Length + second.Length, third.Start);
        Assert.AreEqual(third.Start, third.HitTestPoint(new Point(0, 2)).Position.TextPosition);
        using var layout = provider!.CreateTextLayout(new TextLayoutRequest("A😀B", new FontDescriptor(fontSize: 20)));
        Assert.IsTrue(layout.TryGetGeometry(out var query));
        var caret = query!.HitTestTextPosition(new TextCaretPosition(1));
        Assert.IsTrue(caret.X > 0);
        Assert.AreEqual(1, query.HitTestPoint(new Point(caret.X, 5)).Position.TextPosition);
        Assert.IsTrue(query.HitTestTextRange(1, 2).Any(r => r.Width > 0));
        layout.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => query.HitTestPoint(default));
    }

    [TestMethod]
    public void CaptureUsesIndependentLayoutForWrappedRichTextAndEmoji() =>
        MountedTextSnapshot.Verify(new Backend(), new Backend());
}
