using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class Gtk4SurfaceInputTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void CommitWithoutPreeditEndReleasesNavigationKeys()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        using var host = new Gtk4RenderSurfaceHost();
        var input = host.Surface.GetFeature<IRenderSurfaceTextInputFeature>();
        Assert.IsNotNull(input);
        var keyboard = (IKeyboardCompositionSource)input;
        bool? composingAtCommit = null;
        using var lease = input.BindTextInput(_ => composingAtCommit = keyboard.IsComposing, _ => { });

        // Replay the GTK signals without depending on a particular installed IME.
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var context = (Gtk.IMContext)lease.GetType().GetField("_context", flags)!.GetValue(lease)!;
        lease.GetType().GetField("_focused", flags)!.SetValue(lease, true);
        var handle = context.Handle.DangerousGetHandle();
        Emit(handle, "preedit-start", null);
        Assert.IsTrue(keyboard.IsComposing);
        Emit(handle, "commit", "你好");
        Assert.AreEqual(false, composingAtCommit);
        Assert.IsFalse(keyboard.IsComposing);
        Emit(handle, "preedit-start", null);
        Assert.IsTrue(keyboard.IsComposing);
        Emit(handle, "preedit-end", null);
        Assert.IsFalse(keyboard.IsComposing);

        [System.Runtime.InteropServices.DllImport("libgobject-2.0.so.0", EntryPoint = "g_signal_emit_by_name")]
        static extern void Emit(nint instance, string signal, string? value);
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void RadioPeersKeepGroupsAcrossSelectionUpdatesAndDetachOnScopeChange()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        using var host = new Gtk4RenderSurfaceHost();
        using var scene = new MicroSugar.Mxui.DrawControls.DrawingScene();
        using var stack = new MicroSugar.Mxui.DrawControls.DrawingStack();
        using var first = new MicroSugar.Mxui.DrawControls.DrawingRadioButton { Content = "First", GroupName = "one", IsChecked = true };
        using var second = new MicroSugar.Mxui.DrawControls.DrawingRadioButton { Content = "Second", GroupName = "one" };
        using var third = new MicroSugar.Mxui.DrawControls.DrawingRadioButton { Content = "Third", GroupName = "one" };
        stack.Children.Add(first); stack.Children.Add(second); stack.Children.Add(third);
        scene.Children.Add(stack); scene.Arrange(new Rect(0, 0, 200, 180));
        first.Arrange(new Rect(0, 0, 200, 40)); second.Arrange(new Rect(0, 40, 200, 40)); third.Arrange(new Rect(0, 80, 200, 40));
        host.SetSemanticRoot(scene);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var update = typeof(Gtk4RenderSurfaceHost).GetMethod("UpdateSemantics", flags)!;
        var peers = (Dictionary<int, Gtk.Widget>)typeof(Gtk4RenderSurfaceHost).GetField("_semanticPeers", flags)!.GetValue(host)!;
        void Refresh() => update.Invoke(host, null);
        Refresh();
        var a = peers.Values.OfType<Gtk.CheckButton>().Single(peer => peer.Label == "First");
        var b = peers.Values.OfType<Gtk.CheckButton>().Single(peer => peer.Label == "Second");
        var c = peers.Values.OfType<Gtk.CheckButton>().Single(peer => peer.Label == "Third");
        for (var i = 0; i < 12; i++)
        {
            b.SetActive(true); Refresh();
            Assert.IsTrue(second.IsChecked); Assert.IsFalse(first.IsChecked); Assert.IsFalse(third.IsChecked);
            c.SetActive(true); Refresh();
            Assert.IsTrue(third.IsChecked); Assert.IsFalse(first.IsChecked); Assert.IsFalse(second.IsChecked);
            a.SetActive(true); Refresh();
            Assert.IsTrue(first.IsChecked); Assert.IsFalse(second.IsChecked); Assert.IsFalse(third.IsChecked);
        }
        second.GroupName = "two"; Refresh();
        b.SetActive(true); Refresh();
        Assert.IsTrue(first.IsChecked); Assert.IsTrue(second.IsChecked);
        Assert.IsTrue(a.GetActive()); Assert.IsTrue(b.GetActive());
        second.GroupName = "one"; Refresh();
        Assert.IsFalse(first.IsChecked); Assert.IsTrue(second.IsChecked);
        Assert.IsFalse(a.GetActive()); Assert.IsTrue(b.GetActive());
        stack.Children.Remove(second); Refresh();
        c.SetActive(true); Refresh(); Assert.IsTrue(third.IsChecked);
        host.SetSemanticRoot(null); Refresh(); Assert.AreEqual(0, peers.Count);
        host.SetSemanticRoot(scene); Refresh();
        Assert.AreEqual(2, peers.Values.OfType<Gtk.CheckButton>().Count());
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void MultilineSemanticPeerPreservesParagraphsAndReleasesItsBufferWhenModeChanges()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        using var host = new Gtk4RenderSurfaceHost();
        using var scene = new MicroSugar.Mxui.DrawControls.DrawingScene();
        using var editor = new MicroSugar.Mxui.DrawControls.DrawingTextBox { AcceptsReturn = true, Text = "first\nsecond" };
        scene.Children.Add(editor); scene.Arrange(new Rect(0, 0, 180, 100)); editor.Arrange(new Rect(0, 0, 180, 100));
        host.SetSemanticRoot(scene);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var update = typeof(Gtk4RenderSurfaceHost).GetMethod("UpdateSemantics", flags)!;
        var peers = (Dictionary<int, Gtk.Widget>)typeof(Gtk4RenderSurfaceHost).GetField("_semanticPeers", flags)!.GetValue(host)!;
        var buffers = (Dictionary<int, Gtk.TextBuffer>)typeof(Gtk4RenderSurfaceHost).GetField("_semanticTextBuffers", flags)!.GetValue(host)!;
        update.Invoke(host, null);
        Assert.AreEqual(1, peers.Count);
        Assert.IsInstanceOfType<Gtk.TextView>(peers.Values.Single());
        var buffer = buffers.Values.Single();
        buffer.GetBounds(out var start, out var end);
        try { Assert.AreEqual("first\nsecond", buffer.GetText(start, end, true)); }
        finally { start.Dispose(); end.Dispose(); }
        buffer.SetText("edited\nparagraph", -1);
        Assert.AreEqual("edited\nparagraph", editor.Text);
        editor.AcceptsReturn = false; editor.Text = "single";
        update.Invoke(host, null);
        Assert.IsInstanceOfType<Gtk.Entry>(peers.Values.Single());
        Assert.AreEqual(0, buffers.Count);
        host.SetSemanticRoot(null); update.Invoke(host, null);
        Assert.AreEqual(0, peers.Count);
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void TextLeaseCanBindBeforeSurfaceIsMapped()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        using var host = new Gtk4RenderSurfaceHost();
        var feature = host.Surface.GetFeature<IRenderSurfaceTextInputFeature>();
        Assert.IsNotNull(feature);
        var emptyPreeditCount = 0;
        using var lease = feature.BindTextInput(_ => { }, e =>
        { if (e.Text.Length == 0) emptyPreeditCount++; });
        feature.SetCaretBounds(null);
        feature.SetCaretBounds(null);
        Assert.AreEqual(0, emptyPreeditCount);
        feature.SetCaretBounds(new Rect(2, 3, 1, 14));
        feature.SetCaretBounds(null);
        var firstResetCount = emptyPreeditCount;
        feature.SetCaretBounds(null);
        Assert.AreEqual(firstResetCount, emptyPreeditCount);
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void InputLeaseIsExclusiveAndRebindsAfterDisposal()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");

        using var window = Gtk.Window.New();
        using var host = new Gtk4RenderSurfaceHost();
        var outer = host.PlatformView.View as Gtk.Overlay
            ?? throw new InvalidOperationException("GTK4 render host did not create an accessibility-capable surface.");
        var area = outer.Child as Gtk.DrawingArea
            ?? throw new InvalidOperationException("GTK4 render host did not create a drawing area.");
        Assert.AreEqual(Gtk.Align.Fill, area.Halign);
        Assert.AreEqual(Gtk.Align.Fill, area.Valign);
        window.SetChild(outer);
        window.Present();

        var input = host.Surface.GetFeature<IRenderSurfaceInputFeature>();
        var direct = host.Surface.GetFeature<IRenderSurfaceDirectInputFeature>();
        Assert.IsNotNull(input);
        Assert.IsNotNull(direct);
        Assert.IsTrue(ReferenceEquals(input, direct));
        var textInput = host.Surface.GetFeature<IRenderSurfaceTextInputFeature>();
        Assert.IsNotNull(textInput);
        Assert.IsTrue(ReferenceEquals(input, textInput));
        var textLease = textInput.BindTextInput(_ => { }, _ => { });
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            textInput.BindTextInput(_ => { }, _ => { }));
        textInput.SetCaretBounds(new Rect(2, 3, 1, 14));
        textInput.SetCaretBounds(null);

        var cursor = host.Surface.GetFeature<IRenderSurfaceCursorFeature>();
        Assert.IsNotNull(cursor);
        cursor.SetCursor(CursorShape.Hand);
        Assert.IsNotNull(area.GetCursor());
        cursor.SetCursor(CursorShape.Default);

        var target = new PointerTarget();
        using (direct.BindInput(target, _ => { }, _ => { }))
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => direct.BindInput(target, _ => { }, _ => { }));
            input.SetInputEnabled(true, true);
            Assert.IsTrue(area.GetSensitive());
            Assert.IsTrue(area.GetFocusable());
            Assert.IsTrue(input.RequestFocus());
            input.SetInputEnabled(false, false);
            Assert.IsFalse(area.GetSensitive());
            Assert.IsFalse(area.GetFocusable());
        }

        var remainingLease = direct.BindInput(target, _ => { }, _ => { });
        input.SetInputEnabled(true, true);

        host.Dispose();
        Assert.IsNull(host.Surface.GetFeature<IRenderSurfaceCursorFeature>());
        remainingLease.Dispose(); // Host disposal also ends an outstanding lease.
        textLease.Dispose();
        window.Destroy();
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void NativeScrollUsesTrackedSlotPositionAndRetiresWithInputLease()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        using var window = Gtk.Window.New(); using var parent = Gtk.Fixed.New();
        using var area = Gtk.DrawingArea.New(); using var native = Gtk.DrawingArea.New();
        area.SetSizeRequest(320, 240); native.SetSizeRequest(80, 60);
        parent.Put(area, 40, 50); parent.Put(native, 100, 120); window.SetChild(parent);
        using var controller = Gtk.EventControllerScroll.New(Gtk.EventControllerScrollFlags.BothAxes);
        native.AddController(controller);
        try
        {
            window.Present();
            // A widget can be mapped before GtkFixed applies the children's transforms.
            Assert.IsTrue(Gtk4TestFrames.WaitUntil(() => area.GetAllocatedWidth() >= 320 &&
                native.GetAllocatedWidth() >= 80),
                $"GTK must allocate both scroll peers before dispatch. Area={area.GetAllocatedWidth()}, native={native.GetAllocatedWidth()}.");
            using var input = new Gtk4SurfaceInput(area); var target = new PointerTarget();
            using var lease = input.BindInput(target, _ => { }, _ => { });
            Assert.IsTrue(input.ForwardNativeScroll(controller, 0, 1, new Point(10, 15)));
            Assert.IsNotNull(target.Wheel);
            var factor = MicroSugar.Mxui.GTK4.Dpi.FactorOf(area);
            Assert.AreEqual(70 / factor, target.Wheel.X!.Value, 0.01);
            Assert.AreEqual(85 / factor, target.Wheel.Y!.Value, 0.01);
            input.SetInputEnabled(false, false); target.Wheel = null;
            Assert.IsFalse(input.ForwardNativeScroll(controller, 0, 1, new Point(10, 15)));
            Assert.IsNull(target.Wheel);
            input.SetInputEnabled(true, false); lease.Dispose();
            Assert.IsFalse(input.ForwardNativeScroll(controller, 0, 1, new Point(10, 15)));
        }
        finally { native.RemoveController(controller); window.Destroy(); }
    }

    private sealed class PointerTarget : IPointerTarget
    {
        public event EventHandler<PointerEventArgs>? PointerPressed { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerMoved { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerReleased { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerEntered { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerExited { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerWheelChanged { add { } remove { } }
        public void OnPointerPressed(PointerEventArgs? e = null) { }
        public void OnPointerMoved(PointerEventArgs? e = null) { }
        public void OnPointerReleased(PointerEventArgs? e = null) { }
        public void OnPointerEntered(PointerEventArgs? e = null) { }
        public void OnPointerExited(PointerEventArgs? e = null) { }
        internal PointerEventArgs? Wheel;
        public void OnPointerWheelChanged(PointerEventArgs? e = null) { Wheel = e; if (e is not null) e.Handled = true; }
        public void OnPointerCancelled(PointerEventArgs? e = null) { }
    }
}
