using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

internal static class LineNavigation
{
    internal static KeyEventArgs Start(bool extend = false) =>
        KeyFor(extend ? EditingCommands.SelectToLineStart : EditingCommands.MoveToLineStart);

    internal static KeyEventArgs End(bool extend = false) =>
        KeyFor(extend ? EditingCommands.SelectToLineEnd : EditingCommands.MoveToLineEnd);

    private static KeyEventArgs KeyFor(RoutedCommand command)
    {
        var gesture = TextEditingGestures.For().Single(binding => binding.Command == command && binding.Gesture.Key is Key.Home or Key.End).Gesture;
        return new KeyEventArgs(gesture.Key, gesture.Modifiers);
    }
}

[TestClass]
public class DrawingTextBoxPendingInputTests
{
    // Keep the intended movement distinct from the physical keys (e.g. Cmd+Left vs Left).
    public enum Move { LineStart, LineEnd, Up, Down, PageUp, PageDown, Left, Right, Click }

    [TestMethod]
    [DataRow(Move.LineStart)]
    [DataRow(Move.LineEnd)]
    [DataRow(Move.Up)]
    [DataRow(Move.Down)]
    [DataRow(Move.PageUp)]
    [DataRow(Move.PageDown)]
    [DataRow(Move.Left)]
    [DataRow(Move.LineEnd, true)]
    [DataRow(Move.Click)]
    public void InputObservesPendingMove(Move key, bool shift = false)
    {
        Compare(0, key, shift, 55, 8, 7);
    }

    [TestMethod]
    public void ProgrammaticReplacementRetainsResolvedCaretBeforeFirstPaint()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Wrapping = TextLayoutWrapping.Wrap, Text = "abc\r\ndef" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 160, 60));
        scene.OnGotFocus(EventArgs.Empty);
        scene.OnKeyDown(LineNavigation.End());
        box.Text = "abcdef";
        Assert.AreEqual(3, box.CaretIndex);
    }

    [TestMethod]
    [DataRow(Move.LineStart, false, "Xabc\ndef")]
    [DataRow(Move.LineEnd, false, "abcX\ndef")]
    [DataRow(Move.LineStart, true, "Xbc\ndef")]
    [DataRow(Move.LineEnd, true, "aX\ndef")]
    public void LineGestureBeforeFirstPaintEditsAtResolvedPosition(Move move, bool extend, string expected)
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Wrapping = TextLayoutWrapping.Wrap, Text = "abc\ndef" };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 160, 60));
        scene.OnGotFocus(EventArgs.Empty);
        box.CaretIndex = 1;
        scene.OnKeyDown(move == Move.LineStart ? LineNavigation.Start(extend) : LineNavigation.End(extend));
        scene.OnTextInput(new TextInputEventArgs("X"));
        Assert.AreEqual(expected, box.Text);
    }

    [TestMethod]
    public void RandomBurstsMatchPaintingBetweenEvents()
    {
        var random = new Random(354);
        Move[] keys = [Move.LineStart, Move.LineEnd, Move.Up, Move.Down, Move.PageUp, Move.PageDown, Move.Left, Move.Right, Move.Click];
        for (var i = 0; i < 360; i++)
            Compare(i % 6, keys[random.Next(keys.Length)], random.Next(2) == 0,
                random.Next(6, 109), random.Next(5, 55), random.Next(10));
    }

    private static void Compare(int mode, Move key, bool shift, int x, int y, int start)
    {
        var backend = TestSnapshots.Create();
        TestSnapshots.Capture(120, 60, context =>
        {
            Assert.AreEqual(Run(true), Run(false), $"{mode}, {key}, shift={shift}, ({x},{y}), start={start}");

            (string, int, TextSelection, int) Run(bool paint)
            {
                using var scene = new DrawingScene();
                scene.SetDetachedTextBackend(backend);
                using var box = new DrawingTextBox { Wrapping = TextLayoutWrapping.Wrap, LineHeight = 20,
                    Text = mode switch { 1 => "שלום עולם אבגדהוזחט abc", 5 => "1234567890", _ => "first\nsecond\nthird long enough to wrap" },
                    IsPassword = mode == 2, IsReadOnly = mode == 3, MaxLength = mode == 4 ? 12 : 0 };
                if (mode == 5) box.Mask = "(000) 000-0000";
                scene.Children.Add(box);
                var rect = new Rect(0, 0, 120, 60);
                scene.Arrange(rect); box.Arrange(rect); scene.OnGotFocus(EventArgs.Empty);
                box.Selection = new TextSelection(start, 0);
                box.DrawTemplateContent(context);
                if (key == Move.Click)
                {
                    scene.OnPointerPressed(Pointer(PointerPhase.Pressed));
                    if (paint) box.DrawTemplateContent(context);
                    scene.OnPointerReleased(Pointer(PointerPhase.Released));
                }
                else
                {
                    if (key == Move.Left)
                    {
                        scene.OnTextInput(new TextInputEventArgs("3"));
                        if (paint) box.DrawTemplateContent(context);
                    }
                    scene.OnKeyDown(key switch
                    {
                        Move.LineStart => LineNavigation.Start(shift),
                        Move.LineEnd => LineNavigation.End(shift),
                        Move.Up => Stroke(Key.Up),
                        Move.Down => Stroke(Key.Down),
                        Move.PageUp => Stroke(Key.PageUp),
                        Move.PageDown => Stroke(Key.PageDown),
                        Move.Left => Stroke(Key.Left),
                        Move.Right => Stroke(Key.Right),
                        _ => throw new ArgumentOutOfRangeException(nameof(key))
                    });

                    KeyEventArgs Stroke(Key physicalKey) => new(physicalKey, shift ? ModifierKeys.Shift : ModifierKeys.None);
                }
                if (paint) box.DrawTemplateContent(context);
                scene.OnTextInput(new TextInputEventArgs("7"));
                var text = box.Text;
                if (box.IsReadOnly) box.DrawTemplateContent(context);
                var caret = box.CaretIndex;
                var selection = box.Selection;
                var undo = 0;
                while (box.Undo()) undo++;
                return (text, caret, selection, undo);
                PointerEventArgs Pointer(PointerPhase phase) => new(phase, PointerDeviceType.Mouse)
                    { X = x, Y = y, Button = MouseButton.Left, PointerId = 1 };
            }
        });
    }
}
