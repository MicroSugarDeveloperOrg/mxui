using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;
using Panel = System.Windows.Forms.Panel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.DrawControls;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class WinFormsTextInputTests
{
    [TestMethod]
    public void MultilineNativeEditorNavigatesAcrossCarriedOverridesAndIsolates() => Sta(() =>
    {
        using var bitmap=new Bitmap(240,750);using var graphics=Graphics.FromImage(bitmap);
        foreach(var value in new[] {"A \u202eXY ZW \u202dabc def\u202c QR MN\u202c B", "A \u2067אב גד \u2066abc def\u2069 זח טי\u2069 B"})
        {
            using var scene=new DrawingScene();
            using var editor=new DrawingTextBox {Text=value,AcceptsReturn=true,Wrapping=TextLayoutWrapping.Wrap,LineHeight=32,
                Template=MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingTextBoxResources.Create(), typeof(DrawingTextBox)),TextStyle=new MicroSugar.Mxui.Typography.FontDescriptor("Arial",24)};
            scene.Children.Add(editor);scene.Arrange(new Rect(0,0,120,500));editor.Arrange(new Rect(0,0,120,500));scene.OnGotFocus(EventArgs.Empty);
            using var session=new WinFormsDrawingSession(graphics,new RenderSurfaceInfo(new Size(120,500),240,750,2,1.5,1),()=>{});
            editor.Selection=new MicroSugar.Mxui.Input.TextSelection(0,0);Paint();
            var carets=new List<Rect> {NormalizedCaret()};
            for(var step=0;step<value.Length*3;step++)
            {
                var old=editor.CaretPosition;scene.OnKeyDown(new MicroSugar.Mxui.KeyEventArgs(MicroSugar.Mxui.Input.Key.Right));Paint();
                if(old==editor.CaretPosition)break;
                var next=NormalizedCaret();var before=carets[^1];
                Assert.IsTrue(next.Y>before.Y||Math.Abs(next.Y-before.Y)<.001&&next.X>before.X,value);
                carets.Add(next);
            }
            Assert.AreEqual(value.Length,editor.CaretPosition.TextPosition,value);
            Assert.IsTrue(carets.Select(c=>c.Y).Distinct().Count()>2);
            for(var i=carets.Count-2;i>=0;i--)
            {
                scene.OnKeyDown(new MicroSugar.Mxui.KeyEventArgs(MicroSugar.Mxui.Input.Key.Left));Paint();
                Assert.AreEqual(carets[i].X,NormalizedCaret().X,.001,value);
                Assert.AreEqual(carets[i].Y,NormalizedCaret().Y,.001,value);
            }
            Assert.AreEqual(0,editor.CaretPosition.TextPosition);
            for(var i=0;i<carets.Count-1;i++)scene.OnKeyDown(new MicroSugar.Mxui.KeyEventArgs(MicroSugar.Mxui.Input.Key.Right,MicroSugar.Mxui.Input.ModifierKeys.Shift));
            Paint();Assert.AreEqual(value.Length,editor.Selection.Length);
            // Reveal may move the viewport by a pixel at its right edge. Compare
            // document coordinates, while still exercising actual editor scrolling.
            Rect NormalizedCaret()
            {
                Assert.IsTrue(editor.TryGetSemanticTextGeometry(out var geometry));
                Assert.IsTrue(geometry.TryGetCaretBounds(0,out var origin));
                return editor.CaretBounds!.Value.Offset(-origin.X,-origin.Y);
            }
            void Paint()=>PaintElement(editor);
            void PaintElement(IDrawingElement element) {element.Draw(session.Context);if(element is IDrawingContainer container)foreach(var child in container.Children)PaintElement(child);}
        }
    });

    [TestMethod]
    public void NativeSoftwareEditorCrossesNeutralAndNestedBidiEdgesWithoutStalling() => Sta(() =>
    {
        using var bitmap = new Bitmap(1350, 120);
        using var graphics = Graphics.FromImage(bitmap);
        foreach (var value in new[] { "A אב - גד Z", "A \u202eXX \u202dabc\u202c YY\u202c Z", "A \u2067אב - גד\u2069 Z" })
        {
            using var scene = new DrawingScene();
            using var editor = new DrawingTextBox { Text = value, Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingTextBoxResources.Create(), typeof(DrawingTextBox)),
                TextStyle = new MicroSugar.Mxui.Typography.FontDescriptor("Arial", 24) };
            scene.Children.Add(editor); scene.Arrange(new Rect(0, 0, 900, 80)); editor.Arrange(new Rect(0, 0, 900, 80)); scene.OnGotFocus(EventArgs.Empty);
            using var session = new WinFormsDrawingSession(graphics,
                new RenderSurfaceInfo(new Size(900, 80), 1350, 120, 1.5, 1), () => { });
            editor.Selection = new MicroSugar.Mxui.Input.TextSelection(0, 0);
            Paint(); var xs = new List<double> { editor.CaretBounds!.Value.X };
            for (var i = 0; i <= value.Length * 2; i++)
            {
                var old = editor.CaretPosition;
                scene.OnKeyDown(new MicroSugar.Mxui.KeyEventArgs(MicroSugar.Mxui.Input.Key.Right)); Paint();
                if (old == editor.CaretPosition) break;
                Assert.IsTrue(editor.CaretBounds!.Value.X > xs[^1], value);
                xs.Add(editor.CaretBounds.Value.X);
            }
            Assert.AreEqual(value.Length, editor.CaretPosition.TextPosition, value);
            for (var i = xs.Count - 2; i >= 0; i--)
            {
                scene.OnKeyDown(new MicroSugar.Mxui.KeyEventArgs(MicroSugar.Mxui.Input.Key.Left)); Paint();
                Assert.AreEqual(xs[i], editor.CaretBounds!.Value.X, 0.001, value);
            }
            Assert.AreEqual(0, editor.CaretPosition.TextPosition);
            void Paint() => PaintElement(editor);
            void PaintElement(IDrawingElement element)
            {
                element.Draw(session.Context);
                if (element is IDrawingContainer container)
                    foreach (var child in container.Children) PaintElement(child);
            }
        }
    });

    [TestMethod]
    public void NativeSoftwareEditorUsesVisualRtlNavigationAtHighDpi() => Sta(() =>
    {
        using var bitmap = new Bitmap(750, 90);
        using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene();
        using var editor = new DrawingTextBox { Text = "אבגד", Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingTextBoxResources.Create(), typeof(DrawingTextBox)),
            TextStyle = new MicroSugar.Mxui.Typography.FontDescriptor("Arial", 24) };
        scene.Children.Add(editor); scene.Arrange(new Rect(0, 0, 500, 60)); editor.Arrange(new Rect(0, 0, 500, 60)); scene.OnGotFocus(EventArgs.Empty);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(500, 60), 750, 90, 1.5, 1), () => { });
        editor.Selection = new MicroSugar.Mxui.Input.TextSelection(0, 0); Paint();
        var start = editor.CaretBounds!.Value.X;
        scene.OnKeyDown(new MicroSugar.Mxui.KeyEventArgs(MicroSugar.Mxui.Input.Key.Left, MicroSugar.Mxui.Input.ModifierKeys.Shift));
        scene.OnKeyDown(new MicroSugar.Mxui.KeyEventArgs(MicroSugar.Mxui.Input.Key.Left, MicroSugar.Mxui.Input.ModifierKeys.Shift)); Paint();
        Assert.AreEqual(new MicroSugar.Mxui.Input.TextSelection(0, 2), editor.Selection);
        Assert.IsTrue(editor.CaretBounds!.Value.X < start);
        scene.OnKeyDown(new MicroSugar.Mxui.KeyEventArgs(MicroSugar.Mxui.Input.Key.Right));
        Assert.AreEqual(0, editor.CaretPosition.TextPosition);
        scene.OnKeyDown(new MicroSugar.Mxui.KeyEventArgs(MicroSugar.Mxui.Input.Key.Left));
        scene.OnTextInput(new MicroSugar.Mxui.Input.TextInputEventArgs("X"));
        Assert.AreEqual("אXבגד", editor.Text); Paint();
        void Paint() => PaintElement(editor);
        void PaintElement(IDrawingElement element)
        {
            element.Draw(session.Context);
            if (element is IDrawingContainer container)
                foreach (var child in container.Children) PaintElement(child);
        }
    });

    [TestMethod]
    public void DrawingTextBoxPaintsCommittedTextWithNativeRenderer() => Sta(() =>
    {
        using var bitmap = new Bitmap(750, 60);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.White);
        using var editor = new DrawingTextBox { Text = "a", Foreground = MicroSugar.Mxui.Media.Brushes.Black,
            Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingTextBoxResources.Create(), typeof(DrawingTextBox)) };
        editor.Arrange(new Rect(0, 0, 500, 40));
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(500, 40), 750, 60, 1.5, 1), () => { });
        editor.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter").Draw(session.Context);
        Assert.IsTrue(Enumerable.Range(0, 60).Any(y => Enumerable.Range(0, 60).Any(x =>
            bitmap.GetPixel(x, y).ToArgb() != System.Drawing.Color.White.ToArgb())));
    });

    [TestMethod]
    public void QueuedImeStartAndSentEndReleaseCompositionWithoutDuplicatingText() => Sta(() =>
    {
        using var host = new WinFormsRenderSurfaceHost();
        var feature = host.GetFeature<IRenderSurfaceTextInputFeature>()!;
        var composition = (MicroSugar.Mxui.Input.IKeyboardCompositionSource)feature;
        var control = (Control)host.PlatformView.View!;
        var committed = new List<string>();
        var states = new List<bool>();
        using var binding = feature.BindTextInput(e => { committed.Add(e.Text); e.Handled = true; },
            _ => states.Add(composition.IsComposing));

        // A queued start passes the message filter, then the same HWND's WndProc.
        var start = Message.Create(control.Handle, 0x010D, IntPtr.Zero, IntPtr.Zero);
        Assert.IsFalse(System.Windows.Forms.Application.FilterMessage(ref start));
        SendMessageW(control.Handle, start.Msg, start.WParam, start.LParam);
        Assert.IsTrue(composition.IsComposing);
        SendMessageW(control.Handle, 0x0102, (IntPtr)'好', IntPtr.Zero);
        // A synchronous end goes directly to WndProc after the candidate is committed.
        SendMessageW(control.Handle, 0x010E, IntPtr.Zero, IntPtr.Zero);
        Assert.IsFalse(composition.IsComposing);
        CollectionAssert.AreEqual(new[] { true, false }, states);
        CollectionAssert.AreEqual(new[] { "好" }, committed);

        SendMessageW(control.Handle, 0x010D, IntPtr.Zero, IntPtr.Zero);
        Assert.IsTrue(composition.IsComposing);
        SendMessageW(control.Handle, 0x010E, IntPtr.Zero, IntPtr.Zero);
        CollectionAssert.AreEqual(new[] { true, false, true, false }, states);
        CollectionAssert.AreEqual(new[] { "好" }, committed);
    });

    [TestMethod]
    public void SurfaceTextFeatureCommitsCharactersWithoutChangingImeMode() => Sta(() =>
    {
        using var host = new WinFormsRenderSurfaceHost();
        var feature = host.GetFeature<IRenderSurfaceTextInputFeature>();
        Assert.IsNotNull(feature);
        var control = (Control)host.PlatformView.View!;
        var oldMode = control.ImeMode;
        var committed = new List<string>();
        using (feature.BindTextInput(e => { committed.Add(e.Text); e.Handled = true; }, _ => { }))
        {
            Assert.AreEqual(oldMode, control.ImeMode);
            SendMessageW(control.Handle, 0x0102, new IntPtr('中'), IntPtr.Zero); // WM_CHAR through real WndProc
            var keyPress = typeof(Control).GetMethod("OnKeyPress", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var args = new KeyPressEventArgs('文');
            keyPress.Invoke(control, new object[] { args });
            Assert.IsTrue(args.Handled);
            var high = new KeyPressEventArgs('\ud83d');
            var low = new KeyPressEventArgs('\ude00');
            keyPress.Invoke(control, new object[] { high });
            keyPress.Invoke(control, new object[] { low });
        }
        CollectionAssert.AreEqual(new[] { "中", "文", "😀" }, committed);
        Assert.AreEqual(oldMode, control.ImeMode);
    });

    [TestMethod]
    public void DirectMountRoutesCommittedTextToFocusedDrawingEditor() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel();
        using var scene = new DrawingScene();
        using var editor = new DrawingTextBox();
        scene.Children.Add(editor);
        using var mount = new WinFormsDrawingSceneMount(container, scene, new Rect(0, 0, 220, 32));
        scene.OnGotFocus(EventArgs.Empty);
        var surface = container.Controls[0];
        var keyPress = typeof(Control).GetMethod("OnKeyPress", BindingFlags.Instance | BindingFlags.NonPublic)!;
        keyPress.Invoke(surface, new object[] { new KeyPressEventArgs('文') });
        Assert.AreEqual("文", editor.Text);
        scene.OnLostFocus(EventArgs.Empty);
        keyPress.Invoke(surface, new object[] { new KeyPressEventArgs('X') });
        Assert.AreEqual("文", editor.Text);
    });

    [TestMethod]
    public void TextBindingPreservesNativeImeContextAndChangesMadeDuringTheLease() => Sta(() =>
    {
        using var host = new WinFormsRenderSurfaceHost();
        var feature = host.GetFeature<IRenderSurfaceTextInputFeature>()!;
        var control = (Control)host.PlatformView.View!;
        var before = ReadIme(control.Handle);
        using (feature.BindTextInput(_ => { }, _ => { }))
            Assert.AreEqual(before, ReadIme(control.Handle), "Binding must not change native conversion, sentence or open state.");
        Assert.AreEqual(before, ReadIme(control.Handle));
        // Respect an explicit host restriction; disposal must not restore a stale
        // policy over a later owner/user change. No global conversion bits are set.
        control.ImeMode = ImeMode.Disable;
        using (feature.BindTextInput(_ => { }, _ => { }))
        {
            Assert.AreEqual(ImeMode.Disable, control.ImeMode);
            control.ImeMode = ImeMode.NoControl;
        }
        Assert.AreEqual(ImeMode.NoControl, control.ImeMode);
    });

    private static (bool Available, uint Conversion, uint Sentence, bool Open) ReadIme(IntPtr window)
    {
        var context = ImmGetContext(window);
        if (context == IntPtr.Zero) return default;
        try
        {
            var available = ImmGetConversionStatus(context, out var conversion, out var sentence);
            return (available, conversion, sentence, ImmGetOpenStatus(context));
        }
        finally { ImmReleaseContext(window, context); }
    }
    [DllImport("imm32.dll")] private static extern IntPtr ImmGetContext(IntPtr window);
    [DllImport("imm32.dll")] private static extern bool ImmReleaseContext(IntPtr window, IntPtr context);
    [DllImport("imm32.dll")] private static extern bool ImmGetConversionStatus(IntPtr context, out uint conversion, out uint sentence);
    [DllImport("imm32.dll")] private static extern bool ImmGetOpenStatus(IntPtr context);

    private static void Sta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}
