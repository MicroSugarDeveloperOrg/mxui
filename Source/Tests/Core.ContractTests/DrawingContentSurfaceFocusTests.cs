using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingButtonContractTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SoftKeyboardWindowBackPassesThroughPersistentInlineNavigationFocus(bool grouped)
    {
        var host = new Host { Available = true, VisibleOverride = true };
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider(); provider.RegisterDrawingContentViews(() => host); return provider;
        });
        using var window = new Window(); using var scene = new DrawingScene(null);
        using var styles = AntDesignStyles.Attach(scene);
        var navigation = new DrawingMenu { Mode = DrawingMenuMode.Inline, IsNavigationEnabled = true };
        var page = new DrawingMenuItem { Header = "Soft keyboard", Key = "keyboard" };
        if (grouped)
        {
            var group = new DrawingMenuItem { Header = "Input", IsGroupHeader = true }; group.Items.Add(page); navigation.Items.Add(group);
        }
        else navigation.Items.Add(page);
        var keyboard = new DrawingSoftKeyboard(); var form = new DrawingStack();
        form.Children.Add(navigation); form.Children.Add(keyboard); scene.Content = form;
        using var view = new DrawingContentView(scene, _ => new SurfaceFocusRenderer()); window.Content = view;
        view.Arrange(new Rect(0, 0, 1000, 700)); scene.UpdateLayout(); view.OnGotFocus(EventArgs.Empty); page.Focus();
        Assert.AreSame(view, window.FocusedView); Assert.AreSame(page, scene.FocusedElement); Assert.IsTrue(keyboard.IsOpen);
        Assert.IsFalse(page.IsSubMenuOpen); Assert.IsNull(navigation.PreviousFocus);
        bool Back()
        {
            var down = new KeyEventArgs(Key.Escape);
            try { window.OnKeyDown(down); }
            finally { window.OnKeyUp(new(Key.Escape)); }
            return down.Handled;
        }
        Assert.IsTrue(Back()); Assert.IsFalse(keyboard.IsOpen, "Persistent sidebar focus must not consume dismissal of the visible keyboard.");
        Assert.AreSame(view, window.FocusedView); Assert.AreSame(page, scene.FocusedElement);
        Assert.IsFalse(Back(), "A navigation leaf has no remaining transient menu to cancel.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SoftKeyboardTransientSurfaceLossKeepsFocusUntilNativeLossOrHide(bool hide)
    {
        var host = new Host { Available = true, VisibleOverride = true };
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider(); provider.RegisterDrawingContentViews(() => host); return provider;
        });
        using var scene = new DrawingScene(null);
        var editor = new DrawingTextBox { Theme = null, Height = 44, UseSystemSoftKeyboard = false };
        var keyboard = new DrawingSoftKeyboard
        {
            Target = editor, Mode = SoftKeyboardMode.Pinyin, InputMethod = new SurfaceFocusMethod(), Theme = null,
            Template = new DrawingControlTemplate(_ => new DrawingSoftKeyboardViewportPresenter
            { PresentationMode = SoftKeyboardPresentationMode.ViewportBottom, Child = new DrawingSoftKeyboardPresenter() },
                context => context.RegisterName("PART_KeyboardPresenter", context.Root))
        };
        var form = new DrawingStack(); form.Children.Add(editor); form.Children.Add(keyboard); scene.Content = form;
        using var view = new DrawingContentView(scene, _ => new SurfaceFocusRenderer());
        view.Arrange(new Rect(0, 0, 390, 780)); scene.UpdateLayout(); view.OnGotFocus(EventArgs.Empty); editor.Focus();
        foreach (var text in new[] { "n", "i" }) keyboard.PressKeyCommand.Execute(new SoftKeyboardKey(text));
        var token = editor.EditingState!.EditorToken; var candidates = keyboard.Candidates;
        var popup = scene.Children.OfType<IDrawingContainer>().SelectMany(child => child.Children)
            .OfType<IDrawingViewportPopupPresentation>().Single();
        Assert.AreEqual("ni", keyboard.Preedit); Assert.IsTrue(popup.IsOpen);
        host.Available = false; host.NotifyStateChanged();
        Assert.IsTrue(view.IsFocused); Assert.IsTrue(scene.IsFocused); Assert.AreSame(editor, scene.FocusedElement);
        Assert.IsTrue(popup.IsOpen); Assert.AreEqual("ni", keyboard.Preedit); Assert.AreSame(token, editor.EditingState!.EditorToken);
        host.Available = true; host.NotifyStateChanged();
        Assert.IsTrue(popup.IsOpen); Assert.AreSame(candidates, keyboard.Candidates);
        Assert.AreSame(editor, scene.FocusedElement); Assert.AreSame(token, editor.EditingState!.EditorToken);
        if (hide) { host.VisibleOverride = false; host.NotifyStateChanged(); }
        else view.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(scene.IsFocused); Assert.IsNull(scene.FocusedElement); Assert.IsFalse(popup.IsOpen);
    }

    private sealed class SurfaceFocusMethod : ISoftKeyboardInputMethod
    {
        public Task<SoftKeyboardCandidatePage> GetCandidatesAsync(string text, int page, int count, CancellationToken token)
            => Task.FromResult(new SoftKeyboardCandidatePage(new[] { new SoftKeyboardCandidate("你", text.Length) }, false));
    }
    // This fixture isolates shared input lifecycle; the viewport test separately
    // exercises real renderer preparation and raster sessions through rotation.
    private sealed class SurfaceFocusRenderer : IRenderSurfaceRenderer
    {
        public void Attach(IRenderSurface surface) { }
        public void Resize(RenderSurfaceInfo info) { }
        public void Render(RenderFrame frame) { }
        public void Detach() { }
    }
}
