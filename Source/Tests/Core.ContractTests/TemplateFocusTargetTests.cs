using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard TemplatedControl.IsTemplateFocusTarget.</summary>
[TestClass]
public sealed class TemplateFocusTargetTests
{
    private sealed class Field : DrawingTemplatedControl
    {
        public Field(bool mark) => Template = new DrawingControlTemplate(_ =>
        {
            var stack = new DrawingStack();
            stack.Children.Add(new DrawingButton { Width = 20, Height = 20 }); // focusable, not the target
            var editor = new DrawingTextBox { Width = 120 };
            if (mark) SetIsTemplateFocusTarget(editor, true);
            stack.Children.Add(editor);
            return stack;
        });
        public DrawingTextBox Editor => SelectEditor(TemplateRoot!)!;
        private static DrawingTextBox? SelectEditor(IDrawingElement root)
            => root is DrawingTextBox box ? box : (root as IDrawingContainer)?.Children.Select(SelectEditor).FirstOrDefault(found => found is not null);
    }

    private static (DrawingScene Scene, Field Field, DrawingButton Before) Mount(bool mark)
    {
        var scene = new DrawingScene();
        var stack = new DrawingStack();
        var before = new DrawingButton { Width = 40, Height = 20 };
        var field = new Field(mark) { Focusable = true };
        stack.Children.Add(before); stack.Children.Add(field); scene.Content = stack;
        scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        return (scene, field, before);
    }

    [TestMethod]
    public void FocusingTheControlMovesFocusToTheMarkedPart()
    {
        var (scene, field, before) = Mount(mark: true);
        using (scene)
        {
            before.Focus();
            field.Focus();
            Assert.AreSame(field.Editor, scene.FocusedElement);
            Assert.IsTrue(DrawingFocus.IsFocusWithin(field));
        }
    }

    [TestMethod]
    public void WithoutAMarkTheControlKeepsFocus()
    {
        var (scene, field, before) = Mount(mark: false);
        using (scene) { before.Focus(); field.Focus(); Assert.AreSame(field, scene.FocusedElement); }
    }

    [TestMethod]
    public void AnUnusablePartIsSkipped()
    {
        var (scene, field, before) = Mount(mark: true);
        using (scene)
        {
            field.Editor.IsEnabled = false;
            before.Focus(); field.Focus();
            Assert.AreSame(field, scene.FocusedElement);
        }
    }

    [TestMethod]
    public void MarksOnPresentedUserContentAreNotTemplateParts()
    {
        using var scene = new DrawingScene();
        var user = new DrawingTextBox { Width = 100 };
        DrawingTemplatedControl.SetIsTemplateFocusTarget(user, true);
        var host = new DrawingContentControl { Focusable = true, Content = user,
            Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root)) };
        scene.Content = host; scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        host.Focus();
        Assert.AreSame(user, ((DrawingContentPresenter)host.TemplateRoot!).PresentedContent);
        Assert.AreSame(host, scene.FocusedElement, "Only the template's own parts can be focus targets.");
    }

    [TestMethod]
    public void FocusComingFromInsideIsNotSentBack()
    {
        var (scene, field, _) = Mount(mark: true);
        using (scene)
        {
            field.Editor.Focus();
            field.Focus(); // e.g. Shift+Tab from the part onto its control
            Assert.AreSame(field, scene.FocusedElement, "No trap: the control may hold focus when it is reached from its part.");
        }
    }
}
