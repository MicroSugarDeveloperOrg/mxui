using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public class DrawingNavigationCapabilityTests
{
    [TestMethod]
    public void TemplateOnlyMenuCanReplaceItsPresenterWithoutAnAntDesignTheme()
    {
        using var scene = new DrawingScene(); using var menu = new DrawingMenu { Theme = null, Mode = DrawingMenuMode.Inline, IsNavigationEnabled = true };
        using var group = new DrawingMenuItem { Theme = null, Header = "Group", IsExpanded = true };
        using var child = new DrawingMenuItem { Theme = null, Header = "Child", Key = "child", Height = 32 };
        group.Items.Add(child); menu.Items.Add(group);
        menu.Template = new DrawingControlTemplate(_ => new DrawingMenuPresenter(), c => c.RegisterName("PART_ItemsPresenter", c.Root));
        scene.Children.Add(menu); scene.Arrange(new Rect(0, 0, 480, 360)); menu.Measure(240, 360); menu.Arrange(new Rect(0, 0, 240, 360)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        child.OnClick(); Assert.AreEqual("child", menu.SelectedKey); Assert.IsTrue(child.IsNavigationSelected); Assert.AreSame(group, child.LogicalParent); Assert.IsNotNull(child.VisualParent);
        var presenter = new IndependentPresenter(); menu.Template = new DrawingControlTemplate(_ => presenter, c => c.RegisterName("PART_ItemsPresenter", c.Root));
        Assert.AreSame(child, presenter.Children[1]); Assert.AreEqual(Orientation.Vertical, presenter.Orientation);
        group.IsExpanded = false; Assert.AreEqual(1, presenter.Children.Count); Assert.IsNull(child.VisualParent); Assert.IsFalse(child.IsDisposed);
        group.IsExpanded = true; Assert.AreSame(child, presenter.Children[1]); menu.Mode = DrawingMenuMode.Horizontal; Assert.AreEqual(Orientation.Horizontal, presenter.Orientation); Assert.AreEqual(1, presenter.Children.Count);
    }
    [TestMethod]
    public void TemplateOnlyNotificationLifetimeAndSliderEndpointsDoNotRequireAStyleLibrary()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false }; using var anchor = new DrawingButton { Theme = null }; scene.Children.Add(anchor); scene.Arrange(new Rect(0, 0, 800, 600)); scene.OnLoaded();
        using var notice = new DrawingNotification { Theme = null, Template = new DrawingControlTemplate(_ => new DrawingBorder { Height = 64 }), Duration = TimeSpan.FromMilliseconds(100), ShowProgress = true };
        Assert.IsTrue(notice.Show(anchor)); scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(40)); Assert.AreEqual(.6, notice.RemainingProgress, .001); scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(60)); Assert.IsFalse(notice.IsOpen);
        using var slider = new DrawingSlider { Theme = null, IsRangeEnabled = true, Value = 20, UpperValue = 80, Template = new DrawingControlTemplate(_ => new DrawingRangePresenter(), c => c.RegisterName("PART_Track", c.Root)) };
        Assert.AreEqual(BindingMode.TwoWay, DrawingSlider.UpperValueProperty.DefaultBindingMode); slider.ActiveThumb = DrawingSliderThumb.Upper; slider.SetInteractiveValue(70); Assert.AreEqual(20d, slider.Value); Assert.AreEqual(70d, slider.UpperValue); Assert.IsTrue(slider.SetSemanticRangeValue(60)); Assert.AreEqual(60d, slider.UpperValue);
    }
    [TestMethod]
    public void TemplateOnlyDateTimeAndPaginationKeepTheirFunctionalPresentersAndCommands()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var date = new DrawingDatePicker { Theme = null, SelectedDate = new DateTime(2026,10,5), NeedConfirm = true };
        date.Template = EditorTemplate();
        date.Calendar.Theme = null; date.Calendar.Template = new DrawingControlTemplate(_ => new DrawingCalendarPresenter(), c => c.RegisterName("PART_Days", c.Root));
        date.DropDownPopup.Theme = null; date.DropDownPopup.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), c => c.RegisterName("PART_ContentPresenter", c.Root));
        scene.Children.Add(date); scene.Arrange(new Rect(0,0,800,600)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        date.IsDropDownOpen = true; Assert.AreSame(date.Calendar, date.DropDownPopup.Content);
        date.Calendar.SelectDate(new DateTime(2026,10,12)); Assert.AreEqual(new DateTime(2026,10,5), date.SelectedDate);
        Assert.IsTrue(date.ConfirmCommand.CanExecute(null)); date.ConfirmCommand.Execute(null); Assert.AreEqual(new DateTime(2026,10,12), date.SelectedDate);
        using var time = new DrawingTimePicker { Theme = null, SelectedTime = new TimeSpan(10,20,0) }; time.Template = EditorTemplate();
        time.DropDownPopup.Theme = null; time.DropDownPopup.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), c => c.RegisterName("PART_ContentPresenter", c.Root));
        scene.Children.Add(time); time.IsDropDownOpen = true;
        var timeBody = (DrawingTimePickerPresenter)time.DropDownPopup.Content!; timeBody.Theme = null; MicroSugar.Mxui.Tests.DrawingPickerTestTemplates.UseSpinners(timeBody);
        timeBody.TemplateNameScope!.Get<DrawingNumericUpDown>("PART_Hour").Value = 12;
        timeBody.TemplateNameScope.Get<DrawingButton>("PART_AcceptButton").OnClick(); Assert.AreEqual(new TimeSpan(12,20,0), time.SelectedTime);
        using var pager = new DrawingPagination { Theme = null, TotalItems = 1000, Template = new DrawingControlTemplate(_ => new DrawingPaginationPresenter(), c => c.RegisterName("PART_Pages", c.Root)) };
        scene.Children.Add(pager); Assert.IsFalse(pager.NavigateCommand.CanExecute(null)); pager.NavigateCommand.Execute(8); Assert.AreEqual(8, pager.CurrentPage);
        pager.ChangePageSizeCommand.Execute(30); Assert.AreEqual(30, pager.PageSize); Assert.IsTrue(pager.NextCommand.CanExecute(null)); pager.IsEnabled = false; Assert.IsFalse(pager.NextCommand.CanExecute(null));
        static DrawingControlTemplate EditorTemplate() => new(_ => new DrawingTextBox { Theme = null }, c => c.RegisterName("PART_TextBox", c.Root));
    }
    private sealed class IndependentPresenter : DrawingStack, IDrawingMenuPresenter
    {
        private readonly DrawingBorrowedItemsPresentation _borrowed;
        public IndependentPresenter() : base(DrawingChildRelationship.Visual) => _borrowed = new(this);
        public bool IsBorrowedChild(IDrawingElement child) => _borrowed.IsBorrowedChild(child);
        public void PresentItems(IReadOnlyList<IDrawingElement> items) => _borrowed.PresentItems(items);
        public void EnsureVisible(IDrawingElement item) { }
        public IDisposable Attach(IDrawingMenuPresentationContext context)
        {
            void Refresh(object? sender, EventArgs e) { Orientation = context.Orientation; PresentItems(context.Items); }
            context.Changed += Refresh; Refresh(null, EventArgs.Empty);
            return new Release(() => { context.Changed -= Refresh; PresentItems(Array.Empty<IDrawingElement>()); });
        }
        private sealed class Release(Action release) : IDisposable { private Action? _release = release; public void Dispose() { var action = _release; _release = null; action?.Invoke(); } }
        protected override void OnDispose() { _borrowed.Dispose(); base.OnDispose(); }
    }
}
