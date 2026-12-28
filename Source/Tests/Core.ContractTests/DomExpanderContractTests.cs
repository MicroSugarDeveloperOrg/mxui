using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomExpanderContractTests
{
    private sealed class Model : BindableObject
    {
        private bool _expanded = true;
        public bool Expanded { get => _expanded; set => SetProperty(ref _expanded, value); }
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingStack Root = new();
        internal readonly DrawingExpander Expander;
        internal readonly DrawingTextBox Editor = new() { Text = "Keep this draft", Height = 36 };
        internal readonly DrawingButton Outside = new() { Content = "Outside" };
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture(DrawingExpander? expander = null)
        {
            Expander = expander ?? new(); Expander.Header = "Details"; Expander.IsExpanded = true; Expander.Content = Editor;
            Root.Children.Add(Expander); Root.Children.Add(Outside); Scene.Content = Root;
            _styles = AntDesignStyles.Attach(Scene); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal IDrawingElement Header => Expander.TemplateNameScope!.Get<IDrawingElement>("PART_Header");
        internal DrawingContentPresenter Panel => Expander.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        internal void Layout() { Scene.Measure(700, 600); Scene.Arrange(new(0, 0, 700, 600)); Scene.UpdateLayout(); }
        internal void Key(Key key) { Scene.OnKeyDown(new(key)); Scene.OnKeyUp(new(key)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    [TestMethod, DataRow(ExpandDirection.Down), DataRow(ExpandDirection.Up), DataRow(ExpandDirection.Left), DataRow(ExpandDirection.Right)]
    public void NativeDisclosureUsesRegisteredPassiveHeaderAndSeparateInteractiveBody(ExpandDirection direction)
    {
        using var f = new Fixture(); f.Expander.ExpandDirection = direction; f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(f.Expander), "Never wrap the editor inside a native button.");
        Assert.AreSame(f.Expander, DomNativeControlPolicy.NativeExpanderHeaderOwner(f.Header));
        Assert.AreSame(f.Expander, DomNativeControlPolicy.NativeExpanderPanelOwner(f.Panel));
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor(f.Editor));
        Assert.AreEqual(1, f.Semantics.Snapshot().Count(n => n.Role == DrawingSemanticRole.Expander));
        f.Expander.IsExpanded = false; f.Layout(); Assert.IsNull(DomNativeControlPolicy.NativeExpanderPanelOwner(f.Panel));
        Assert.AreSame(f.Expander, DomNativeControlPolicy.NativeExpanderHeaderOwner(f.Header));
        f.Expander.IsEnabled = false; Assert.AreSame(f.Expander, DomNativeControlPolicy.NativeExpanderHeaderOwner(f.Header));
        Assert.IsFalse(f.Expander.IsSemanticEnabled);
    }
    [TestMethod]
    public void TwoWayKeyboardAndSemanticToggleRespectRepeatDisabledTriggerAndCommandGuards()
    {
        using var f = new Fixture(); var model = new Model(); var calls = 0; var allowed = true;
        f.Expander.ToggleCommand = new Command(() => calls++, () => allowed);
        f.Expander.SetBinding(DrawingExpander.IsExpandedProperty, new TypedBinding<Model, bool>(model,
            static m => m.Expanded, nameof(Model.Expanded), BindingMode.TwoWay, static (m, value) => m.Expanded = value));
        f.Expander.Focus(); f.Key(Key.Space); Assert.IsFalse(model.Expanded); Assert.AreEqual(1, calls);
        f.Scene.OnKeyDown(new(Key.Return)); f.Scene.OnKeyDown(new(Key.Return, isRepeat: true)); f.Scene.OnKeyUp(new(Key.Return));
        Assert.IsTrue(model.Expanded); Assert.AreEqual(2, calls);
        var id = f.Semantics.GetElementId(f.Expander); Assert.IsTrue(f.Semantics.Invoke(id)); Assert.IsFalse(model.Expanded);
        model.Expanded = true; Assert.IsTrue(f.Expander.IsExpanded); Assert.AreEqual(3, calls);
        allowed = false; Assert.IsFalse(f.Semantics.Invoke(id)); f.Key(Key.Space); Assert.IsTrue(model.Expanded); Assert.AreEqual(3, calls);
        allowed = true; f.Expander.IsEnabled = false; Assert.IsFalse(f.Semantics.Invoke(id));
        f.Expander.IsEnabled = true; f.Expander.Trigger = DisclosureTrigger.Disabled; Assert.IsFalse(f.Semantics.Invoke(id));
    }
    [TestMethod]
    public void CollapseReturnsContentFocusButPreservesExternalOrRedirectedFocusAndDraft()
    {
        using var f = new Fixture(); Assert.IsTrue(f.Editor.Focus());
        f.Expander.IsExpanded = false; f.Layout(); Assert.AreSame(f.Expander, f.Scene.FocusedElement);
        f.Expander.IsExpanded = true; f.Layout(); Assert.AreSame(f.Expander, f.Scene.FocusedElement, "Opening does not seize the editor.");
        f.Key(Key.Tab); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
        f.Editor.Text = "Edited"; f.Outside.Focus(); f.Expander.IsExpanded = false; f.Layout(); Assert.AreSame(f.Outside, f.Scene.FocusedElement);
        f.Expander.IsExpanded = true; f.Layout(); Assert.AreEqual("Edited", f.Editor.Text);
        f.Editor.Focus(); EventHandler redirect = (_, _) => f.Outside.Focus(); f.Editor.LostFocus += redirect;
        f.Expander.IsExpanded = false; f.Layout(); Assert.AreSame(f.Outside, f.Scene.FocusedElement);
        f.Editor.LostFocus -= redirect;
    }
    [TestMethod]
    public void CancelledCollapseKeepsContentFocusAndExpansion()
    {
        using var f = new Fixture(); f.Editor.Focus(); f.Expander.Collapsing += (_, e) => e.Cancel = true;
        f.Expander.IsExpanded = false; f.Layout(); Assert.IsTrue(f.Expander.IsExpanded); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
    }
    [TestMethod]
    public void InteractiveOrIconOnlyHeadersAndUnknownOwnersRetainDrawingAndTemplateRemovalRetiresParts()
    {
        using var f = new Fixture(); var header = f.Header; var panel = f.Panel;
        f.Expander.Trigger = DisclosureTrigger.Icon; Assert.IsNull(DomNativeControlPolicy.NativeExpanderHeaderOwner(header));
        f.Expander.Trigger = DisclosureTrigger.Header; f.Expander.Header = new DrawingButton { Content = "Independent" }; f.Layout();
        Assert.IsNull(DomNativeControlPolicy.NativeExpanderHeaderOwner(header)); Assert.IsNull(DomNativeControlPolicy.NativeExpanderPanelOwner(panel));
        f.Expander.Header = "Passive"; f.Layout(); Assert.AreSame(f.Expander, DomNativeControlPolicy.NativeExpanderHeaderOwner(header));
        f.Expander.Template = new DrawingControlTemplate(_ => new DrawingTextBlock { Text = "Other template" }); f.Layout();
        Assert.IsTrue(header.IsDisposed); Assert.IsNull(DomNativeControlPolicy.NativeExpanderHeaderOwner(header));
        Assert.IsNull(DomNativeControlPolicy.NativeExpanderPanelOwner(panel));
        using var custom = new CustomExpander(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(custom));
        var id = f.Semantics.GetElementId(f.Expander); f.Root.Children.Remove(f.Expander); Assert.IsFalse(f.Semantics.Invoke(id));
    }
    private sealed class CustomExpander : DrawingExpander { }
}
