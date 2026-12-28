using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class EventBindingContractTests
{
    private IMxuiApplication? _previousApplication;
    [TestInitialize] public void UseStandaloneBindingContext() { _previousApplication = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void RestoreApplicationContext() => MxuiApplication.SharedApplication = _previousApplication!;
    private sealed class Model
    {
        public string Text = "initial";
        public event EventHandler? Changed;
        public int Writes;
        public void Write(string text) { Writes++; Text = text.ToUpperInvariant(); Publish(); }
        public void Publish() => Changed?.Invoke(this, EventArgs.Empty);
    }
    private static DrawingTextBox Editor(Model source)
    {
        var editor = new DrawingTextBox();
        editor[!DrawingTextBox.TextProperty] = TypedBinding.FromEvent(source, static model => model.Text, nameof(Model.Text),
            static (model, handler) => model.Changed += handler, static (model, handler) => model.Changed -= handler,
            static (model, value) => model.Write(value));
        return editor;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Abandon(Model source) => new(Editor(source));
    [TestMethod]
    public void EventBindingKeepsDraftsSynchronizesOtherTargetsAndDoesNotOwnViews()
    {
        var model = new Model(); var one = Editor(model); var two = Editor(model);
        Assert.AreEqual("initial", one.Text); one.Text = "draft";
        Assert.AreEqual("draft", one.Text); Assert.AreEqual("DRAFT", model.Text); Assert.AreEqual("DRAFT", two.Text); Assert.AreEqual(1, model.Writes);
        model.Text = "external"; model.Publish(); Assert.AreEqual("external", one.Text); Assert.AreEqual("external", two.Text); Assert.AreEqual(1, model.Writes);
        var retired = Abandon(model);
        for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(retired.IsAlive); model.Publish();
        two.ClearBinding(DrawingTextBox.TextProperty); var unbound = two.Text; model.Text = "next"; model.Publish();
        Assert.AreEqual("next", one.Text); Assert.AreEqual(unbound, two.Text);
        GC.KeepAlive(model); GC.KeepAlive(one); GC.KeepAlive(two);
    }
}
