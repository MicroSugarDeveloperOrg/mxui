using System.Globalization;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class TextVisualNavigationTests
{
    [TestMethod]
    public void NestedParagraphStateEntersAdjacentSoftLineAtItsVisualEdge()
    {
        foreach(var value in new[] {"A \u202eXY ZW \u202dabc def\u202c QR MN\u202c B", "A \u2067אב גד \u2066abc def\u2069 זח טי\u2069 B"})
        {
            TestSnapshots.Capture(120,600, drawingContext =>
            {
                var context=(IMultilineTextGeometryContext)drawingContext;
                using var layout=context.CreateTextLayout(new(value,new FontDescriptor("Arial",24),constraint:new Size(95,600),wrapping:TextLayoutWrapping.Wrap));
                var navigation=new TextVisualNavigation(context,layout);var position=new TextCaretPosition(0);
                var carets=new List<Rect> {context.GetCaretBounds(layout,position)};
                for(var step=0;step<value.Length*3;step++)
                {
                    var next=navigation.Move(position,true);if(next==position)break;
                    var rect=context.GetCaretBounds(layout,next);var before=carets[^1];
                    Assert.IsTrue(rect.Y>before.Y||Math.Abs(rect.Y-before.Y)<.001&&rect.X>before.X,value);
                    carets.Add(rect);position=next;
                }
                Assert.AreEqual(value.Length,position.TextPosition,value);
                Assert.IsTrue(carets.Select(c=>c.Y).Distinct().Count()>2);
                for(var i=carets.Count-2;i>=0;i--)
                {
                    position=navigation.Move(position,false);var rect=context.GetCaretBounds(layout,position);
                    Assert.AreEqual(carets[i].X,rect.X,.001,value);Assert.AreEqual(carets[i].Y,rect.Y,.001,value);
                }
                Assert.AreEqual(0,position.TextPosition);
            });
        }
    }

    [TestMethod]
    public void MixedRunsTraverseNativeEdgesMonotonicallyInBothDirections()
    {
        foreach (var value in new[] { "abc אבג 123 def", "שלום 123 (abc) עוד", "a e\u0301👩‍💻 אבג", "abc\u2067אבג 12\u2069 xyz" })
        {
            TestSnapshots.Capture(700, 80, drawingContext =>
            {
                var context = (IMultilineTextGeometryContext)drawingContext;
                using var layout = context.CreateTextLayout(new(value, new FontDescriptor("Arial", 24)));
                var navigation = new TextVisualNavigation(context, layout);
                var boundaries = StringInfo.ParseCombiningCharacters(value).Append(value.Length).ToHashSet();
                var position = context.HitTestText(layout, new Point(-1000, 10)).Position;
                var xs = new List<double> { Bounds(position).X };
                var decreasingIndex = false;
                for (var count = 0; count <= value.Length * 2; count++)
                {
                    var next = navigation.Move(position, true);
                    if (next == position) break;
                    Assert.IsTrue(boundaries.Contains(next.TextPosition));
                    Assert.IsTrue(Bounds(next).X > Bounds(position).X, value);
                    decreasingIndex |= next.TextPosition < position.TextPosition;
                    xs.Add(Bounds(next).X); position = next;
                }
                Assert.IsTrue(decreasingIndex, "RTL glyphs must be traversed in decreasing logical order.");
#if SNAPSHOT_GDI
                const double edge = 1; // GDI+ rounds the regions of characters to pixels.
#else
                const double edge = 0.01;
#endif
                Assert.AreEqual(layout.Metrics.Lines[0].Left + layout.Metrics.Lines[0].Width, xs[^1], edge);
                for (var index = xs.Count - 2; index >= 0; index--)
                {
                    position = navigation.Move(position, false);
                    Assert.AreEqual(xs[index], Bounds(position).X, 0.01, value);
                }
                Assert.AreEqual(position, navigation.Move(position, false));
                Rect Bounds(TextCaretPosition caret) => context.GetCaretBounds(layout, caret);
            });
        }
    }

    [TestMethod]
    public void BidiBoundaryArrivalRetainsTheTraversedGraphemesAffinity()
    {
        TestSnapshots.Capture(400, 80, drawingContext =>
        {
            var context = (IMultilineTextGeometryContext)drawingContext;
            using var layout = context.CreateTextLayout(new("abc אבג xyz", new FontDescriptor("Arial", 24)));
            var navigation = new TextVisualNavigation(context, layout);
            var before = new TextCaretPosition(3);
            var boundary = navigation.Move(before, true);
            Assert.AreEqual(new TextCaretPosition(4, TextCaretAffinity.Upstream), boundary);
            var inside = navigation.Move(boundary, true);
            Assert.AreEqual(6, inside.TextPosition);
            Assert.AreEqual(TextCaretAffinity.Downstream, inside.Affinity);
            var back = navigation.Move(inside, false);
            Assert.AreEqual(7, back.TextPosition);
            Assert.AreEqual(TextCaretAffinity.Upstream, back.Affinity);
            Assert.AreEqual(context.GetCaretBounds(layout, boundary).X, context.GetCaretBounds(layout, back).X, 0.01);
        });
    }

    [TestMethod]
    public void RtlShiftSelectionCollapseAndImmediateTypingFollowVisualMovement()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "אבגד", TextStyle = new FontDescriptor("Arial", 24) };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 300, 60)); box.Arrange(new Rect(0, 0, 300, 60)); scene.OnGotFocus(EventArgs.Empty);
        TestSnapshots.Capture(300, 60, drawingContext =>
        {
            box.Selection = new TextSelection(0, 0); Paint();
            var start = box.CaretBounds!.Value.X;
            Press(Key.Left, ModifierKeys.Shift); Press(Key.Left, ModifierKeys.Shift);
            Assert.AreEqual(new TextSelection(0, 2), box.Selection);
            Assert.AreEqual(2, box.CaretPosition.TextPosition);
            Paint(); Assert.IsTrue(box.CaretBounds!.Value.X < start);
            Press(Key.Right); Assert.AreEqual(new TextSelection(0, 0), box.Selection);
            Press(Key.Left, ModifierKeys.Shift); Press(Key.Left, ModifierKeys.Shift);
            Press(Key.Left); Assert.AreEqual(new TextSelection(2, 0), box.Selection);
            // No paint between consecutive arrows and text input: editing uses the
            // managed snapshot immediately, never a disposed drawing-frame context.
            Press(Key.Right); Assert.AreEqual(1, box.CaretPosition.TextPosition);
            scene.OnTextInput(new TextInputEventArgs("X"));
            Assert.AreEqual("אXבגד", box.Text); Paint();
            Press(Key.Back); Assert.AreEqual("אבגד", box.Text);
            void Paint() => box.DrawTemplateContent(drawingContext);
            void Press(Key key, ModifierKeys modifiers = ModifierKeys.None) => scene.OnKeyDown(new KeyEventArgs(key, modifiers));
        });
    }

    [TestMethod]
    public void RtlWrapAndCrLfPreserveLineSidesAndSkipSeparatorsWhole()
    {
        TestSnapshots.Capture(160, 400, drawingContext =>
        {
            var context = (IMultilineTextGeometryContext)drawingContext;
            using var layout = context.CreateTextLayout(new("אבגדהוזחטיכלמנסעפצקרשת\r\nabc", new FontDescriptor("Arial", 24),
                constraint: new Size(90, double.PositiveInfinity), wrapping: TextLayoutWrapping.Wrap));
            var navigation = new TextVisualNavigation(context, layout);
            var first = layout.Metrics.Lines[0];
            var end = new TextCaretPosition(first.TextStart + first.TextLength, TextCaretAffinity.Upstream);
            var next = navigation.Move(end, false);
            Assert.AreEqual(new TextCaretPosition(layout.Metrics.Lines[1].TextStart), next);
            Assert.AreEqual(end, navigation.Move(next, true));
            var crlf = layout.Request.Text.IndexOf('\r');
            var paragraphEnd = new TextCaretPosition(crlf, TextCaretAffinity.Upstream);
            var paragraphStart = navigation.Move(paragraphEnd, false);
            Assert.AreEqual(crlf + 2, paragraphStart.TextPosition);
            Assert.AreEqual(TextCaretAffinity.Downstream, paragraphStart.Affinity);
            Assert.AreEqual(paragraphEnd, navigation.Move(paragraphStart, false));
        });
    }

    [TestMethod]
    public void ReflowAndDirectionChangesInvalidateKeyboardSnapshot()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { AcceptsReturn = true, Wrapping = TextLayoutWrapping.Wrap,
            Text = "אבגדהוזחטיכלמנסעפצקרשת", TextStyle = new FontDescriptor("Arial", 24) };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 300, 300)); box.Arrange(new Rect(0, 0, 300, 300)); scene.OnGotFocus(EventArgs.Empty);
        TestSnapshots.Capture(300, 300, drawingContext =>
        {
            box.Selection = new TextSelection(0, 0); Paint();
            box.Arrange(new Rect(0, 0, 80, 300)); box.Direction = TextLayoutDirection.RightToLeft;
            scene.OnKeyDown(new KeyEventArgs(Key.Left)); Paint();
            Assert.AreEqual(1, box.CaretPosition.TextPosition);
            Assert.AreEqual(0, box.CaretBounds!.Value.Y);
            void Paint() => box.DrawTemplateContent(drawingContext);
        });
    }
}
