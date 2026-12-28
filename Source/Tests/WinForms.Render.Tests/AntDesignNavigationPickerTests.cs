using System.Diagnostics;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;
namespace MicroSugar.Mxui.WinForms.Render.Tests;
public partial class AntDesignInputTests
{
    [TestMethod]
    public void ClosedSelectPopupsDeferChromeAndRetainTheirFirstOpenedPresentation()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        var page = new RenderSamplePagination(); f.Scene.Children.Add(page); f.Paint();
        var selectors = SelectWalk(page).OfType<DrawingComboBox>().ToArray();
        Assert.IsTrue(selectors.Length > 0);
        Assert.IsTrue(selectors.All(selector => selector.DropDownList.TemplateRoot is null));
        var simple = page.Simple.TemplateNameScope!.Find<DrawingPaginationPresenter>("PART_Pages")!;
        Assert.AreEqual(0, simple.Children.Count);
        var selector = selectors.First(candidate => candidate.IsVisible && candidate.IsInputEnabled);
        selector.IsDropDownOpen = true; f.Paint();
        var retained = selector.DropDownList.TemplateRoot;
        Assert.IsNotNull(retained); Assert.IsTrue(selector.DropDownPopup.LayoutRect.Height > 0);
        selector.IsDropDownOpen = false; f.Paint(); selector.IsDropDownOpen = true; f.Paint();
        Assert.AreSame(retained, selector.DropDownList.TemplateRoot);
        selector.IsDropDownOpen = false; page.Simple.IsSimple = false; f.Paint();
        Assert.IsTrue(simple.Children.Count is > 0 and <= 9);
    }

    [TestMethod]
    public void MenuDisclosureAnimatesBothDirectionsAndReversesFromCurrentFrame()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        var menu = new DrawingMenu { Mode = DrawingMenuMode.Inline, Width = 256, HorizontalAlignment = HorizontalAlignment.Left };
        var branch = new DrawingMenuItem { Header = "分支", IsExpanded = true };
        var leaf = new DrawingMenuItem { Header = "子项" }; branch.Items.Add(leaf); menu.Items.Add(branch);
        f.Scene.Children.Add(menu); f.Paint();
        var presenter = (AntDesignMenuPresenter)menu.TemplateNameScope!.Find<IDrawingMenuPresenter>("PART_ItemsPresenter")!;
        var fullHeight = presenter.DesiredSize.Height;
        branch.IsExpanded = false; f.Paint();
        var closingOpacity = ((DrawingElement)leaf.TemplateRoot!).Opacity;
        var closingHeight = presenter.DesiredSize.Height;
        Assert.IsTrue(presenter.IsAnimating); Assert.IsTrue(closingOpacity is > 0 and < 1);
        Assert.IsTrue(closingHeight > branch.DesiredSize.Height && closingHeight < fullHeight);
        Assert.IsFalse(leaf.IsInputEnabled);
        branch.IsExpanded = true; f.Paint();
        Assert.IsTrue(presenter.IsAnimating);
        Assert.IsTrue(((DrawingElement)leaf.TemplateRoot!).Opacity > closingOpacity);
        Assert.IsTrue(presenter.DesiredSize.Height > closingHeight);
        for (var i = 0; i < 16; i++) f.Paint();
        Assert.IsFalse(presenter.IsAnimating); Assert.AreEqual(1d, ((DrawingElement)leaf.TemplateRoot!).Opacity);
        branch.IsExpanded = false; for (var i = 0; i < 16; i++) f.Paint();
        Assert.IsNull(leaf.VisualParent); Assert.IsFalse(leaf.IsDisposed);
        branch.IsExpanded = true; f.Paint();
        Assert.IsTrue(((DrawingElement)leaf.TemplateRoot!).Opacity is > 0 and < 1);
        f.Scene.AnimationsEnabled = false; f.Paint();
        Assert.IsFalse(presenter.IsAnimating); Assert.AreEqual(1d, ((DrawingElement)leaf.TemplateRoot!).Opacity);
    }

    [TestMethod]
    public void HorizontalAndVerticalSubmenusKeepTheirExitPresentationUntilMotionCompletes()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        foreach (var mode in new[] { DrawingMenuMode.Horizontal, DrawingMenuMode.Vertical })
        {
            f.Scene.AnimationsEnabled = true;
            var menu = new DrawingMenu { Mode = mode, Width = 256, HorizontalAlignment = HorizontalAlignment.Left };
            var branch = new DrawingMenuItem { Header = "分支" }; branch.Items.Add(new DrawingMenuItem { Header = "子项" }); menu.Items.Add(branch);
            f.Scene.Children.Add(menu); f.Paint(); branch.IsSubMenuOpen = true; f.Paint();
            var popup = SelectWalk(f.Scene).OfType<DrawingPopup>().Single();
            var chrome = SelectWalk(popup).OfType<AntDesignOverlayBorder>().First();
            Assert.IsNotNull(popup.VisualParent); Assert.IsTrue(chrome.Opacity is > 0 and < 1, mode.ToString());
            for (var i = 0; i < 16; i++) f.Paint();
            branch.IsSubMenuOpen = false; f.Paint();
            Assert.IsTrue(popup.IsClosing); Assert.IsNotNull(popup.VisualParent);
            Assert.IsTrue(chrome.Opacity is > 0 and < 1, mode.ToString());
            branch.IsSubMenuOpen = true; f.Paint();
            Assert.IsFalse(popup.IsClosing); Assert.IsNotNull(popup.VisualParent);
            branch.IsSubMenuOpen = false; f.Scene.AnimationsEnabled = false; f.Paint();
            Assert.IsNull(popup.VisualParent); f.Scene.Children.Remove(menu);
        }
    }

    [TestMethod]
    public void NavigationGroupsDisclosureOverflowAndDropdownTriggers()
    {
        using var f = new InputRasterFixture();
        using var root = new DrawingStack { Margin = new Thickness(24), Spacing = 16 }; f.Scene.Children.Add(root);
        using var inline = new DrawingMenu { Mode = DrawingMenuMode.Inline, Width = 256, HorizontalAlignment = HorizontalAlignment.Left, IsNavigationEnabled = true };
        using var group = new DrawingMenuItem { IsGroupHeader = true, Header = "分组" }; using var child = new DrawingMenuItem { Key = "child", Header = "直接显示" }; group.Items.Add(child); inline.Items.Add(group);
        using var disclosure = new DrawingMenuItem { Header = "多级", IsExpanded = true }; using var leaf = new DrawingMenuItem { Header = "子项" }; disclosure.Items.Add(leaf); inline.Items.Add(disclosure); root.Children.Add(inline); f.Paint();
        Assert.IsFalse(group.Focusable); Assert.IsTrue(child.IsInputEnabled); Assert.IsNotNull(child.VisualParent); child.OnClick(); Assert.AreEqual("child", inline.SelectedKey);
        f.Scene.IsReducedMotionPreferred = false; disclosure.IsExpanded = false; f.Paint();
        var presenter = (AntDesignMenuPresenter)inline.TemplateNameScope!.Find<IDrawingMenuPresenter>("PART_ItemsPresenter")!;
        Assert.IsTrue(presenter.IsAnimating); Assert.IsNotNull(leaf.VisualParent); Assert.IsFalse(leaf.IsInputEnabled);
        for (var i = 0; i < 16; i++) f.Paint(); Assert.IsNull(leaf.VisualParent); Assert.IsFalse(presenter.IsAnimating);
        disclosure.IsExpanded = true; f.Paint(); Assert.IsTrue(presenter.IsAnimating); f.Scene.AnimationsEnabled = false; f.Paint(); Assert.IsFalse(presenter.IsAnimating); Assert.IsNotNull(leaf.VisualParent);
        using var horizontal = new DrawingMenu { Width = 260, HorizontalAlignment = HorizontalAlignment.Left, IsNavigationEnabled = true };
        var nodes = Enumerable.Range(0, 8).Select(i => new DrawingMenuItem { Header = "Nav " + i, Key = i }).ToArray(); foreach (var node in nodes) horizontal.Items.Add(node); root.Children.Add(horizontal); f.Paint();
        Assert.IsTrue(nodes.Any(n => n.IsInOverflow), $"enabled={horizontal.IsOverflowEnabled}; width={horizontal.LayoutRect.Width}; desired={string.Join(",",nodes.Select(n => n.DesiredSize.Width))}; presenter={horizontal.TemplateNameScope!.Find<IDrawingMenuPresenter>("PART_ItemsPresenter")?.LayoutRect}"); var overflowed = nodes.Last(); Assert.AreSame(horizontal, overflowed.LogicalParent);
        var more = SelectWalk(horizontal).OfType<DrawingMenuItem>().First(n => Equals(n.Header, "…")); more.OnClick(); Assert.IsTrue(horizontal.IsOverflowOpen, $"More must open immediately; trigger enabled={more.IsInputEnabled}; visible={more.IsVisible}; menu enabled={horizontal.IsInputEnabled}; visualRoot={more.VisualRoot?.GetType().Name}; rows={nodes.Count(n => n.IsInOverflow)}; popup={SelectWalk(more).OfType<DrawingPopup>().FirstOrDefault()?.IsOpen}"); f.Paint(); Assert.IsTrue(horizontal.IsOverflowOpen, "More must remain open after layout"); Assert.IsTrue(overflowed.IsInputEnabled);
        overflowed.OnClick(); Assert.AreEqual(7, horizontal.SelectedKey); Assert.IsFalse(horizontal.IsOverflowOpen);
        horizontal.Width = 1050; f.Paint(); Assert.IsFalse(nodes.Any(n => n.IsInOverflow)); Assert.AreSame(horizontal, overflowed.LogicalParent); horizontal.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint(); Assert.IsTrue(nodes[0].LayoutRect.X > nodes[1].LayoutRect.X);
        using var target = new DrawingButton { Content = "hover", Width = 140 }; root.Children.Add(target); using var dropdown = new DrawingMenuFlyout(); using var action = new DrawingMenuItem { Header = "action" }; dropdown.Items.Add(action); DropdownAssist.SetShowArrow(dropdown, true);
        using var triggers = dropdown.AttachTrigger(target); f.Paint(); child.Focus(); var previous = f.Scene.FocusedElement;
        f.Pointer(target, PointerPhase.Moved); f.Paint(); Assert.IsTrue(dropdown.IsOpen); Assert.AreSame(previous, f.Scene.FocusedElement); Assert.IsTrue(dropdown.LayoutRect.Width < 400, "Action dropdown must use its natural content width"); Assert.AreEqual(12d, dropdown.PlacementGap, "arrow=" + SelectWalk(dropdown).OfType<AntDesignDropdownArrow>().Count() + "; show=" + DropdownAssist.GetShowArrow(dropdown) + "; source=" + dropdown.GetValueSource(DrawingMenuFlyout.PlacementGapProperty));
        foreach (var p in Enum.GetValues<DrawingDropdownPlacement>()) { dropdown.MenuPlacement = p; var bounds = ((IDrawingAnchoredPopupPlacement)dropdown).PlaceAtAnchor(new Rect(300, 300, 100, 32), new Size(1100,1400), new Size(180,200), false); Assert.IsTrue(bounds.Left >= 0 && bounds.Right <= 1100 && bounds.Top >= 0 && bounds.Bottom <= 1400); }
        dropdown.Hide(); f.Paint(); Assert.IsFalse(dropdown.IsOpen); Assert.IsTrue(dropdown.Open(target, new Point(10, 12))); f.Paint(); dropdown.CloseImmediately();
        foreach (var node in nodes) node.Dispose();
    }
    [TestMethod]
    public void TabsPlaceHeadersAndSelectionInkOnAllFourContentEdges()
    {
        using var f = new InputRasterFixture();
        var page = new RenderSampleAntTabs { Margin = new Thickness(24) };
        f.Scene.Children.Add(page); page.Tabs.Height = 280;
        page.Model.SelectedIndex = 1;
        foreach (var placement in new[] { Dock.Top, Dock.Bottom, Dock.Left, Dock.Right })
        {
            page.Model.Placement = placement; f.Paint();
            var tabs = page.Tabs;
            var headers = SelectWalk(tabs).OfType<DrawingTabHeader>().ToArray();
            var vertical = placement is Dock.Left or Dock.Right;
            Assert.AreEqual(1, tabs.SelectedIndex);
            Assert.IsTrue(vertical ? headers[1].LayoutRect.Y > headers[0].LayoutRect.Y : headers[1].LayoutRect.X > headers[0].LayoutRect.X);
            var strip = tabs.TemplateNameScope!.Get<DrawingGrid>("PART_HeaderStrip");
            var content = tabs.TemplateNameScope.Get<DrawingContentPresenter>("PART_SelectedContentHost");
            var stripBounds = DrawingSemanticTree.GetBounds(f.Scene, strip)!.Value;
            var contentBounds = DrawingSemanticTree.GetBounds(f.Scene, content)!.Value;
            Assert.IsTrue(placement switch
            {
                Dock.Top => stripBounds.Bottom <= contentBounds.Top + 1,
                Dock.Bottom => stripBounds.Top >= contentBounds.Bottom - 1,
                Dock.Left => stripBounds.Right <= contentBounds.Left + 1,
                _ => stripBounds.Left >= contentBounds.Right - 1
            }, placement.ToString());
            var indicator = SelectWalk(headers[1]).OfType<AntDesignMenuSelectionIndicator>().Single();
            Assert.AreEqual(vertical ? Orientation.Vertical : Orientation.Horizontal, indicator.Orientation);
            var bounds = indicator.LayoutRect;
            Assert.AreEqual(2d, vertical ? bounds.Width : bounds.Height);
            Assert.AreEqual(placement is Dock.Top or Dock.Left ? (vertical ? headers[1].LayoutRect.Width - 2 : headers[1].LayoutRect.Height - 2) : 0,
                vertical ? bounds.X : bounds.Y, .01, placement.ToString());
        }
    }
    [TestMethod]
    public void TopNavigationTabsBindSkipDisabledAndRetireMotion()
    {
        using var f = new InputRasterFixture(); using var page = new RenderSampleAntTabs { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint();
        var tabs = page.Tabs; var headers = SelectWalk(tabs).OfType<DrawingTabHeader>().ToArray(); Assert.AreEqual(3, headers.Length); Assert.IsFalse(headers[2].IsEnabled);
        Assert.AreEqual(46d, headers[0].MinHeight); Assert.AreEqual(0d, headers[0].BorderThickness);
        f.Click(headers[1]); f.Paint(); Assert.AreEqual(1, page.Model.SelectedIndex); Assert.AreEqual(1d, SelectWalk(headers[1]).OfType<AntDesignMenuSelectionIndicator>().Single().Reveal);
        f.Scene.OnKeyDown(new(Key.End)); Assert.AreEqual(1, tabs.SelectedIndex);
        page.Model.Pages[2].IsEnabled = true; f.Paint(); Assert.IsTrue(headers[2].IsEnabled); headers[1].Focus(); f.Scene.OnKeyDown(new(Key.End)); Assert.AreEqual(2, page.Model.SelectedIndex);
        page.Model.Pages[1].Title = "changed"; f.Paint(); Assert.IsTrue(SelectWalk(headers[1]).OfType<DrawingTextBlock>().Any(t => t.Text == "changed"));
        f.Scene.IsReducedMotionPreferred = false; page.Model.SelectedIndex = 0; f.Paint(); Assert.IsTrue(SelectWalk(headers[0]).OfType<AntDesignMenuSelectionIndicator>().Single().Reveal < 1);
        f.Scene.AnimationsEnabled = false; Assert.AreEqual(1d, SelectWalk(headers[0]).OfType<AntDesignMenuSelectionIndicator>().Single().Reveal);
        tabs.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint(); Assert.IsTrue(headers[0].LayoutRect.X > headers[1].LayoutRect.X);
        var old = tabs.TemplateRoot!; tabs.Theme = null; tabs.Template = new DrawingControlTemplate(_ => new DrawingTabStripPresenter(), c => c.RegisterName("PART_TabStrip", c.Root)); f.Paint(); Assert.IsTrue(old.IsDisposed); tabs.Select(1); Assert.AreEqual(1, page.Model.SelectedIndex);
    }
    [TestMethod]
    public void PickerDraftConfirmationFormatsDisabledValuesAndThemeIndependence()
    {
        using var f = new InputRasterFixture(); using var root = new DrawingStack { Margin = new Thickness(24), Spacing = 12 }; f.Scene.Children.Add(root);
        using var date = new DrawingDatePicker { Width = 280, SelectedDate = new DateTime(2026,10,5), NeedConfirm = true }; root.Children.Add(date); f.Paint();
        date.IsDropDownOpen = true; f.Paint(); Assert.IsFalse(CalendarAssist.GetIsFullscreen(date.Calendar)); Assert.IsTrue(date.Calendar.LayoutRect.Height is > 200 and < 400); Assert.IsTrue(SelectWalk(date.Calendar).OfType<DrawingCalendarDayButton>().All(day => day.LayoutRect.Width > 20 && day.LayoutRect.Height > 20));
        date.Calendar.SelectDate(new DateTime(2026,10,15)); Assert.AreEqual(new DateTime(2026,10,5), date.SelectedDate); Assert.AreEqual(new DateTime(2026,10,15), date.PendingDate); Assert.IsTrue(date.Confirm()); Assert.AreEqual(new DateTime(2026,10,15), date.SelectedDate);
        date.NeedConfirm = false; date.IsDropDownOpen = true; f.Paint(); date.Calendar.SelectDate(new DateTime(2026,10,20)); Assert.AreEqual(new DateTime(2026,10,20), date.SelectedDate); Assert.IsFalse(date.IsDropDownOpen);
        date.DisabledDate = d => d.Day == 21; Assert.IsFalse(date.Calendar.SelectDate(new DateTime(2026,10,21)));
        foreach (var (kind, text) in new[] { (DrawingDatePickerKind.Month,"2026-03"), (DrawingDatePickerKind.Year,"2027"), (DrawingDatePickerKind.Quarter,"2026-Q2"), (DrawingDatePickerKind.Week,"2026-W20") })
        { date.PickerKind = kind; date.Text = text; Assert.IsTrue(date.CommitText(), text); Assert.AreEqual(text, date.Text); }
        date.SelectedDate = new DateTime(2026,10,5); PickerAssist.SetSize(date, InputSize.Large); PickerAssist.SetVariant(date, InputVariant.Underlined); f.Paint(); Assert.AreEqual(40d, date.Height); Assert.AreEqual(new CornerRadius(0), date.CornerRadius);
        Assert.IsTrue(date.Clear()); Assert.IsNull(date.SelectedDate);
        using var time = new DrawingTimePicker { Width = 240, UseSeconds = true, SelectedTime = new TimeSpan(13,30,0), MinuteIncrement = 5, SecondIncrement = 10 }; root.Children.Add(time); time.IsDropDownOpen = true; f.Paint();
        var panel = SelectWalk(time.DropDownPopup).OfType<DrawingTimePickerPresenter>().Single();
        var hour = panel.TemplateNameScope!.Get<DrawingListBox>("PART_Hour"); var minute = panel.TemplateNameScope.Get<DrawingListBox>("PART_Minute");
        var selectedHour = SelectWalk(hour).OfType<DrawingListBoxItem>().Single(item => item.ItemIndex == hour.SelectedIndex);
        var selectedBounds = DrawingSemanticTree.GetBounds(f.Scene, selectedHour)!.Value; var columnBounds = DrawingSemanticTree.GetBounds(f.Scene, hour)!.Value;
        Assert.IsTrue(selectedBounds.Top >= columnBounds.Top - 1 && selectedBounds.Bottom <= columnBounds.Bottom + 1, "Selected time must be visible after initial popup layout"); Assert.IsTrue(hour.LayoutRect.Width > 40 && hour.LayoutRect.Height > 200); Assert.IsTrue(time.DropDownPopup.LayoutRect.Width < 300); Assert.AreEqual(24, hour.SemanticItemCount); Assert.AreEqual(12, minute.SemanticItemCount); hour.Select(15); minute.Select(9); f.Paint(); Assert.AreEqual(new TimeSpan(13,30,0), time.SelectedTime); Assert.AreEqual(new TimeSpan(15,45,0), time.PendingTime);
        Assert.IsTrue(time.Confirm()); Assert.AreEqual(new TimeSpan(15,45,0), time.SelectedTime);
        time.DisabledHours = h => h == 16; time.Text = "16:30:00"; Assert.IsFalse(time.CommitText()); time.IsDropDownOpen = true; f.Paint(); Assert.IsFalse(hour.IsItemEnabled(16));
        time.ClockIdentifier = "12HourClock"; f.Paint(); Assert.AreEqual(12, hour.SemanticItemCount);
        time.NeedConfirm = false; time.PendingTime = new TimeSpan(12,15,0); Assert.AreEqual(new TimeSpan(12,15,0), time.SelectedTime);
        time.IsDropDownOpen = false; f.Scene.AnimationsEnabled = false; time.IsDropDownOpen = true; f.Paint(); Assert.IsTrue(time.DropDownPopup.IsOpen); Assert.IsTrue(time.Clear()); Assert.IsNull(time.SelectedTime);
        var old = date.TemplateRoot!; date.Theme = null; date.Template = new DrawingControlTemplate(_ => new DrawingTextBox(), c => c.RegisterName("PART_TextBox", c.Root)); f.Paint(); Assert.IsTrue(old.IsDisposed); date.PickerKind = DrawingDatePickerKind.Date; date.Text = "2026-11-02"; Assert.IsTrue(date.CommitText());
    }
    [TestMethod]
    public void PaginationSimpleJumpCompactAndAutoCompleteEmptyCandidates()
    {
        using var f = new InputRasterFixture(); using var root = new DrawingStack { Margin = new Thickness(24), Spacing = 12 }; f.Scene.Children.Add(root);
        using var pager = new DrawingPagination { TotalItems = 10000, IsSimple = true }; root.Children.Add(pager); f.Paint(); Assert.IsTrue(pager.ShowSizeChanger); Assert.IsTrue(pager.LayoutRect.Height < 80, "Simple pagination belongs in a compact navigation row");
        var simple = pager.TemplateNameScope!.Get<DrawingNumericUpDown>("PART_SimplePage"); simple.Text = "18"; simple.Focus(); f.Scene.OnKeyDown(new(Key.Enter)); f.Paint(); Assert.AreEqual(18, pager.CurrentPage);
        pager.IsSimple = false; pager.ShowLessItems = true; PaginationAssist.SetIsSmall(pager, true); f.Paint(); var pages = SelectWalk(pager).OfType<DrawingPaginationPageButton>().Where(p => p.IsVisible).ToArray(); Assert.IsTrue(pages.Length <= 7); Assert.IsTrue(pages.All(p => p.Height == 24));
        pager.TotalItems = 30; f.Paint(); Assert.IsFalse(pager.ShowSizeChanger); pager.ShowSizeChanger = true; f.Paint(); Assert.IsTrue(pager.ShowSizeChanger);
        Assert.IsFalse(pager.NavigateCommand.CanExecute(null)); pager.ChangePageSizeCommand.Execute(30); Assert.AreEqual(30, pager.PageSize); pager.PageSize = 10;
        pager.CurrentPage = 1; pager.FlowDirection = DrawingFlowDirection.RightToLeft; pager.Focus(); f.Scene.OnKeyDown(new(Key.Left)); Assert.AreEqual(2, pager.CurrentPage);
        using var auto = new DrawingAutoCompleteBox { Width = 300, ItemsSource = new[] { "alpha", "alpine", "beta" } }; SelectAssist.SetAllowClear(auto, true); root.Children.Add(auto); f.Paint();
        Assert.IsFalse(auto.TemplateNameScope!.Get<AntDesignInputGlyph>("PART_Arrow").IsVisible);
        auto.Text = "al"; auto.IsDropDownOpen = true; f.Paint(); Assert.IsTrue(auto.DropDownPopup.IsOpen); Assert.AreEqual(2, auto.Suggestions.Count);
        auto.Text = "unlisted"; f.Paint(); Assert.AreEqual("unlisted", auto.Text); Assert.AreEqual(-1, auto.SelectedIndex); Assert.IsFalse(auto.DropDownPopup.IsOpen); auto.IsDropDownOpen = true; f.Paint(); Assert.IsFalse(auto.DropDownPopup.IsOpen);
        Assert.IsTrue(auto.Clear()); Assert.AreEqual("", auto.Text);
    }
    public static void RenderNavigationPickerGallery(string folder)
    {
        Directory.CreateDirectory(folder); using var f = new InputRasterFixture();
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            f.Scene.RequestedThemeVariant = theme;
            foreach (var section in new[] {0,1,2})
            {
                using var page = new RenderSampleAntDateTime(section) { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint();
                if (section > 0) { var picker = page.Children.SelectMany(child => SelectWalk(child)).OfType<DrawingPickerBase>().First(); picker.IsDropDownOpen = true; f.Paint(); }
                f.Bitmap.Save(Path.Combine(folder,$"Pickers-{section}-{theme}.png"));
                for (var i = 0; i < 8; i++) f.Paint(); var memory = GC.GetTotalAllocatedBytes(true); var watch = Stopwatch.StartNew(); for(var i=0;i<30;i++) f.Paint(); watch.Stop();
                Console.WriteLine($"GDI {theme} section {section} 1100x1400 @125%: {watch.Elapsed.TotalMilliseconds/30:F2} ms/frame, {(GC.GetTotalAllocatedBytes(false)-memory)/30} B/frame"); f.Scene.Children.Remove(page);
            }
            using var menus = new RenderSampleAntMenus { Margin = new Thickness(24) }; f.Scene.Children.Add(menus); f.Paint();
            f.Bitmap.Save(Path.Combine(folder,$"Menu-{theme}.png"));
            var horizontal = menus.Children.OfType<DrawingMenu>().First(); Assert.IsTrue(horizontal.Items.OfType<DrawingMenuItem>().Any(item => item.IsInOverflow), "Bound VM rows must preserve natural widths when the strip shrinks"); horizontal.IsOverflowOpen = true; f.Paint(); f.Bitmap.Save(Path.Combine(folder,$"Menu-overflow-{theme}.png")); horizontal.Close();
            f.Scene.Children.Remove(menus);
            using var dropdowns = new RenderSampleAntDropdowns { Margin = new Thickness(24) }; f.Scene.Children.Add(dropdowns); f.Paint();
            var dropdownButton = SelectWalk(dropdowns).OfType<DrawingButton>().First(button => Equals(button.Content, "右对齐与箭头"));
            ((DrawingMenuFlyout)dropdownButton.Flyout!).ShowAt(dropdownButton); f.Paint(); f.Bitmap.Save(Path.Combine(folder,$"Dropdown-{theme}.png")); f.Scene.Children.Remove(dropdowns);
            using var pager = new RenderSamplePagination { Margin = new Thickness(24) }; f.Scene.Children.Add(pager); f.Paint(); f.Bitmap.Save(Path.Combine(folder,$"Pagination-{theme}.png")); f.Scene.Children.Remove(pager);
            using var tabs = new RenderSampleAntTabs { Margin = new Thickness(24) }; f.Scene.Children.Add(tabs); f.Paint(); f.Bitmap.Save(Path.Combine(folder,$"Tabs-{theme}.png")); f.Scene.Children.Remove(tabs);
        }
    }
}
