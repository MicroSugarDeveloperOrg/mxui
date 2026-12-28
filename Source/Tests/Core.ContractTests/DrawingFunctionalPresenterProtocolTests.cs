using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingFunctionalPresenterProtocolTests
{
    // An independent implementation of the protocols, not a subclass of any built-in Presenter.
    private sealed class Probe : DrawingPanel, IDrawingListBoxPresenter, IDrawingMenuPresenter,
        IDrawingTabStripPresenter, IDrawingCalendarPresenter, IDrawingTextBoxPresenter
    {
        private readonly DrawingBorrowedItemsPresentation _borrowed;
        public object? Context;
        public bool FailAttach, FailRetire, NullLease;
        public int Retirements, Changes;
        public Action? Attaching, Retiring;
        public Probe() : base(DrawingChildRelationship.Visual) { Theme = null; _borrowed = new(this); }
        private IDisposable AttachCore(object context)
        {
            Context = context;
            var lease = new Lease(this);
            try
            {
                if (context is IDrawingMenuPresentationContext menu)
                { menu.Changed += Changed; PresentItems(menu.Items); }
                Attaching?.Invoke();
                if (FailAttach) throw new InvalidOperationException("attach");
                return NullLease ? null! : lease;
            }
            catch { lease.Dispose(); throw; }
        }
        public IDisposable Attach(IDrawingListBoxPresentationContext context) => AttachCore(context);
        public IDisposable Attach(IDrawingMenuPresentationContext context) => AttachCore(context);
        public IDisposable Attach(IDrawingTabPresentationContext context) => AttachCore(context);
        public IDisposable Attach(IDrawingCalendarPresentationContext context) => AttachCore(context);
        public IDisposable Attach(IDrawingTextBoxPresentationContext context) => AttachCore(context);
        private void Changed(object? sender, EventArgs args)
        { Changes++; if (!IsDisposed && Context is IDrawingMenuPresentationContext menu) PresentItems(menu.Items); }
        public bool IsBorrowedChild(IDrawingElement child) => _borrowed.IsBorrowedChild(child);
        public void PresentItems(IReadOnlyList<IDrawingElement> items) => _borrowed.PresentItems(items);
        public void EnsureVisible(IDrawingElement item) { }
        public double ViewportHeight => LayoutRect.Height;
        public void Synchronize() { }
        public void SynchronizeContainers() { }
        public void RefreshItems() { }
        public void ScrollIntoView(int index) { }
        public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => null;
        public void RecordSourceChange(NotifyCollectionChangedEventArgs change) { }
        public void RefreshHeaders() { }
        public void RefreshPresentation(object? item = null) { }
        public void SynchronizeLayout() { }
        public void SynchronizeSelection() { }
        public void SynchronizeCloseButtons() { }
        public double ScrollOffset => 0;
        public void ScrollBy(double delta) { }
        public int HitTestItem(Point position) => -1;
        public void Refresh() { }
        protected override void OnDispose() { try { _borrowed.Dispose(); } finally { base.OnDispose(); } }
        private sealed class Lease(Probe probe) : IDisposable
        {
            private bool _disposed;
            public void Dispose()
            {
                if (_disposed) return; _disposed = true; probe.Retirements++;
                if (probe.Context is IDrawingMenuPresentationContext menu) menu.Changed -= probe.Changed;
                probe.Retiring?.Invoke();
                if (!probe.IsDisposed) probe.PresentItems(Array.Empty<IDrawingElement>());
                if (probe.FailRetire) throw new InvalidOperationException("retire");
            }
        }
    }
    private static string Part(int kind) => kind switch { 3 => "PART_TabStrip", 4 => "PART_Days", 5 => "PART_TextPresenter", _ => "PART_ItemsPresenter" };
    private static DrawingTemplatedControl Owner(int kind) => kind switch
    {
        0 => new DrawingListBox { Theme = null, ItemsSource = new[] { "one", "two", "three" } },
        1 => new DrawingMenu { Theme = null }, 2 => new DrawingContextMenu { Theme = null },
        3 => new DrawingTabControl { Theme = null, ItemsSource = new ObservableCollection<string>(["one", "two", "three"]), IsTabCloseEnabled = true, IsTabReorderEnabled = true },
        4 => new DrawingCalendar { Theme = null, DisplayDate = new DateTime(2026, 10, 1) },
        _ => new DrawingTextBox { Theme = null, Text = "text" }
    };
    private static DrawingControlTemplate Template(int kind, IDrawingElement part) =>
        new(_ => part, context => context.RegisterName(Part(kind), part));
    private static bool Active(object? context) => context switch
    {
        IDrawingListBoxPresentationContext value => value.IsActive,
        IDrawingMenuPresentationContext value => value.IsActive,
        IDrawingTabPresentationContext value => value.IsActive,
        IDrawingCalendarPresentationContext value => value.IsActive,
        IDrawingTextBoxPresentationContext value => value.IsActive, _ => false
    };

    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)] [DataRow(5)]
    public void InterfacePartsAcceptIndependentImplementationAndRejectWrongCandidateBeforeRetirement(int kind)
    {
        using var owner = Owner(kind); var part = new Probe();
        owner.Template = Template(kind, part); owner.ApplyTemplate();
        Assert.AreSame(part, owner.TemplateRoot);
        Assert.IsTrue(Active(part.Context));
        var wrong = new DrawingPanel { Theme = null };
        Assert.Throws<DrawingTemplatePartException>(() => owner.Template = Template(kind, wrong));
        Assert.AreSame(part, owner.TemplateRoot); Assert.IsFalse(part.IsDisposed); Assert.AreEqual(0, part.Retirements);
        owner.Template = null;
        Assert.IsFalse(Active(part.Context)); Assert.AreEqual(1, part.Retirements); Assert.IsTrue(part.IsDisposed);
        owner.Dispose(); Assert.AreEqual(1, part.Retirements);
    }

    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)] [DataRow(5)]
    public void RetirementFailureStillInvalidatesContextAndReleasesGeneratedTree(int kind)
    {
        using var owner = Owner(kind); var part = new Probe { FailRetire = true };
        owner.Template = Template(kind, part); owner.ApplyTemplate();
        part.Retiring = () => Assert.IsFalse(Active(part.Context), "Context is invalid before calling external cleanup.");
        Assert.Throws<Exception>(() => owner.Template = null);
        Assert.IsTrue(part.IsDisposed); Assert.IsNull(owner.TemplateRoot); Assert.IsFalse(Active(part.Context));
        Assert.AreEqual(1, part.Retirements); owner.Dispose(); Assert.AreEqual(1, part.Retirements);
    }

    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)] [DataRow(5)]
    public void AttachFailureInvalidatesContextAndCanRetryWithFreshPart(int kind)
    {
        using var owner = Owner(kind); var part = new Probe { FailAttach = true };
        Assert.Throws<Exception>(() => { owner.Template = Template(kind, part); owner.ApplyTemplate(); });
        Assert.IsFalse(Active(part.Context)); Assert.AreSame(part, owner.TemplateRoot); Assert.AreEqual(1, part.Retirements);
        var fresh = new Probe(); owner.Template = Template(kind, fresh); owner.ApplyTemplate();
        Assert.IsTrue(part.IsDisposed, "Activation failure leaves a committed inert part until explicit replacement.");
        Assert.IsTrue(Active(fresh.Context)); owner.Template = null; Assert.AreEqual(1, fresh.Retirements);
    }

    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)] [DataRow(5)]
    public void DisposeDuringAttachRetiresLateLeaseExactlyOnce(int kind)
    {
        using var owner = Owner(kind); var part = new Probe(); part.Attaching = owner.Dispose;
        owner.Template = Template(kind, part); owner.ApplyTemplate();
        Assert.IsFalse(Active(part.Context)); Assert.AreEqual(1, part.Retirements); Assert.IsTrue(part.IsDisposed);
        owner.Dispose(); Assert.AreEqual(1, part.Retirements);
    }

    [TestMethod]
    [DataRow(0)] [DataRow(3)]
    public void SourceFacadeIsIndexedReadOnlyAndRetiredOperationsCannotMutateOwner(int kind)
    {
        using var owner = Owner(kind); var part = new Probe(); owner.Template = Template(kind, part); owner.ApplyTemplate();
        var items = part.Context is IDrawingListBoxPresentationContext list ? (IList)list.Items : (IList)((IDrawingTabPresentationContext)part.Context!).Items;
        Assert.IsTrue(items.IsReadOnly); Assert.AreEqual(3, items.Count);
        Assert.ThrowsExactly<NotSupportedException>(() => items.Add("forbidden"));
        if (part.Context is IDrawingListBoxPresentationContext selection) Assert.IsTrue(selection.Select(1));
        else Assert.IsTrue(((IDrawingTabPresentationContext)part.Context!).Select(1));
        Assert.AreEqual(1, ((DrawingListBox)owner).SelectedIndex);
        owner.Template = null; Assert.AreEqual(0, items.Count);
        if (part.Context is IDrawingListBoxPresentationContext retired) Assert.IsFalse(retired.Select(0));
        else { var retiredTab = (IDrawingTabPresentationContext)part.Context!; Assert.IsFalse(retiredTab.Select(0)); Assert.IsFalse(retiredTab.CloseTab(0)); Assert.IsFalse(retiredTab.MoveTab(0, 1)); }
        Assert.AreEqual(1, ((DrawingListBox)owner).SelectedIndex);
    }
    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)] [DataRow(5)]
    public void PartDisposalAlsoRetiresItsFunctionalSessionBeforeOwnerDisposal(int kind)
    {
        using var owner = Owner(kind); var part = new Probe(); owner.Template = Template(kind, part); owner.ApplyTemplate();
        part.Dispose(); Assert.IsFalse(Active(part.Context)); Assert.AreEqual(1, part.Retirements); Assert.IsFalse(owner.IsDisposed);
        owner.Template = null; Assert.AreEqual(1, part.Retirements);
    }

    [TestMethod]
    [DataRow(1)] [DataRow(2)]
    public void BorrowedMenuNodesRemainLogicallyOwnedAndSurviveTemplateReplacement(int kind)
    {
        using var owner = Owner(kind); using var item = new DrawingMenuItem { Theme = null, Header = "item" };
        var items = kind == 1 ? ((DrawingMenu)owner).Items : ((DrawingContextMenu)owner).Items;
        items.Add(item); var part = new Probe(); owner.Template = Template(kind, part); owner.ApplyTemplate();
        Assert.AreSame(part, item.VisualParent); Assert.AreSame(owner, item.LogicalParent);
        var context = (IDrawingMenuPresentationContext)part.Context!;
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<IDrawingElement>)context.Items).Add(item));
        using var extra = new DrawingMenuItem { Theme = null, Header = "extra" }; items.Add(extra);
        Assert.AreEqual(1, part.Changes); Assert.AreSame(part, extra.VisualParent);
        items.Remove(item); Assert.IsNull(item.VisualParent); Assert.IsFalse(item.IsDisposed);
        owner.Template = null; Assert.IsNull(extra.VisualParent); Assert.IsFalse(extra.IsDisposed); Assert.AreSame(owner, extra.LogicalParent);
        Assert.AreEqual(0, context.Items.Count); var changes = part.Changes; items.Add(item); Assert.AreEqual(changes, part.Changes);
    }

    [TestMethod]
    public void IndependentListUsesSameVirtualizationAndSemanticWindowWithoutConcretePresenter()
    {
        using var owner = new DrawingListBox { Theme = null, Height = 120, ItemsSource = new ObservableCollection<string>(Enumerable.Range(0, 10000).Select(i => "row" + i)) };
        var part = new RenderSampleListPresenter { Theme = null }; owner.Template = Template(0, part); owner.ApplyTemplate();
        owner.Measure(400, 120); owner.Arrange(new(0, 0, 400, 120));
        Assert.IsTrue(part.Items!.ItemContainers.Count < 12);
        owner.Select(9999); owner.ScrollIntoView(9999); owner.UpdateLayout();
        Assert.IsTrue(part.VerticalOffset > 0); Assert.IsNotNull(owner.GetSemanticItem(9999));
        Assert.IsTrue(owner.GetSemanticItem(9999)!.SemanticIsSelected);
        var generated = part.Items; ((ObservableCollection<string>)owner.ItemsSource!).RemoveAt(0); owner.UpdateLayout();
        Assert.AreEqual(9998, owner.SelectedIndex); Assert.AreSame(generated, part.Items);
        owner.Template = null; Assert.IsTrue(generated.IsDisposed);
    }

    [TestMethod]
    public void CalendarContextKeepsDateRangeBlackoutsAndModeAuthority()
    {
        using var owner = new DrawingCalendar { Theme = null, DisplayDate = new(2026, 10, 1), DisplayDateStart = new(2026, 10, 1), DisplayDateEnd = new(2026, 10, 31) };
        var part = new Probe(); owner.Template = Template(4, part); owner.ApplyTemplate();
        var context = (IDrawingCalendarPresentationContext)part.Context!;
        Assert.IsTrue(context.Culture.IsReadOnly);
        Assert.IsFalse(context.SelectDateGesture(new(2026, 9, 30), false));
        Assert.IsTrue(context.SelectDateGesture(new(2026, 10, 3), false)); Assert.AreEqual(new DateTime(2026, 10, 3), owner.SelectedDate);
        Assert.IsFalse(context.SelectPeriod(new(2026, 10, 1)), "Period operations do not run in Month mode.");
        owner.DisplayMode = CalendarMode.Year; Assert.IsTrue(context.SelectPeriod(new(2026, 10, 1))); Assert.AreEqual(CalendarMode.Month, owner.DisplayMode);
        owner.Template = null; Assert.IsFalse(context.SelectDateGesture(new(2026, 10, 4), false)); Assert.IsFalse(context.SelectPeriod(new(2026, 10, 1)));
    }

    private sealed class FailingMenuPresenter : DrawingMenuPresenter
    {
        public bool FailOrientation;
        protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
        {
            base.OnBindablePropertyValueChanged(property, oldValue, newValue);
            if (FailOrientation && property == OrientationProperty) throw new InvalidOperationException("orientation");
        }
    }
    [TestMethod]
    public void DefaultMenuPresenterCleansAttachmentWhenOrientationCallbackFails()
    {
        using var owner = new DrawingMenu { Theme = null };
        var part = new Probe(); owner.Template = Template(1, part); owner.ApplyTemplate();
        var context = (IDrawingMenuPresentationContext)part.Context!;
        using var presenter = new FailingMenuPresenter { Theme = null, Orientation = Orientation.Vertical, FailOrientation = true };
        Assert.Throws<Exception>(() => presenter.Attach(context));
        presenter.FailOrientation = false;
        using var lease = presenter.Attach(context);
        Assert.AreEqual(Orientation.Horizontal, presenter.Orientation);
        Assert.IsTrue(context.IsActive);
    }

    private sealed class Painter : DrawingElement, IDrawingTextBoxPresenter
    {
        public IDrawingTextBoxPresentationContext? Context;
        public IDrawingTextBoxPresentationFrame? Frame;
        public int Paints, Hit;
        public Action<IDrawingTextBoxPresentationFrame>? Painting;
        public IDisposable Attach(IDrawingTextBoxPresentationContext context)
        { Context = context; return new Lease(); }
        private sealed class Lease : IDisposable { public void Dispose() { } }
        protected override void OnDraw(IDrawingContext drawing) => Context?.Present(this, drawing, frame =>
        { Frame = frame; Paints++; Hit = frame.HitTest(frame.Origin); if (Painting is { } paint) paint(frame); else DrawingTextBoxPainting.Paint(drawing, frame); });
    }
    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)] [DataRow(5)]
    public void NullAttachmentLeaseRejectsActivationAndInvalidatesContext(int kind)
    {
        using var owner = Owner(kind); var part = new Probe { NullLease = true };
        Assert.Throws<Exception>(() => { owner.Template = Template(kind, part); owner.ApplyTemplate(); });
        Assert.IsFalse(Active(part.Context)); Assert.AreSame(part, owner.TemplateRoot);
        owner.Template = null; Assert.IsTrue(part.IsDisposed);
    }
    [TestMethod]
    public void TextPainterGetsMeasuredCallbackFrameAndNoNativeHandleOrEditingAuthority()
    {
        using var owner = new DrawingTextBox { Theme = null, Text = "abcd", Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 0, 0)) };
        var part = new Painter(); owner.Template = Template(5, part); owner.ApplyTemplate();
        owner.Measure(240, 44); owner.Arrange(new(0, 0, 240, 44)); var drawing = new TextDrawing();
        part.Draw(drawing); Assert.AreEqual(1, part.Paints); Assert.AreEqual(2, part.Hit); Assert.AreEqual("abcd", part.Frame!.Text);
        Assert.AreEqual(1, drawing.Draws); Assert.ThrowsExactly<ObjectDisposedException>(() => part.Frame.DrawText());
        Assert.ThrowsExactly<ObjectDisposedException>(() => part.Frame.GetRangeBounds(0, 1));
        var context = part.Context!; owner.Template = null; Assert.IsFalse(context.IsActive);
        context.Present(part, drawing, _ => Assert.Fail("Retired painter cannot run.")); Assert.AreEqual("abcd", owner.Text);
    }
    [TestMethod]
    public void ReentrantTextTemplateRetirementInvalidatesTheStillRunningPaintingFrame()
    {
        using var owner = new DrawingTextBox { Theme = null, Text = "abcd" };
        var part = new Painter(); owner.Template = Template(5, part); owner.ApplyTemplate();
        owner.Arrange(new(0, 0, 240, 44));
        part.Painting = frame =>
        {
            owner.Template = null;
            Assert.IsFalse(part.Context!.IsActive);
            Assert.ThrowsExactly<ObjectDisposedException>(frame.DrawText);
        };
        var drawing = new TextDrawing(); part.Draw(drawing);
        Assert.AreEqual(0, drawing.Draws); Assert.IsTrue(part.IsDisposed); Assert.AreEqual("abcd", owner.Text);
    }
    [TestMethod]
    public void EmptyUnfocusedFrameStillHasMeasuredCaretGeometryAndRejectsInvalidHits()
    {
        using var owner = new DrawingTextBox { Theme = null, Placeholder = "hint" };
        var part = new Painter(); owner.Template = Template(5, part); owner.Arrange(new(0, 0, 240, 44));
        part.Painting = frame =>
        {
            Assert.AreEqual(16d, frame.GetCaretBounds(0).Height); Assert.AreEqual(0, frame.HitTest(frame.Origin));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.HitTest(new(double.NaN, 0)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.GetRangeBounds(0, 1));
        };
        part.Draw(new TextDrawing()); Assert.AreEqual(1, part.Paints);
    }

    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)]
    public void MissingRequiredPartPreservesPreviousInterfacePresenter(int kind)
    {
        using var owner = Owner(kind); var part = new Probe(); owner.Template = Template(kind, part); owner.ApplyTemplate();
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => owner.Template = new DrawingControlTemplate(_ => new DrawingPanel { Theme = null }));
        Assert.AreSame(part, owner.TemplateRoot); Assert.IsTrue(Active(part.Context)); Assert.AreEqual(0, part.Retirements);
    }
    [TestMethod]
    public void OptionalTextPaintingPartCanBeOmittedWithoutMovingEditingIntoTheTemplate()
    {
        using var owner = new DrawingTextBox { Theme = null, Template = new DrawingControlTemplate(_ => new DrawingPanel { Theme = null }) };
        owner.Text = "document"; owner.Selection = new TextSelection(2, 3);
        Assert.AreEqual("document", owner.Text); Assert.AreEqual(new TextSelection(2, 3), owner.Selection);
        Assert.IsNotNull(owner.TemplateRoot);
    }
    private sealed class TextDrawing : ITextRangeGeometryContext
    {
        public int Draws;
        public TextLayout CreateTextLayout(TextLayoutRequest request) => new Layout(request);
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) => Draws++;
        public Rect GetCaretBounds(TextLayout layout, int position) => new(position * 8, 0, 1, 16);
        public int HitTestTextPosition(TextLayout layout, Point point) => 2;
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) => [new(start * 8, 0, length * 8, 16)];
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public void Dispose() { } }
        private sealed class Layout(TextLayoutRequest request) : TextLayout(request, new TextLayoutMetrics(new Size(request.Text.Length * 8, 16), Array.Empty<TextLineMetrics>()))
        { protected override void DisposeCore() { } }
    }
    [TestMethod]
    public void SharedGeneratedPageUsesAllIndependentPartsAndRetiresItsTemplates()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        var page = new RenderSampleFunctionalParts(); scene.Children.Add(page);
        scene.Measure(800, 1400); scene.Arrange(new(0, 0, 800, 1400)); scene.UpdateLayout();
        Assert.IsInstanceOfType<RenderSampleListPresenter>(page.List.TemplateRoot);
        Assert.IsInstanceOfType<RenderSampleMenuPresenter>(page.Menu.TemplateRoot);
        Assert.IsInstanceOfType<RenderSampleTabPresenter>(page.Tabs.TemplateNameScope!.Find<IDrawingTabStripPresenter>("PART_TabStrip"));
        Assert.IsInstanceOfType<RenderSampleCalendarPresenter>(page.Calendar.TemplateRoot);
        Assert.IsInstanceOfType<RenderSampleTextPresenter>(page.Editor.TemplateRoot);
        Assert.IsInstanceOfType<RenderSampleTreePresenter>(page.Tree.TemplateRoot);
        page.List.Select(7); Assert.AreEqual(7, page.List.SelectedIndex);
        page.Tree.SelectItem(page.Tree.Items[0]); Assert.AreSame(page.Tree.Items[0], page.Tree.SelectedItem);
        page.Dispose(); Assert.IsTrue(page.List.IsDisposed && page.Menu.IsDisposed && page.Tabs.IsDisposed && page.Calendar.IsDisposed && page.Editor.IsDisposed && page.Tree.IsDisposed);
    }
}
