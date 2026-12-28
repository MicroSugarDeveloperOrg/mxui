using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using System.Collections.ObjectModel;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingMenuContractTests
{
    [TestMethod]
    public void AntDesignInlineNavigationFollowsThemeAndKeepsAnExplicitLightScheme()
    {
        using var scene = new DrawingScene { RequestedThemeVariant = ThemeVariant.Light };
        using var menu = new DrawingMenu { Mode = DrawingMenuMode.Inline, IsNavigationEnabled = true, SelectedKey = "page" };
        using var group = new DrawingMenuItem { IsGroupHeader = true, Header = "Group" };
        using var page = new DrawingMenuItem { Key = "page", Header = "Page" };
        group.Items.Add(page);
        menu.Items.Add(group);
        using var styles = AntDesignStyles.Attach(scene);
        scene.Children.Add(menu);
        scene.Arrange(new Rect(0, 0, 480, 360));
        scene.OnLoaded();

        var lightSelection = new SolidColorBrush(Color.FromArgb(255, 9, 88, 217));
        var lightGroup = new SolidColorBrush(Color.FromArgb(166, 0, 0, 0));
        Assert.AreEqual(lightSelection, page.Foreground);
        Assert.AreEqual(lightGroup, group.Foreground);

        scene.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(Brushes.White, page.Foreground);
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(115, 255, 255, 255)), group.Foreground);

        MenuAssist.SetColorScheme(menu, MenuColorScheme.Light);
        Assert.AreEqual(lightSelection, page.Foreground);
        Assert.AreEqual(lightGroup, group.Foreground);

        MenuAssist.SetColorScheme(menu, MenuColorScheme.Auto);
        scene.RequestedThemeVariant = ThemeVariant.Light;
        Assert.AreEqual(lightSelection, page.Foreground);
        Assert.AreEqual(lightGroup, group.Foreground);
    }

    [TestMethod]
    public void HiddenBranchesRetainHiddenRowsWithoutExposingVisibleDescendants()
    {
        using var menu = new DrawingMenu { Mode = DrawingMenuMode.Inline };
        using var group = new DrawingMenuItem { IsGroupHeader = true };
        using var row = new DrawingMenuItem { Header = "row" };
        group.Items.Add(row); menu.Items.Add(group);
        using var context = new DrawingMenuPresentationContext(menu.Items, Orientation.Vertical, menu);
        Assert.IsTrue(context.Items.Contains(row));
        Assert.IsTrue(row.Focusable);
        Assert.IsTrue(row.IsSemanticVisible);
        group.IsVisible = false;
        Assert.IsFalse(context.Items.Contains(row), "A visible child of a hidden group must remain unpresented.");
        Assert.IsFalse(row.Focusable);
        Assert.IsFalse(row.IsSemanticVisible);
        row.IsVisible = false;
        Assert.IsTrue(context.Items.Contains(row), "An invisible row can retain its visual lease without exposing input or ink.");
        group.IsVisible = true; row.IsVisible = true;
        Assert.IsTrue(context.Items.Contains(row));
        Assert.IsTrue(row.Focusable);
        Assert.IsTrue(row.IsSemanticVisible);

        group.IsVisible = false;
        row.Focusable = false;
        row.IsSemanticVisible = false;
        group.IsVisible = true;
        Assert.IsFalse(row.Focusable);
        Assert.IsFalse(row.IsSemanticVisible);
    }

    [TestMethod]
    public void InlineVisibilityPublishesOnlyWhenRowsEnterOrLeaveThePresentation()
    {
        using var menu = new DrawingMenu { Mode = DrawingMenuMode.Inline, IsNavigationEnabled = true, SelectedKey = "order" };
        using var group = new DrawingMenuItem { IsGroupHeader = true };
        using var order = new DrawingMenuItem { Key = "order" };
        using var sibling = new DrawingMenuItem { Key = "other" };
        group.Items.Add(order);
        group.Items.Add(sibling);
        menu.Items.Add(group);
        using var context = new DrawingMenuPresentationContext(menu.Items, Orientation.Vertical, menu);
        var initialItems = context.Items;
        var changes = 0;
        context.Changed += (_, _) => changes++;

        order.IsVisible = false;
        sibling.IsVisible = false;
        group.IsVisible = false;
        Assert.AreSame(initialItems, context.Items);
        Assert.AreEqual(0, changes);
        Assert.IsTrue(order.IsNavigationSelected);

        order.IsVisible = true;
        Assert.AreEqual(1, changes);
        Assert.IsFalse(context.Items.Contains(order));
        Assert.IsFalse(order.IsSemanticVisible);

        group.IsVisible = true;
        Assert.AreEqual(2, changes);
        Assert.IsTrue(context.Items.Contains(order));
        Assert.IsTrue(order.IsSemanticVisible);
    }

    [TestMethod]
    public void ClosedLogicalMenuChildrenDoNotBuildChromeUntilPresented()
    {
        using var scene = new DrawingScene(null); using var menu = new DrawingMenu(); using var before = new DrawingButton();
        using var top = Item("File"); using var child = Item("Run"); using var nested = Item("Nested");
        child.Items.Add(nested); top.Items.Add(child); menu.Items.Add(top);
        using var styles = AntDesignStyles.Attach(scene); Mount(scene, menu, before);
        Assert.IsNotNull(child.Template); Assert.IsNull(child.TemplateRoot);
        Assert.IsNull(nested.TemplateRoot); Assert.IsNotNull(top.TemplateRoot);
        top.OpenSubMenu();
        Assert.IsNotNull(child.TemplateRoot); Assert.IsNull(nested.TemplateRoot);
        var retained = child.TemplateRoot;
        top.CloseSubMenu(); top.OpenSubMenu();
        Assert.AreSame(retained, child.TemplateRoot);
        child.OpenSubMenu(); Assert.IsNotNull(nested.TemplateRoot);
        top.CloseSubMenu();
        Assert.IsFalse(child.IsDisposed); Assert.AreSame(top, child.LogicalParent);
    }

    private static DrawingMenuItem Item(string header) => new() { Header = header, MinWidth = 90 };
    private static void Mount(DrawingScene scene, DrawingMenu menu, DrawingButton before)
    {
        scene.Children.Add(before); scene.Children.Add(menu);
        scene.Arrange(new Rect(0, 0, 480, 360)); before.Arrange(new Rect(0, 100, 180, 40)); menu.Arrange(new Rect(0, 0, 400, 40));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); before.Focus();
    }
    [TestMethod]
    public void MenuNodesHaveOneLogicalOwnerAndAreBorrowedAcrossTemplateRemoval()
    {
        using var menu = new DrawingMenu(); using var other = new DrawingMenu(); using var item = Item("File");
        menu.Items.Add(item); Assert.AreSame(menu, item.LogicalParent);
        Assert.Throws<InvalidOperationException>(() => other.Items.Add(item));
        using var styles = AntDesignStyles.Attach(menu);
        Assert.IsNotNull(item.VisualParent); menu.Template = null;
        Assert.IsNull(item.VisualParent); Assert.IsFalse(item.IsDisposed); Assert.AreSame(menu, item.LogicalParent);
        menu.Dispose(); Assert.IsFalse(item.IsDisposed); Assert.IsNull(item.LogicalParent);
    }
    [TestMethod]
    public void F10EntersMenuDownSkipsDisabledAndEscapeReturnsToPriorFocus()
    {
        using var scene = new DrawingScene(null); using var menu = new DrawingMenu(); using var before = new DrawingButton();
        using var top = Item("_File"); using var disabled = Item("Disabled"); disabled.IsEnabled = false;
        using var action = Item("_New"); top.Items.Add(disabled); top.Items.Add(action); menu.Items.Add(top);
        using var styles = AntDesignStyles.Attach(scene); Mount(scene, menu, before);
        scene.OnKeyDown(new(Key.F10)); Assert.AreSame(top, scene.FocusedElement);
        scene.OnKeyDown(new(Key.Down)); Assert.IsTrue(top.IsSubMenuOpen); Assert.AreSame(action, scene.FocusedElement);
        scene.OnKeyDown(new(Key.Escape)); Assert.IsFalse(top.IsSubMenuOpen); Assert.AreSame(top, scene.FocusedElement);
        scene.OnKeyUp(new(Key.Escape));
        scene.OnKeyDown(new(Key.Escape)); Assert.AreSame(before, scene.FocusedElement);
    }
    [TestMethod]
    [DataRow(DrawingMenuMode.Horizontal)]
    [DataRow(DrawingMenuMode.Vertical)]
    [DataRow(DrawingMenuMode.Inline)]
    public void ExplicitF10MenuSessionCanEscapeBackToItsPriorFocusInEveryMode(DrawingMenuMode mode)
    {
        using var scene = new DrawingScene(null); using var menu = new DrawingMenu { Mode = mode };
        using var before = new DrawingButton(); using var page = Item("Page"); menu.Items.Add(page);
        using var styles = AntDesignStyles.Attach(scene); Mount(scene, menu, before);
        var activate = new KeyEventArgs(Key.F10); scene.OnKeyDown(activate); scene.OnKeyUp(new(Key.F10));
        Assert.IsTrue(activate.Handled); Assert.AreSame(page, scene.FocusedElement); Assert.IsFalse(page.IsSubMenuOpen);
        Assert.IsTrue(menu.HasKeyboardSession); Assert.AreSame(before, menu.PreviousFocus);
        var cancel = new KeyEventArgs(Key.Escape); scene.OnKeyDown(cancel); scene.OnKeyUp(new(Key.Escape));
        Assert.IsTrue(cancel.Handled); Assert.AreSame(before, scene.FocusedElement);
        Assert.IsFalse(menu.HasKeyboardSession); Assert.IsNull(menu.PreviousFocus);
        var later = new KeyEventArgs(Key.Escape); scene.OnKeyDown(later); Assert.IsFalse(later.Handled);
    }
    [TestMethod]
    public void MenuReentryWithoutExternalFocusReturnsToHeaderBeforeExecutingTheAction()
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var menu = new DrawingMenu(); using var top = Item("File"); using var action = Item("Run");
        top.Items.Add(action); menu.Items.Add(top); scene.Children.Add(menu);
        scene.Arrange(new Rect(0,0,1000,700)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        top.Focus(); top.OpenSubMenu(); Assert.AreSame(action,scene.FocusedElement);
        var invoked = 0;
        action.Click += (_,_) => { invoked++; Assert.AreSame(top,scene.FocusedElement); Assert.IsFalse(top.IsSubMenuOpen); };
        scene.OnKeyDown(new(Key.Return)); scene.OnKeyUp(new(Key.Return));
        Assert.AreEqual(1,invoked); Assert.AreSame(top,scene.FocusedElement);
        top.OpenSubMenu(); scene.OnKeyDown(new(Key.Escape)); scene.OnKeyUp(new(Key.Escape));
        Assert.AreSame(top,scene.FocusedElement); Assert.IsFalse(top.IsSubMenuOpen);
    }
    [TestMethod]
    public void ArrowNavigationKeepsRequestedNativeRowAfterSynchronousFocusRestore()
    {
        using var owner = new DrawingScene(null);
        using var popup = new DrawingScene(null) { NativePopupNavigationRoot = owner };
        using var file = Item("File");
        using var first = Item("New");
        using var next = Item("Export");
        using var presenter = new DrawingMenuPresenter();
        file.Items.Add(first);
        file.Items.Add(next);
        popup.Children.Add(presenter);
        presenter.Bind(file.Items);
        using var styles = AntDesignStyles.Attach(popup);
        popup.Arrange(new Rect(0, 0, 400, 300));
        popup.OnLoaded();
        popup.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(first.Focus());
        Assert.AreSame(first, popup.FocusedElement);
        popup.OnLostFocus(EventArgs.Empty);

        var activations = 0;
        popup.FocusRequested += (sender, _) =>
        {
            if (!ReferenceEquals(sender, popup)) return;
            activations++;
            Assert.IsTrue(popup.RestoreLogicalFocus(first));
            popup.OnGotFocus(EventArgs.Empty);
        };

        Assert.IsTrue(DrawingMenuNavigation.HandleKey(first, new(Key.Down)));
        Assert.AreEqual(1, activations);
        Assert.AreSame(next, popup.FocusedElement);
        Assert.IsTrue(next.IsFocused);
    }

    [TestMethod]
    public void CheckAndRadioItemsExecuteOnceAndGroupWithinTheirLogicalSiblings()
    {
        using var menu = new DrawingContextMenu(); using var check = Item("Wrap"); check.ToggleType = MenuItemToggleType.CheckBox;
        using var first = Item("Light"); first.ToggleType = MenuItemToggleType.Radio; first.GroupName = "palette";
        using var second = Item("Dark"); second.ToggleType = MenuItemToggleType.Radio; second.GroupName = "palette";
        using var unrelated = Item("Other"); unrelated.ToggleType = MenuItemToggleType.Radio; unrelated.GroupName = "other"; unrelated.IsChecked = true;
        menu.Items.Add(check); menu.Items.Add(first); menu.Items.Add(second); menu.Items.Add(unrelated);
        var clicks = 0; check.Click += (_, _) => clicks++;
        check.OnClick(); Assert.IsTrue(check.IsChecked); Assert.AreEqual(1, clicks);
        first.OnClick(); second.OnClick(); Assert.IsFalse(first.IsChecked); Assert.IsTrue(second.IsChecked); Assert.IsTrue(unrelated.IsChecked);
        check.IsEnabled = false; check.OnClick(); Assert.AreEqual(1, clicks);
    }
    [TestMethod]
    public void ClosedSubmenuHotKeyIsSceneScopedRepeatSafeAndRemovedWithNode()
    {
        using var scene = new DrawingScene(null); using var menu = new DrawingMenu(); using var before = new DrawingButton();
        using var top = Item("File"); using var action = Item("New"); action.HotKey = KeyGesture.Parse("Ctrl+N"); top.Items.Add(action); menu.Items.Add(top);
        using var styles = AntDesignStyles.Attach(scene); Mount(scene, menu, before);
        var clicks = 0; action.Click += (_, _) => clicks++;
        scene.OnKeyDown(new(Key.N, ModifierKeys.Ctrl)); Assert.AreEqual(1, clicks); Assert.IsFalse(top.IsSubMenuOpen);
        scene.OnKeyDown(new(Key.N, ModifierKeys.Ctrl, true)); Assert.AreEqual(1, clicks);
        top.Items.Remove(action); scene.OnKeyDown(new(Key.N, ModifierKeys.Ctrl)); Assert.AreEqual(1, clicks);
    }
    [TestMethod]
    public void ContextMenuClampsToSceneAndClosesEntireNestedChainBeforeAction()
    {
        using var scene = new DrawingScene(null); using var anchor = new DrawingButton(); using var context = new DrawingContextMenu();
        using var branch = Item("Nested"); using var leaf = Item("Run"); branch.Items.Add(leaf); context.Items.Add(branch); anchor.ContextMenu = context;
        scene.Children.Add(anchor); using var styles = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 360, 260)); anchor.Arrange(new Rect(250, 170, 100, 40)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(context.Open(anchor, new Point(90, 35))); scene.HitTest(Point.Zero);
        Assert.AreSame(anchor, context.PreviousFocus, "Context menu must preserve the pre-open focus.");
        Assert.IsTrue(context.LayoutRect.Right <= 360); Assert.IsTrue(context.LayoutRect.Bottom <= 260);
        scene.OnKeyDown(new(Key.Right)); Assert.IsTrue(branch.IsSubMenuOpen);
        Assert.AreSame(leaf, scene.FocusedElement, $"Nested leaf focus: focusable={leaf.Focusable}, enabled={leaf.IsInputEnabled}");
        var invoked = false; leaf.Click += (_, _) => { Assert.IsFalse(context.IsOpen); Assert.IsFalse(branch.IsSubMenuOpen); invoked = true; };
        leaf.OnClick(); Assert.IsTrue(invoked); Assert.AreSame(anchor, scene.FocusedElement);
    }
    [TestMethod]
    public void RemovingOpenBranchClosesItsPopupWithoutDisposingBorrowedChildren()
    {
        using var scene = new DrawingScene(null); using var menu = new DrawingMenu(); using var before = new DrawingButton();
        using var top = Item("File"); using var action = Item("Run"); top.Items.Add(action); menu.Items.Add(top);
        using var styles = AntDesignStyles.Attach(scene); Mount(scene, menu, before); top.OpenSubMenu();
        Assert.IsTrue(top.IsSubMenuOpen); menu.Items.Remove(top);
        Assert.IsFalse(top.IsSubMenuOpen); Assert.IsFalse(action.IsDisposed); Assert.IsNull(top.VisualParent); Assert.IsNull(top.LogicalParent);
    }
    [TestMethod]
    public void InputGestureIsNotAHotKeyAndGestureParsingDoesNotMergeCtrlAndCmd()
    {
        Assert.IsTrue(KeyGesture.Parse("Ctrl+Shift+F12").Matches(new(Key.F12, ModifierKeys.Ctrl | ModifierKeys.Shift)));
        Assert.IsFalse(KeyGesture.Parse("Ctrl+N").Matches(new(Key.N, ModifierKeys.Cmd)));
        Assert.Throws<FormatException>(() => KeyGesture.Parse("Ctrl+Ctrl+N"));
        Assert.Throws<FormatException>(() => KeyGesture.Parse("Mystery+N"));
        Assert.Throws<FormatException>(() => KeyGesture.Parse("F25"));
        using var item = Item("New"); item.InputGesture = "Ctrl+N"; Assert.IsNull(item.HotKey);
    }
    [TestMethod]
    public void LabelMnemonicFocusesTargetWithoutInvokingAButtonAndDisposedTargetClears()
    {
        using var scene = new DrawingScene(null); using var target = new DrawingButton(); using var label = new DrawingLabel { Content = "_Target", Target = target };
        scene.Children.Add(label); scene.Children.Add(target); using var styles = AntDesignStyles.Attach(scene);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var clicks = 0; target.Click += (_, _) => clicks++;
        Assert.IsTrue(scene.ProcessAccessKey("T")); Assert.AreSame(target, scene.FocusedElement); Assert.AreEqual(0, clicks);
        target.Dispose(); Assert.IsNull(label.Target); Assert.IsFalse(scene.ProcessAccessKey("T"));
    }
    [TestMethod]
    public void GeneratedMenuPageUsesStaticCommandAndTwoWayToggleBindings()
    {
        using var page = new RenderSampleMenus();
        var model = (RenderSampleMenuModel)page.DataContext!;
        var file = (DrawingMenuItem)page.MainMenu.Items[0]; var action = (DrawingMenuItem)file.Items[0];
        Assert.AreSame(model.NewCommand, action.Command); Assert.AreEqual(KeyGesture.Parse("Ctrl+N"), action.HotKey);
        var view = (DrawingMenuItem)page.MainMenu.Items[1]; var wrap = (DrawingMenuItem)view.Items[0];
        wrap.OnClick(); Assert.IsTrue(model.WrapText);
        Assert.AreSame(page.SearchInput, page.SearchLabel.Target);
    }
    [TestMethod]
    public void SourceMovePreservesContainersAndResetDisposesGeneratedNodes()
    {
        var first = new object(); var second = new object(); var source = new ObservableCollection<object> { first, second };
        using var menu = new DrawingMenu { ItemsSource = source };
        var a = (DrawingMenuItem)menu.Items[0]; var b = menu.Items[1]; a.IsChecked = true;
        source.Move(0, 1); Assert.AreSame(a, menu.Items[1]); Assert.AreSame(b, menu.Items[0]); Assert.IsTrue(a.IsChecked);
        source.Remove(first); Assert.IsTrue(a.IsDisposed); Assert.IsFalse(b.IsDisposed);
        source.Clear(); Assert.IsTrue(b.IsDisposed); Assert.AreEqual(0, menu.Items.Count);
    }
    [TestMethod]
    public void AModelNotificationOnlyRechecksItsOwnChildSource()
    {
        var first = new RenderSampleMenuNode("First"); var second = new RenderSampleMenuNode("Second");
        var reads = 0;
        var template = new DrawingTreeDataTemplate(data => Item(((RenderSampleMenuNode)data!).Caption),
            data => { reads++; return ((RenderSampleMenuNode)data!).Children; }, typeof(RenderSampleMenuNode));
        using var menu = new DrawingMenu { ItemTemplate = template, ItemsSource = new[] { first, second } };
        var retained = menu.Items.ToArray(); reads = 0;
        first.Caption = "Updated";
        Assert.AreEqual(1, reads, "Unchanged sibling models must not be re-read or re-subscribed for another row's property.");
        CollectionAssert.AreEqual(retained, menu.Items.ToArray());
    }
    [TestMethod]
    public void ExplicitSourceNodesAreBorrowedAndDisposedNodesAreNotReattached()
    {
        using var first = Item("First"); using var second = Item("Second");
        var source = new ObservableCollection<IDrawingElement> { first, second };
        using var menu = new DrawingMenu { ItemsSource = source };
        Assert.Throws<InvalidOperationException>(() => menu.Items.Clear());
        first.Dispose(); Assert.AreEqual(1, menu.Items.Count); menu.RefreshItems(); Assert.AreSame(second, menu.Items[0]);
        menu.ItemsSource = null; Assert.IsNull(second.LogicalParent); Assert.IsFalse(second.IsDisposed);
        menu.Items.Add(second); Assert.AreSame(menu, second.LogicalParent);
    }
    [TestMethod]
    public void ManagedCollectionNotificationsDoNotGrantSourceEditingAuthority()
    {
        var source = new ObservableCollection<object>(); using var menu = new DrawingMenu { ItemsSource = source };
        var checkedCallback = false;
        EventHandler callback = (_, _) => { checkedCallback = true; Assert.Throws<InvalidOperationException>(() => menu.Items.Clear()); };
        menu.Items.ContentsChanged += callback;
        source.Add(new object()); Assert.IsTrue(checkedCallback); Assert.AreEqual(1, menu.Items.Count);
        menu.Items.ContentsChanged -= callback;
    }
    [TestMethod]
    public void HierarchicalSourceTemplateTracksChildrenWithoutOpeningPopups()
    {
        var root = new RenderSampleMenuNode("Root"); root.Children.Add(new("Child"));
        var source = new ObservableCollection<RenderSampleMenuNode> { root };
        var template = new DrawingTreeDataTemplate(data => Item(((RenderSampleMenuNode)data!).Caption),
            data => ((RenderSampleMenuNode)data!).Children, typeof(RenderSampleMenuNode));
        using var menu = new DrawingMenu { ItemTemplate = template, ItemsSource = source };
        var container = (DrawingMenuItem)menu.Items[0]; Assert.IsTrue(container.HasSubMenu); Assert.AreEqual(1, container.Items.Count);
        var child = container.Items[0]; root.Children.Clear(); Assert.IsTrue(child.IsDisposed); Assert.IsFalse(container.HasSubMenu);
        root.Children.Add(new("Replacement")); Assert.AreEqual(1, container.Items.Count);
        menu.Dispose(); Assert.IsTrue(container.IsDisposed); Assert.AreEqual(1, root.Children.Count);
    }
    [TestMethod]
    public void GeneratedMenuTreeBindsHeadersCommandsAndObservableChildren()
    {
        using var page = new RenderSampleMenus(); var model = (RenderSampleMenuModel)page.DataContext!;
        var tools = (DrawingMenuItem)page.DataMenu.Items[0]; var action = (DrawingMenuItem)tools.Items[0];
        Assert.AreSame(model.NewCommand, action.Command); Assert.AreEqual("_Tools", tools.Header);
        model.Nodes[0].Caption = "Updated"; Assert.AreEqual("Updated", tools.Header);
        model.Nodes[0].Children.Add(new("Added")); Assert.AreEqual(3, tools.Items.Count);
        model.Nodes.Move(0, 1); Assert.AreSame(tools, page.DataMenu.Items[1]);
    }
    [TestMethod]
    public void MenuSourceRecoversAfterThrowingMembershipNotification()
    {
        var source = new ObservableCollection<object>(); using var menu = new DrawingMenu { ItemsSource = source };
        EventHandler callback = (_, _) => throw new InvalidOperationException("notification");
        menu.Items.ContentsChanged += callback;
        Assert.Throws<InvalidOperationException>(() => source.Add(new object()));
        Assert.AreEqual(1, menu.Items.Count); var committed = menu.Items[0]; Assert.AreSame(menu, committed.LogicalParent);
        menu.Items.ContentsChanged -= callback; menu.RefreshItems(); Assert.AreSame(committed, menu.Items[0]);
        source.Clear(); Assert.IsTrue(committed.IsDisposed);
    }
    [TestMethod]
    public void LongMenuTouchPanDisarmsClickAndWheelUsesSharedDirection()
    {
        using var presenter = new DrawingMenuPresenter(); using var first = new DrawingButton { Height = 40 };
        using var second = new DrawingButton { Height = 40 }; using var third = new DrawingButton { Height = 40 };
        presenter.Children.Add(first); presenter.Children.Add(second); presenter.Children.Add(third);
        presenter.Measure(120, 50); presenter.Arrange(new Rect(0, 0, 120, 50));
        var clicks = 0; first.Click += (_, _) => clicks++;
        DrawingInputRoutedEvents.RaisePointer(first, DrawingInputRoutedEvents.PointerPressed,
            new(PointerPhase.Pressed, PointerDeviceType.Touch) { PointerId = 7, X = 10, Y = 30 });
        DrawingInputRoutedEvents.RaisePointer(first, DrawingInputRoutedEvents.PointerMoved,
            new(PointerPhase.Moved, PointerDeviceType.Touch) { PointerId = 7, X = 10, Y = 10 });
        DrawingInputRoutedEvents.RaisePointer(first, DrawingInputRoutedEvents.PointerReleased,
            new(PointerPhase.Released, PointerDeviceType.Touch) { PointerId = 7, X = 10, Y = 10 });
        presenter.Arrange(new Rect(0, 0, 120, 50)); Assert.IsTrue(first.LayoutRect.Y < 0); Assert.AreEqual(0, clicks);
        var before = first.LayoutRect.Y;
        DrawingInputRoutedEvents.RaisePointer(second, DrawingInputRoutedEvents.PointerWheelChanged,
            new(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { DeltaY = -10 });
        presenter.Arrange(new Rect(0, 0, 120, 50)); Assert.IsTrue(first.LayoutRect.Y < before);
    }
    [TestMethod]
    public void RoutedPointerCoordinatesIncludeDisplayedChildTransform()
    {
        using var parent = new DrawingPanel(); using var child = new DrawingBorder { RenderTransform = MicroSugar.Mxui.Rendering.DrawingTransform.Translation(7, 9) };
        parent.Children.Add(child); child.Arrange(new Rect(10, 20, 100, 40)); Point? position = null;
        using var handler = DrawingTree.AddHandler(parent, DrawingInputRoutedEvents.PointerMoved, (_, args) => position = args.GetPosition(parent));
        DrawingInputRoutedEvents.RaisePointer(child, DrawingInputRoutedEvents.PointerMoved,
            new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 1, Y = 2 });
        Assert.AreEqual(new Point(18, 31), position);
    }
    [TestMethod]
    public void XamlIdentitySourceBindingsAreStaticAndRejectSourceWrites()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, []),
            ["DrawingLabel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingLabel", DrawingXamlContentKind.None, ["Target"]),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, [])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        { ["Target"] = new("global::MicroSugar.Mxui.DrawControls.DrawingLabel.TargetProperty", DrawingCssValueKind.Object, IsNullable: true) };
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingLabel Target="{Binding ElementName=input}" /><DrawingButton x:Name="input" />
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Example", "Identity", objects, properties);
        StringAssert.Contains(generated, "DrawingSourceReference.ElementName(\"input\"), static element => element, null");
        foreach (var mode in new[] { "TwoWay", "OneWayToSource" })
            Assert.Throws<FormatException>(() => DrawingXamlObjectCompiler.Compile(xaml.Replace("ElementName=input", "ElementName=input, Mode=" + mode),
                "Example", "InvalidIdentity", objects, properties));
        Assert.Throws<FormatException>(() => DrawingXamlObjectCompiler.Compile(xaml.Replace("ElementName=input", "Path=., Source={StaticResource input}"),
            "Example", "InvalidSource", objects, properties));
    }
    [TestMethod]
    public void LabelIdentityBindingTracksNameReplacementAndDisposal()
    {
        using var page = new RenderSampleMenus(); using var replacement = new DrawingTextBox();
        var scope = DrawingTree.GetNameScope(page)!;
        scope.Unregister("SearchInput", page.SearchInput); Assert.IsNull(page.SearchLabel.Target);
        scope.Register("SearchInput", replacement); Assert.AreSame(replacement, page.SearchLabel.Target);
        replacement.Dispose(); Assert.IsNull(page.SearchLabel.Target);
    }
    [TestMethod]
    public void GeneratedMenuContainerDoesNotDisposeBorrowedDescendantSourceNodes()
    {
        using var borrowed = Item("Borrowed child");
        var childSource = new ObservableCollection<IDrawingElement> { borrowed };
        var source = new ObservableCollection<object> { new object() };
        var template = new DrawingDataTemplate(_ => new DrawingMenuItem { Header = "Owned", ItemsSource = childSource });
        using var menu = new DrawingMenu { ItemTemplate = template, ItemsSource = source };
        var generated = (DrawingMenuItem)menu.Items[0]; Assert.AreSame(generated, borrowed.LogicalParent);
        source.Clear(); Assert.IsTrue(generated.IsDisposed); Assert.IsFalse(borrowed.IsDisposed); Assert.IsNull(borrowed.LogicalParent);
    }
    [TestMethod]
    public void ButtonHotKeySharesMenuRoutingAndHonorsVisibilityRepeatAndRemoval()
    {
        using var scene = new DrawingScene(null); using var button = new DrawingButton { HotKey = KeyGesture.Parse("Ctrl+Alt+N") };
        scene.Children.Add(button); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var clicks = 0; button.Click += (_, _) => clicks++;
        scene.OnKeyDown(new(Key.N, ModifierKeys.Ctrl | ModifierKeys.Alt)); Assert.AreEqual(1, clicks);
        scene.OnKeyDown(new(Key.N, ModifierKeys.Ctrl | ModifierKeys.Alt, true)); Assert.AreEqual(1, clicks);
        button.IsVisible = false; scene.OnKeyDown(new(Key.N, ModifierKeys.Ctrl | ModifierKeys.Alt)); Assert.AreEqual(1, clicks);
        button.IsVisible = true; scene.Children.Remove(button); scene.OnKeyDown(new(Key.N, ModifierKeys.Ctrl | ModifierKeys.Alt)); Assert.AreEqual(1, clicks);
        button.HotKey = KeyGesture.Parse("N"); Assert.AreEqual(KeyGesture.Parse("Ctrl+Alt+N"), button.HotKey);
    }
    [TestMethod]
    public void CyclicMenuDataIsBoundedByTheLogicalDepthBudget()
    {
        var data = new RenderSampleMenuNode("Cycle"); data.Children.Add(data); var created = 0;
        var template = new DrawingTreeDataTemplate(_ => { created++; return Item("Node"); },
            item => ((RenderSampleMenuNode)item!).Children, typeof(RenderSampleMenuNode));
        using var menu = new DrawingMenu { ItemTemplate = template }; Exception? failure = null;
        try { menu.ItemsSource = new[] { data }; } catch (Exception error) { failure = error; }
        Assert.IsNotNull(failure); Assert.IsTrue(created <= 65, "Cyclic sources must not recursively allocate without a bound.");
        menu.Dispose(); Assert.AreEqual(1, data.Children.Count);
    }
}
