using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingHostFocusRequestTests
{
    private sealed class SynchronousHost(DrawingScene scene)
    {
        internal void Attach()
        {
            scene.FocusRequested += (sender, _) =>
            {
                if (ReferenceEquals(sender, scene)) Focus();
            };
        }

        internal void Focus()
        {
            if (!scene.IsFocused) scene.OnGotFocus(EventArgs.Empty);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HostGainDuringInputSessionFocusEntryWaitsForTheEditor(bool invalidateEditor)
    {
        using var scene = new DrawingScene(null);
        using var first = new DrawingButton();
        using var editor = new DrawingTextBox();
        var trace = new FocusTransferTrace(scene, first, editor);
        using var owner = new InputSessionOwner(target =>
        {
            Assert.AreSame(editor, target);
            Assert.IsNull(scene.FocusedElement, "The input session runs before the target is installed.");
            trace.GainHostFocus();
            if (invalidateEditor) editor.Focusable = false;
        });
        scene.Children.Add(first);
        scene.Children.Add(owner);
        owner.Children.Add(editor);

        trace.RequestAndAssert(invalidateEditor);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HostGainDuringTheOldElementsLostFocusWaitsForTheEditor(bool invalidateEditor)
    {
        using var scene = new DrawingScene(null);
        using var first = new DrawingButton();
        using var editor = new DrawingTextBox();
        scene.Children.Add(first);
        scene.Children.Add(editor);
        Assert.IsTrue(scene.RestoreLogicalFocus(first));
        // Seed a focus receipt on the old leaf without focusing the fake host.
        // DrawingElement only raises its LostFocus event after a focus receipt.
        first.OnGotFocus(EventArgs.Empty);
        var trace = new FocusTransferTrace(scene, first, editor);
        void LoseOldFocus(object? sender, EventArgs args)
        {
            first.LostFocus -= LoseOldFocus;
            Assert.IsNull(scene.FocusedElement, "ClearFocus removes the old leaf before raising LostFocus.");
            trace.GainHostFocus();
            if (invalidateEditor) editor.Focusable = false;
        }
        first.LostFocus += LoseOldFocus;

        trace.RequestAndAssert(invalidateEditor);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HostGainDuringDeferredEditorTemplatePreparationWaitsForTheEditor(bool cancelRequest)
    {
        using var scene = new DrawingScene(null);
        using var first = new DrawingButton();
        using var editor = new DrawingTextBox { IsVisible = false };
        var trace = new FocusTransferTrace(scene, first, editor);
        editor.Template = new DrawingControlTemplate(_ =>
        {
            Assert.IsNull(scene.FocusedElement, "The deferred template is prepared before the focus target is installed.");
            trace.GainHostFocus();
            return new DrawingBorder();
        }) { DeferUntilVisible = true };
        scene.Children.Add(first);
        scene.Children.Add(editor);
        editor.IsVisible = true;
        var requestedFocus = false;
        editor.GettingFocus += (_, args) =>
        {
            requestedFocus = true;
            args.Cancel = cancelRequest;
        };
        Assert.IsNull(editor.TemplateRoot, "Focus must be what first prepares the template.");

        trace.RequestAndAssert(cancelRequest);
        Assert.IsNotNull(editor.TemplateRoot);
        Assert.IsTrue(requestedFocus, "Focus confirmation must follow deferred template preparation.");
    }

    private sealed class FocusTransferTrace
    {
        private readonly DrawingScene _scene;
        private readonly DrawingButton _first;
        private readonly DrawingTextBox _editor;
        private readonly SynchronousHost _host;
        private readonly List<string> _events = [];

        internal FocusTransferTrace(DrawingScene scene, DrawingButton first, DrawingTextBox editor)
        {
            _scene = scene;
            _first = first;
            _editor = editor;
            _host = new SynchronousHost(scene);
            _host.Attach();
            first.GotFocus += (_, _) => _events.Add("default focused");
            editor.GotFocus += (_, _) => _events.Add("editor focused");
        }

        internal void GainHostFocus()
        {
            Assert.IsFalse(_scene.IsFocused);
            _events.Add("host focus requested");
            _host.Focus();
            Assert.IsTrue(_scene.IsFocused);
            _events.Add("host focus returned");
        }

        internal void RequestAndAssert(bool rejected)
        {
            Assert.IsFalse(_scene.IsFocused);
            Assert.IsTrue(_editor.Focus());
            Assert.IsTrue(_scene.IsFocused);
            var expectedTarget = rejected ? "default focused" : "editor focused";
            var actualOrder = string.Join(" → ", _events);
            Assert.AreEqual($"host focus requested → host focus returned → {expectedTarget}", actualOrder,
                "Native focus must finish without focusing a default element inside the callback.");
            Assert.AreSame(rejected ? (IDrawingElement)_first : _editor, _scene.FocusedElement);
            Assert.AreEqual(rejected, _first.IsFocused);
            Assert.AreEqual(!rejected, _editor.IsFocused);
        }
    }

    private sealed class InputSessionOwner(Action<IDrawingElement> enterFocus) : DrawingPanel, IDrawingInputSessionSource, IDrawingInputSession
    {
        public IDrawingInputSession InputSession => this;
        public KeyGesture ActivationGesture => new(Key.F9);
        public void EnterFocus(IDrawingElement target) => enterFocus(target);
        public bool TryActivate(KeyEventArgs args) => false;
        public void Cancel() { }
    }

    [TestMethod]
    public void SynchronousHostFocusDoesNotReplaceThePendingEditor()
    {
        using var scene = new DrawingScene();
        var host = new SynchronousHost(scene);
        using var first = new DrawingButton();
        using var editor = new DrawingTextBox();
        scene.Children.Add(first);
        scene.Children.Add(editor);
        host.Attach();
        editor.GettingFocus += (_, _) => scene.Focus();

        Assert.IsTrue(editor.Focus());

        Assert.IsTrue(scene.IsFocused);
        Assert.AreSame(editor, scene.FocusedElement);
        Assert.IsTrue(editor.IsFocused);
        Assert.IsFalse(first.IsFocused);
    }

    [TestMethod]
    public void NewerReentrantFocusRequestWinsAfterSynchronousHostGain()
    {
        using var scene = new DrawingScene();
        var host = new SynchronousHost(scene);
        using var first = new DrawingButton();
        using var editor = new DrawingTextBox();
        using var next = new DrawingTextBox();
        scene.Children.Add(first);
        scene.Children.Add(editor);
        scene.Children.Add(next);
        bool hadDefaultFocus = false;
        first.GotFocus += (_, _) => hadDefaultFocus = true;
        host.Attach();
        editor.GettingFocus += (_, _) => { scene.Focus(); next.Focus(); };

        editor.Focus();

        Assert.AreSame(next, scene.FocusedElement);
        Assert.IsTrue(next.IsFocused);
        Assert.IsFalse(editor.IsFocused);
        Assert.IsFalse(hadDefaultFocus);
    }

    [TestMethod]
    public void CancellingThePendingRequestLetsTheHostRestoreDefaultFocus()
    {
        using var scene = new DrawingScene();
        var host = new SynchronousHost(scene);
        using var first = new DrawingButton();
        using var editor = new DrawingTextBox();
        scene.Children.Add(first);
        scene.Children.Add(editor);
        host.Attach();
        editor.GettingFocus += (_, args) => { scene.Focus(); args.Cancel = true; };

        editor.Focus();
        Assert.IsTrue(scene.IsFocused);
        Assert.AreSame(first, scene.FocusedElement);
        Assert.IsTrue(first.IsFocused);
        Assert.IsFalse(editor.IsFocused);
    }

    [TestMethod]
    public void CancellingThePendingRequestAfterHostLossDoesNotRestoreFocus()
    {
        using var scene = new DrawingScene();
        var host = new SynchronousHost(scene);
        using var first = new DrawingButton();
        using var editor = new DrawingTextBox();
        scene.Children.Add(first);
        scene.Children.Add(editor);
        host.Attach();
        bool hadDefaultFocus = false;
        first.GotFocus += (_, _) => hadDefaultFocus = true;
        editor.GettingFocus += (_, args) =>
        {
            scene.Focus();
            scene.OnLostFocus(EventArgs.Empty);
            args.Cancel = true;
        };

        editor.Focus();

        Assert.IsFalse(scene.IsFocused);
        Assert.IsNull(scene.FocusedElement);
        Assert.IsFalse(hadDefaultFocus);
        host.Focus();
        Assert.AreSame(first, scene.FocusedElement);
        Assert.IsTrue(first.IsFocused);
    }

    [TestMethod]
    public void HostGainAfterANewerRequestWasVetoedIgnoresTheSupersededRequest()
    {
        using var scene = new DrawingScene();
        var host = new SynchronousHost(scene);
        using var first = new DrawingButton();
        using var editor = new DrawingTextBox();
        using var vetoed = new DrawingTextBox();
        scene.Children.Add(first);
        scene.Children.Add(editor);
        scene.Children.Add(vetoed);
        host.Attach();
        vetoed.GettingFocus += (_, args) => args.Cancel = true;
        editor.GettingFocus += (_, _) => { vetoed.Focus(); scene.Focus(); };

        editor.Focus();

        Assert.AreSame(first, scene.FocusedElement);
        Assert.IsTrue(first.IsFocused);
        Assert.IsFalse(editor.IsFocused);
        Assert.IsFalse(vetoed.IsFocused);
    }

    [TestMethod]
    public void HostGainWithoutPendingRequestRestoresRememberedEditorAfterFocusWasCleared()
    {
        using var scene = new DrawingScene();
        var host = new SynchronousHost(scene);
        using var first = new DrawingButton();
        using var editor = new DrawingTextBox();
        scene.Children.Add(first);
        scene.Children.Add(editor);
        host.Focus();
        Assert.AreSame(first, scene.FocusedElement);
        editor.Focus();
        scene.OnLostFocus(EventArgs.Empty);
        Assert.IsNull(scene.FocusedElement);
        Assert.IsFalse(editor.IsFocused);

        host.Focus();

        Assert.AreSame(editor, scene.FocusedElement);
        Assert.IsTrue(editor.IsFocused);
    }
}
