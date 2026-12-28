using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Reflection;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class GtkSurfaceInputTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [TestCategory("GtkDisplay")]
    public void SurfaceInputLeaseIsExclusiveAndDisposedWithHost(bool gpu)
    {
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException) { Assert.Inconclusive("A GTK3 native runtime is required."); return; }
        catch (TypeInitializationException e) when (e.InnerException is DllNotFoundException)
        { Assert.Inconclusive("A GTK3 native runtime is required."); return; }
        using var window = new Gtk.Window { Title = "GTK render input test" };
        using IRenderSurfaceHost host = gpu ? new MicroSugar.Mxui.GTK.Rendering.OpenGL.GtkOpenGlRenderSurfaceHost() : new GtkRenderSurfaceHost();
        var surface = host.PlatformView.View as Gtk.Overlay
            ?? throw new InvalidOperationException("GTK render host did not create an overlay.");
        var area = surface.Child;
        using var parent = new Gtk.Fixed();
        parent.Put(surface, 30, 40);
        area.SetSizeRequest(200, 100);
        window.Add(parent);
        window.ShowAll();

        var input = host.Surface.GetFeature<IRenderSurfaceInputFeature>();
        var direct = host.Surface.GetFeature<IRenderSurfaceDirectInputFeature>();
        Assert.IsNotNull(input);
        Assert.IsNotNull(direct);
        Assert.IsTrue(ReferenceEquals(input, direct));
        var textInput = host.Surface.GetFeature<IRenderSurfaceTextInputFeature>();
        Assert.IsNotNull(textInput);
        Assert.IsTrue(ReferenceEquals(input, textInput));
        var emptyPreeditCount = 0;
        var textLease = textInput.BindTextInput(_ => { }, e =>
        { if (e.Text.Length == 0) emptyPreeditCount++; });
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            textInput.BindTextInput(_ => { }, _ => { }));
        textInput.SetCaretBounds(new Rect(2, 3, 1, 14));
        textInput.SetCaretBounds(null);
        var firstResetCount = emptyPreeditCount;
        textInput.SetCaretBounds(null);
        Assert.AreEqual(firstResetCount, emptyPreeditCount);

        var cursor = host.Surface.GetFeature<IRenderSurfaceCursorFeature>();
        Assert.IsNotNull(cursor);
        cursor.SetCursor(CursorShape.Hand);
        var inputWindow = gpu || area.HasWindow ? area.Window : area.Window.Children.First(child => child.UserData == area.Handle);
        Assert.IsNotNull(inputWindow.Cursor);
        cursor.SetCursor(CursorShape.Default);

        var target = new PointerTarget();
        using (direct.BindInput(target, _ => { }, _ => { }))
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => direct.BindInput(target, _ => { }, _ => { }));
            input.SetInputEnabled(true, true);
            Assert.IsTrue(area.Sensitive);
            Assert.IsTrue(area.CanFocus);
            input.RequestFocus();
            var scale = MicroSugar.Mxui.GTK.GtkViewLayout.GetLogicalToGtkScale(area);
            var caret = GtkSurfaceInput.CaretRectangle(area, new Rect(12, 18, 1, 14));
            if (gpu)
            {
                Assert.IsFalse(area.HasWindow);
                Assert.IsTrue(area.TranslateCoordinates(window, 0, 0, out var x, out var y));
                Assert.AreEqual(x + (int)Math.Round(12 * scale), caret.X);
                Assert.AreEqual(y + (int)Math.Round(18 * scale), caret.Y);
                Assert.AreSame(area, ((Gtk.Accessible)area.Accessible).Widget);
            }
            else
            {
                // Owned DrawingArea windows use local client coordinates.
                if (area.HasWindow) Assert.AreEqual((int)Math.Round(12 * scale), caret.X);
            }
            var template = (Gdk.EventButton)Gdk.EventHelper.New(Gdk.EventType.ButtonPress);
            template.Window = area.HasWindow ? area.Window : area.Window.Children.First(child => child.UserData == area.Handle);
            // Event.Window does not acquire a reference; Copy gives the queued
            // event its own window reference, paired with EventHelper.Free.
            var pointer = (Gdk.EventButton)Gdk.EventHelper.Copy(template);
            template.Window = null;
            Gdk.EventHelper.Free(template);
            try
            {
                pointer.Button = 1; pointer.X = 12 * scale; pointer.Y = 18 * scale;
                area.ProcessEvent(pointer);
                Assert.IsNotNull(target.Pressed);
                Assert.AreEqual(12d, target.Pressed.X.GetValueOrDefault(double.NaN), 0.001);
                Assert.AreEqual(18d, target.Pressed.Y.GetValueOrDefault(double.NaN), 0.001);
                pointer.Type = Gdk.EventType.ButtonRelease;
                area.ProcessEvent(pointer);
                Assert.IsNotNull(target.Released);
                Assert.AreEqual(12d, target.Released.X.GetValueOrDefault(double.NaN), 0.001);
                Assert.AreEqual(18d, target.Released.Y.GetValueOrDefault(double.NaN), 0.001);
            }
            finally { Gdk.EventHelper.Free(pointer); }
            input.SetInputEnabled(false, false);
            Assert.IsFalse(area.Sensitive);
            Assert.IsFalse(area.CanFocus);
        }

        var remainingLease = direct.BindInput(target, _ => { }, _ => { });
        host.Dispose();
        if (!gpu) Assert.IsNull(host.Surface.GetFeature<IRenderSurfaceCursorFeature>());
        remainingLease.Dispose();
        textLease.Dispose();
        window.Destroy();
    }

    // Probe an independent native IM context, without going through the surface binding.
    // Some GTK3 distributions accept dead_acute but provide no intermediate preedit string.
    private static unsafe void RequireDeadAcutePreedit(Gtk.Widget area)
    {
        using var probe = new MicroSugar.Mxui.GTK.Native.Gtk.InputContext { ContextId = "gtk-im-context-simple" };
        var key = (Gdk.EventKey)Gdk.EventHelper.New(Gdk.EventType.KeyPress);
        key.Window = area.Window;
        key.KeyValue = (uint)Gdk.Key.dead_acute;
        try
        {
            A3.gtk_im_context_set_client_window(probe.Handle, area.Window.Handle);
            A3.gtk_im_context_focus_in(probe.Handle);
            var handled = A3.gtk_im_context_filter_keypress(probe.Handle, key.Handle);
            nint text = 0;
            A3.gtk_im_context_get_preedit_string(probe.Handle, (nint)(&text), 0, 0);
            try
            {
                if (handled == 0 || text == 0 || *(byte*)text == 0)
                    Assert.Inconclusive($"Native GTK3 gtk-im-context-simple produced no dead_acute preedit (handled={handled}).");
            }
            finally { A3.g_free(text); }
        }
        finally
        {
            probe.FocusOut();
            probe.ClearClient();
            key.Window = null;
            Gdk.EventHelper.Free(key);
        }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow(false)]
    [DataRow(true)]
    public void NativePreeditClearsOnRemovalOrCloseAndCanRestartAfterRemount(bool close)
    {
        Gtk.Application.Init();
        using var window = new Gtk.Window { Title = "GTK drawing preedit lifecycle" };
        using var host = new GtkRenderSurfaceHost();
        var surface = (Gtk.Overlay)host.PlatformView.View!;
        using var area = Gtk.Widget.FromHandle(surface.Child.Handle, MicroSugar.Mxui.GTK.Native.NativeOwnership.Borrowed);
        var input = host.Surface.GetFeature<IRenderSurfaceTextInputFeature>()!;
        var committed = new List<string>();
        var preedit = "";
        using var binding = input.BindTextInput(e => committed.Add(e.Text), e => preedit = e.Text);
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var context = (MicroSugar.Mxui.GTK.Native.Gtk.InputContext)binding.GetType().GetField("_context", Flags)!.GetValue(binding)!;
        context.ContextId = "gtk-im-context-simple";
        var focused = binding.GetType().GetField("_focused", Flags)!;
        area.SetSizeRequest(200, 100);
        window.Add(surface);
        window.ShowAll();
        var destroyed = false;
        window.Connect("destroy", () => destroyed = true, e => Assert.Fail(e.Message));
        try
        {
            RequireDeadAcutePreedit(area);
            StartPreedit();
            if (close)
            {
                window.Close();
                for (var i = 0; i < 100 && !destroyed && Gtk.Application.EventsPending(); i++)
                    Gtk.Application.RunIteration(false);
                Assert.IsTrue(destroyed);
            }
            else window.Remove(surface);

            Assert.IsFalse(area.IsRealized);
            Assert.AreEqual("", preedit, "Unrealizing the drawing area must publish a preedit cancellation.");
            Assert.IsFalse(((IKeyboardCompositionSource)input).IsComposing);
            Assert.IsEmpty(committed);
            if (close) return;

            window.Add(surface);
            window.ShowAll();
            Assert.IsTrue(area.IsRealized);
            StartPreedit();
            Assert.IsTrue(FilterKey(Gdk.Key.e));
            CollectionAssert.AreEqual(new[] { "é" }, committed);
            Assert.AreEqual("", preedit);
        }
        finally
        {
            window.Destroy();
        }

        void StartPreedit()
        {
            // Focus the IM context independently of desktop activation so this
            // still covers unrealize when GTK sends the widget no focus-out.
            focused.SetValue(binding, true);
            context.FocusIn();
            Assert.IsTrue(FilterKey(Gdk.Key.dead_acute));
            Assert.IsNotEmpty(preedit, "GTK must publish actual preedit text.");
            Assert.IsTrue(((IKeyboardCompositionSource)input).IsComposing);
        }

        bool FilterKey(Gdk.Key key)
        {
            var inputEvent = (Gdk.EventKey)Gdk.EventHelper.New(Gdk.EventType.KeyPress);
            inputEvent.Window = area.Window;
            inputEvent.KeyValue = (uint)key;
            try { return context.FilterKeypress(inputEvent.Handle); }
            finally
            {
                inputEvent.Window = null;
                Gdk.EventHelper.Free(inputEvent);
            }
        }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void NativeScrollUsesDrawingLocalCoordinatesAndRetiresWithInputLease()
    {
        Gtk.Application.Init();
        using var window = new Gtk.Window { Title = "Native wheel routing" };
        using var parent = new Gtk.Fixed(); using var area = new Gtk.DrawingArea();
        using var native = new Gtk.DrawingArea();
        parent.Put(area, 40, 50); parent.Put(native, 100, 120);
        area.SetSizeRequest(320, 240); native.SetSizeRequest(80, 60);
        window.Add(parent); window.ShowAll();
        while (Gtk.Application.EventsPending()) Gtk.Application.RunIteration(false);
        using var input = new GtkSurfaceInput(area); var target = new PointerTarget();
        var lease = input.BindInput(target, _ => { }, _ => { });
        var e = (Gdk.EventScroll)Gdk.EventHelper.New(Gdk.EventType.Scroll);
        try
        {
            e.Window = native.Window; e.X = 10; e.Y = 15; e.Direction = Gdk.ScrollDirection.Down;
            Assert.IsTrue(input.ForwardNativeScroll(e.Handle)); Assert.IsNotNull(target.Wheel);
            var factor = MicroSugar.Mxui.GTK.GtkViewLayout.GetLogicalToGtkScale(area);
            Assert.AreEqual(70 / factor, target.Wheel.X!.Value, 0.01);
            Assert.AreEqual(85 / factor, target.Wheel.Y!.Value, 0.01);
            Assert.AreEqual(-120d, target.Wheel.DeltaY);
            input.SetInputEnabled(false, false); target.Wheel = null;
            Assert.IsFalse(input.ForwardNativeScroll(e.Handle)); Assert.IsNull(target.Wheel);
            input.SetInputEnabled(true, false); lease.Dispose();
            Assert.IsFalse(input.ForwardNativeScroll(e.Handle));
        }
        finally { e.Window = null; Gdk.EventHelper.Free(e); lease.Dispose(); window.Destroy(); }
    }

    private sealed class PointerTarget : IPointerTarget
    {
        public event EventHandler<PointerEventArgs>? PointerPressed { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerMoved { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerReleased { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerEntered { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerExited { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerWheelChanged { add { } remove { } }
        internal PointerEventArgs? Pressed, Released, Wheel;
        public void OnPointerPressed(PointerEventArgs? e = null) => Pressed = e;
        public void OnPointerMoved(PointerEventArgs? e = null) { }
        public void OnPointerReleased(PointerEventArgs? e = null) => Released = e;
        public void OnPointerEntered(PointerEventArgs? e = null) { }
        public void OnPointerExited(PointerEventArgs? e = null) { }
        public void OnPointerWheelChanged(PointerEventArgs? e = null) { Wheel = e; if (e is not null) e.Handled = true; }
        public void OnPointerCancelled(PointerEventArgs? e = null) { }
    }
}
