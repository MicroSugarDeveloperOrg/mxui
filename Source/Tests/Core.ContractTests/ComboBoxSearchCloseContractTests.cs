using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ComboBoxSearchCloseContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private sealed class Mounted : IDisposable
    {
        internal readonly DrawingScene Scene = new() { AnimationsEnabled = false };
        internal readonly RenderSampleSelects Page = new();
        private readonly IDisposable _styles;
        internal DrawingComboBox Box => Page.Search;
        internal DrawingTextBox Editor => Box.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox");
        internal Mounted(bool selected = false)
        {
            _styles = AntDesignStyles.Attach(Scene); Scene.Content = Page;
            Scene.Measure(1280, 840); Scene.Arrange(new Rect(0, 0, 1280, 840)); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
            // Native drawing hosts synchronously query caret geometry on invalidation.
            Scene.Invalidated += (_, _) => { _ = Scene.CaretBounds; };
            if (selected) Box.SelectedIndex = 0;
            Editor.Focus(); Box.IsDropDownOpen = true; Editor.Text = "GZ";
        }
        public void Dispose() { Scene.Content = null; Page.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    [DataRow(Key.F4, ModifierKeys.None, false), DataRow(Key.F4, ModifierKeys.None, true)]
    [DataRow(Key.Escape, ModifierKeys.None, false), DataRow(Key.Escape, ModifierKeys.None, true)]
    [DataRow(Key.Down, ModifierKeys.Alt, false), DataRow(Key.Down, ModifierKeys.Alt, true)]
    public void ClosingFilteredMvvmSearchDoesNotReopenAndKeepsEditorFocus(Key key, ModifierKeys modifiers, bool selected)
    {
        using var m = new Mounted(selected); Assert.AreEqual("GZ", m.Page.Model.Query); Assert.IsTrue(m.Box.IsDropDownOpen);
        var popup = m.Box.LogicalChildren.OfType<DrawingPopup>().Single(); Assert.IsTrue(popup.IsOpen);
        var opened = 0; var closed = 0;
        m.Box.DropDownOpened += (_, _) => opened++;
        m.Box.DropDownClosed += (_, _) => closed++;
        var args = new KeyEventArgs(key, modifiers); m.Scene.OnKeyDown(args);
        m.Scene.UpdateLayout();
        TestContext.WriteLine($"Logical={m.Box.IsDropDownOpen}, actual={popup.IsOpen}, query={m.Page.Model.Query}, opened={opened}, closed={closed}");
        Assert.IsFalse(m.Box.IsDropDownOpen); Assert.IsFalse(popup.IsOpen); Assert.AreEqual("", m.Page.Model.Query);
        Assert.AreEqual(0, opened); Assert.AreEqual(1, closed); Assert.AreSame(m.Editor, m.Scene.FocusedElement);
        Assert.AreEqual(selected ? 0 : -1, m.Box.SelectedIndex);
        Assert.AreEqual(selected ? "北京 / BJ" : "", m.Editor.Text);
        Assert.IsTrue(args.Handled);
        m.Scene.OnKeyDown(new(Key.F4)); m.Scene.UpdateLayout();
        Assert.IsTrue(m.Box.IsDropDownOpen); Assert.IsTrue(popup.IsOpen);
        Assert.AreEqual("", m.Editor.Text); Assert.AreEqual("", m.Page.Model.Query);
        Assert.AreEqual(1, opened); Assert.AreEqual(1, closed);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void CloseCommandInsideStyleTransactionDoesNotReopenSearch(bool selected)
    {
        using var m = new Mounted(selected);
        var opened = 0; var closed = 0;
        m.Box.DropDownOpened += (_, _) => opened++; m.Box.DropDownClosed += (_, _) => closed++;
        using (DrawingStyles.BeginUpdate()) m.Box.CloseCommand.Execute(null);
        m.Scene.UpdateLayout();
        Assert.IsFalse(m.Box.IsDropDownOpen); Assert.IsFalse(m.Box.DropDownPopup.IsOpen);
        Assert.AreEqual("", m.Page.Model.Query); Assert.AreEqual(selected ? "北京 / BJ" : "", m.Editor.Text);
        Assert.AreEqual(0, opened); Assert.AreEqual(1, closed); Assert.IsFalse(m.Box.CloseCommand.CanExecute(null));
        Assert.AreSame(m.Editor, m.Scene.FocusedElement);
    }

    [TestMethod, TestCategory("Performance")]
    public void RepeatedMvvmQueryAndCloseRetainTemplateFocusAndBoundedWork()
    {
        using var m = new Mounted(true); var root = m.Box.TemplateRoot;
        void Cycle()
        {
            m.Box.IsDropDownOpen = true; m.Editor.Text = "GZ";
            Assert.AreEqual("GZ", m.Page.Model.Query);
            m.Scene.OnKeyDown(new(Key.F4)); m.Scene.UpdateLayout();
            Assert.IsFalse(m.Box.IsDropDownOpen); Assert.IsFalse(m.Box.DropDownPopup.IsOpen);
            Assert.AreEqual("", m.Page.Model.Query); Assert.AreEqual("北京 / BJ", m.Editor.Text);
        }
        for (var i = 0; i < 10; i++) Cycle();
        var opened = 0; var closed = 0;
        m.Box.DropDownOpened += (_, _) => opened++; m.Box.DropDownClosed += (_, _) => closed++;
        var before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++) Cycle();
        watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.WriteLine($"1280x840 DIP full Select page, 10 warmups, 50 GZ/F4 cycles: {watch.Elapsed.TotalMilliseconds:F2} ms, {bytes} B.");
        Assert.AreEqual(50, opened); Assert.AreEqual(50, closed);
        Assert.AreSame(root, m.Box.TemplateRoot); Assert.AreSame(m.Editor, m.Scene.FocusedElement); Assert.AreEqual(0, m.Box.SelectedIndex);
        Assert.IsTrue(watch.Elapsed.TotalSeconds < 10, "50 cycles must stay below the 10 second CPU budget.");
        Assert.IsTrue(bytes < 128L * 1024 * 1024, "50 cycles must stay below the 128 MiB allocation budget.");
    }

    [TestMethod]
    [DataRow(Key.F4, ModifierKeys.None, false), DataRow(Key.F4, ModifierKeys.None, true)]
    [DataRow(Key.Escape, ModifierKeys.None, false), DataRow(Key.Escape, ModifierKeys.None, true)]
    [DataRow(Key.Down, ModifierKeys.Alt, false), DataRow(Key.Down, ModifierKeys.Alt, true)]
    public void ReopenBeforeExitCompletesIgnoresTheOldCloseCompletion(Key key, ModifierKeys modifiers, bool selected)
    {
        using var m = new Mounted(selected); var popup = m.Box.DropDownPopup;
        var leases = new List<IDisposable>(); var opened = 0; var closed = 0;
        popup.Closing += (_, e) => leases.Add(e.GetDeferral());
        m.Box.DropDownOpened += (_, _) => opened++; m.Box.DropDownClosed += (_, _) => closed++;
        try
        {
            m.Scene.OnKeyDown(new(key, modifiers)); m.Scene.OnKeyUp(new(key, modifiers));
            Assert.IsFalse(m.Box.IsDropDownOpen); Assert.IsFalse(popup.IsOpen); Assert.IsTrue(popup.IsClosing);
            Assert.AreEqual("", m.Page.Model.Query); Assert.AreEqual(0, closed); Assert.AreEqual(1, leases.Count);
            // Reopen in the same frame, before the previous visual exit completes.
            m.Scene.OnKeyDown(new(Key.F4));
            Assert.IsTrue(m.Box.IsDropDownOpen); Assert.IsTrue(popup.IsOpen); Assert.IsFalse(popup.IsClosing);
            leases[0].Dispose(); m.Scene.UpdateLayout();
            Assert.IsTrue(popup.IsOpen); Assert.AreEqual(0, closed); Assert.AreEqual(1, opened);
            Assert.AreEqual("", m.Editor.Text); Assert.AreSame(m.Editor, m.Scene.FocusedElement);
            m.Scene.OnKeyDown(new(Key.F4)); Assert.AreEqual(2, leases.Count); leases[1].Dispose();
            Assert.IsFalse(popup.IsOpen); Assert.IsFalse(popup.IsClosing); Assert.AreEqual(1, closed);
            Assert.AreEqual(selected ? 0 : -1, m.Box.SelectedIndex);
            Assert.AreEqual(selected ? "北京 / BJ" : "", m.Editor.Text);
        }
        finally { foreach (var lease in leases) lease.Dispose(); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void SearchIgnoresHeldF4BothBeforeAndAfterClosing(bool selected)
    {
        using var m = new Mounted(selected); var opened = 0; var closed = 0;
        m.Box.DropDownOpened += (_, _) => opened++; m.Box.DropDownClosed += (_, _) => closed++;
        void Repeat()
        {
            for (var i = 0; i < 100; i++)
            { var args = new KeyEventArgs(Key.F4, isRepeat: true); m.Scene.OnKeyDown(args); Assert.IsTrue(args.Handled); }
        }
        Repeat(); Assert.IsTrue(m.Box.IsDropDownOpen); Assert.AreEqual("GZ", m.Page.Model.Query);
        m.Scene.OnKeyDown(new(Key.F4)); Repeat();
        Assert.IsFalse(m.Box.IsDropDownOpen); Assert.IsFalse(m.Box.DropDownPopup.IsOpen);
        Assert.AreEqual("", m.Page.Model.Query); Assert.AreEqual(0, opened); Assert.AreEqual(1, closed);
        Assert.AreEqual(selected ? 0 : -1, m.Box.SelectedIndex); Assert.AreSame(m.Editor, m.Scene.FocusedElement);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void LosingSceneFocusClosesSearchAndReactivationDoesNotReopenIt(bool selected)
    {
        using var m = new Mounted(selected); var closed = 0; var opened = 0;
        m.Box.DropDownOpened += (_, _) => opened++; m.Box.DropDownClosed += (_, _) => closed++;
        m.Scene.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(m.Box.IsDropDownOpen); Assert.IsFalse(m.Box.DropDownPopup.IsOpen);
        Assert.IsFalse(m.Editor.IsFocused); Assert.AreEqual("", m.Page.Model.Query); Assert.AreEqual(1, closed);
        m.Scene.OnGotFocus(EventArgs.Empty); m.Scene.UpdateLayout();
        Assert.IsFalse(m.Box.IsDropDownOpen); Assert.IsFalse(m.Box.DropDownPopup.IsOpen); Assert.AreEqual(0, opened);
        Assert.AreSame(m.Editor, m.Scene.FocusedElement); Assert.AreEqual(selected ? 0 : -1, m.Box.SelectedIndex);
        m.Editor.Text = "GZ";
        Assert.AreEqual("GZ", m.Page.Model.Query); Assert.IsTrue(m.Box.IsDropDownOpen); Assert.AreEqual(1, opened);
    }
}
