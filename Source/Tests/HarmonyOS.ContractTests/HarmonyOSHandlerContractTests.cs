using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.HarmonyOS;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Hosting;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS.Tests;

[TestClass]
public sealed unsafe class HarmonyOSHandlerContractTests
{
    private static long _lastFileDialogRequestId;
    private static int _lastFileDialogMode;
    private static string? _lastFileDialogPayload;
    private static int _fileDialogReturnCode;

    private static long _lastMessageBoxRequestId;
    private static string? _lastMessageBoxPayload;
    private static int _messageBoxReturnCode;

    [TestInitialize]
    public void Init()
    {
        if (MxuiApplication.SharedApplication is null)
            ApplicationBuilder.UseMxuiApp<HarmonyOSBridgeContractTests.TestHarmonyOSApp>().UseHarmonyOS().Build();
        HarmonyOSContext.ResetForTests();
        HarmonyOSArkUI.Backend = null;
        OhosArkUINode.PostCleanUp = CleanUps.Enqueue;
        _lastFileDialogRequestId = 0;
        _lastFileDialogMode = -1;
        _lastFileDialogPayload = null;
        _fileDialogReturnCode = 0;
        _lastMessageBoxRequestId = 0;
        _lastMessageBoxPayload = null;
        _messageBoxReturnCode = 0;
    }

    [TestCleanup]
    public void Cleanup()
    {
        HarmonyOSAsyncRequests.CancelAll();
        HarmonyOSContext.ResetForTests();
        HarmonyOSArkUI.Backend = null;
    }

    [TestMethod]
    public void ViewHandlerProviderResolvesAllHarmonyOSHandlersInOrder()
    {
        var provider = new ViewHandlerProvider();
        Assert.IsInstanceOfType<ForeignWindowHostStubHandler>(provider.CreateViewHandler(typeof(IForeignWindowHost)));
        Assert.IsInstanceOfType<WindowHandler>(provider.CreateViewHandler(typeof(IWindow)));
        Assert.IsInstanceOfType<PopupHandler>(provider.CreateViewHandler(typeof(IPopup)));
        Assert.IsInstanceOfType<FileDialogHandler>(provider.CreateViewHandler(typeof(IFileDialog)));
        Assert.IsInstanceOfType<MessageBoxHandler>(provider.CreateViewHandler(typeof(IMessageBox)));
        Assert.IsInstanceOfType<ScrollViewerHandler>(provider.CreateViewHandler(typeof(IScrollViewer)));
        Assert.IsInstanceOfType<PanelHandler>(provider.CreateViewHandler(typeof(IPanel)));
        Assert.IsInstanceOfType<TextBlockHandler>(provider.CreateViewHandler(typeof(ITextBlock)));
        Assert.IsInstanceOfType<TextBoxHandler>(provider.CreateViewHandler(typeof(ITextBox)));
        Assert.IsInstanceOfType<NativeViewHostHandler>(provider.CreateViewHandler(typeof(INativeViewHost)));
        Assert.IsInstanceOfType<ImageHandler>(provider.CreateViewHandler(typeof(IImage)));
        Assert.IsInstanceOfType<ButtonHandler>(provider.CreateViewHandler(typeof(IButton)));
    }

    [TestMethod]
    public void PanelPreservesChildZOrderAndAppliesStyleSetters()
    {
        var parentHandler = new PanelHandler();
        var parentView = new TestPanel { Handler = parentHandler };
        parentHandler.SetVirtualView(parentView);

        var c1Handler = new ButtonHandler();
        var c1View = new TestButton { Handler = c1Handler };
        c1Handler.SetVirtualView(c1View);

        var c2Handler = new ButtonHandler();
        var c2View = new TestButton { Handler = c2Handler };
        c2Handler.SetVirtualView(c2View);

        var c3Handler = new ButtonHandler();
        var c3View = new TestButton { Handler = c3Handler };
        c3Handler.SetVirtualView(c3View);

        parentHandler.Invoke(LayoutCommands.Add, new LayoutChildChange(c1View, -1));
        parentHandler.Invoke(LayoutCommands.Add, new LayoutChildChange(c3View, -1));
        parentHandler.Invoke(LayoutCommands.Insert, new LayoutChildChange(c2View, 1));

        var container = parentHandler.PlatformView!.View!;
        Assert.AreEqual(3, container.Children.Count);
        Assert.AreSame(c1Handler.PlatformView!.View, container.Children[0]);
        Assert.AreSame(c2Handler.PlatformView!.View, container.Children[1]);
        Assert.AreSame(c3Handler.PlatformView!.View, container.Children[2]);

        parentHandler.SetBackground(new SolidColorBrush(Colors.Blue));
        parentHandler.SetBorder(new Thickness(2), new SolidColorBrush(Colors.Red), new CornerRadius(6));
        ((IClipBoundsSetter)parentHandler).SetClipToBounds(false);

        Assert.AreEqual(Colors.Blue, container.BackgroundColor);
        Assert.AreEqual(new Thickness(2), container.BorderThickness);
        Assert.AreEqual(Colors.Red, container.BorderColor);
        Assert.AreEqual(new CornerRadius(6), container.BorderCornerRadius);
        Assert.IsFalse(container.ClipToBounds);

        parentHandler.Invoke(LayoutCommands.Remove, new LayoutChildChange(c2View, 1));
        Assert.AreEqual(2, container.Children.Count);

        parentHandler.Invoke(LayoutCommands.Clear, null);
        Assert.AreEqual(0, container.Children.Count);
    }

    [TestMethod]
    public void RootFrameTranslatesSafeAreaWithoutDoubleDeductingSize()
    {
        var window = new HarmonyOSWindow(windowId: 7, widthPx: 1080, heightPx: 2400, density: 2.0);
        window.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(Left: 10, Top: 80, Right: 10, Bottom: 60, KeyboardBottom: 600));
        HarmonyOSContext.Windows.Register(window, makePrimary: true);

        var rootNode = new OhosArkUINode(OhosArkUINodeType.Stack) { IsRootContent = true, WindowId = 7 };
        var childNode = new OhosArkUINode(OhosArkUINodeType.Button) { WindowId = 7 };
        rootNode.AddChild(childNode);

        // Client size is already inset-adjusted: (1080/2 - 5 - 5) = 530, (2400/2 - 40 - 30) = 1130.
        MxuiPlatformCommands.ApplyFrame(rootNode, new Rect(0, 0, window.ClientWidth, window.ClientHeight));
        Assert.AreEqual(10, rootNode.LeftPx);
        Assert.AreEqual(80, rootNode.TopPx);
        Assert.AreEqual(1060, rootNode.WidthPx);
        Assert.AreEqual(2260, rootNode.HeightPx);

        // Non-root child must NOT receive safe-area translation.
        MxuiPlatformCommands.ApplyFrame(childNode, new Rect(10, 20, 100, 40));
        Assert.AreEqual(20, childNode.LeftPx);
        Assert.AreEqual(40, childNode.TopPx);
        Assert.AreEqual(200, childNode.WidthPx);
        Assert.AreEqual(80, childNode.HeightPx);
    }

    [TestMethod]
    [DataRow(1.9, 187)] // 186.2 pixels: 186 would put the last of seven 14 vp characters on a second line.
    [DataRow(3.25, 319)]
    [DataRow(2.0, 196)]
    [DataRow(1.0, 98)]
    public void TextNeverGetsLessThanItsMeasuredWidth(double density, int pixels)
    {
        var window = new HarmonyOSWindow(windowId: 7, widthPx: 3000, heightPx: 2000, density: density);
        HarmonyOSContext.Windows.Register(window, makePrimary: true);
        var text = new OhosArkUINode(OhosArkUINodeType.Text) { WindowId = 7 };
        var other = new OhosArkUINode(OhosArkUINodeType.Button) { WindowId = 7 };

        MxuiPlatformCommands.ApplyFrame(text, new Rect(0, 0, 98, 20));
        MxuiPlatformCommands.ApplyFrame(other, new Rect(0, 0, 98, 20));

        Assert.AreEqual(pixels, text.WidthPx);
        Assert.AreEqual((int)Math.Round(98 * density), other.WidthPx);
        MxuiPlatformCommands.ApplyFrame(text, new Rect(0, 0, 0, 0));
        Assert.AreEqual(0, text.WidthPx);
    }

    [TestMethod]
    public void WindowCapabilitiesEnvironmentAndDensityReportHarmonyOSFacts()
    {
        var window = new HarmonyOSWindow(windowId: 11, widthPx: 1200, heightPx: 2400, density: 3.0);
        window.UpdateAvoidArea(new HarmonyOSAvoidAreaPx(0, 90, 0, 60, KeyboardBottom: 750));
        HarmonyOSContext.Windows.Register(window, makePrimary: true);

        var handler = new WindowHandler();
        var view = new TestWindow { Handler = handler };
        handler.SetVirtualView(view);

        var capsReq = new WindowCapabilitiesRequest();
        handler.Invoke(WindowCapabilitiesRequest.Command, capsReq);
        Assert.AreEqual("HarmonyOS", capsReq.Result.Platform);
        Assert.IsTrue(capsReq.Result.Supports(WindowFeatures.FullScreen));
        Assert.IsFalse(capsReq.Result.Supports(WindowFeatures.ShapeRegion));

        var envReq = new WindowEnvironmentRequest();
        handler.Invoke(WindowEnvironmentRequest.Command, envReq);
        Assert.AreEqual(new Rect(0, 0, 400, 800), envReq.Result.WindowBounds);
        Assert.AreEqual(new Thickness(0, 30, 0, 20), envReq.Result.SafeAreaInsets);
        Assert.AreEqual(new Rect(0, 30, 400, 750), envReq.Result.ContentBounds);
        Assert.AreEqual(true, envReq.Result.IsInputPaneVisible);
        Assert.AreEqual(new Rect(0, 550, 400, 250), envReq.Result.InputPaneOcclusion);

        var densityReq = new DisplayDensityRequest();
        handler.Invoke(nameof(IWindow.GetDisplayDensity), densityReq);
        Assert.AreEqual(3.0f, densityReq.Result);
    }

    [TestMethod]
    public void TextBoxSuppressesEchoNotificationsAndReportsImeState()
    {
        var handler = new TextBoxHandler();
        var box = new TestTextBox { Handler = handler, Text = "hello" };
        handler.SetVirtualView(box);

        // Echo of current text must be suppressed.
        handler.RaiseNativeTextChanged("hello");
        Assert.AreEqual(0, box.TextChangedCount);

        // Genuine change propagates once and updates node.
        handler.RaiseNativeTextChanged("world");
        Assert.AreEqual(1, box.TextChangedCount);
        Assert.AreEqual("world", box.Text);
        Assert.AreEqual("world", handler.PlatformView!.View!.Text);

        handler.SetCompositionState(true);
        Assert.IsTrue(handler.IsComposing);
        Assert.AreEqual(SoftKeyboardResult.Unsupported, handler.SetSoftKeyboardVisible(true));
    }

    [TestMethod]
    public void PopupLightDismissReportsOnClosedAndHonorsStaysOpen()
    {
        var handler = new PopupHandler();
        var host = new OhosArkUINode(OhosArkUINodeType.Stack) { IsRootContent = true };
        var popup = new TestPopup { Handler = handler, StaysOpen = false, PlacementTarget = new TestPanel { Handler = new NodeViewHandler(host) } };
        handler.SetVirtualView(popup);

        handler.Invoke(PopupCommands.Open, null);
        Assert.IsTrue(popup.IsOpen);
        Assert.IsTrue(handler.IsNativeOpen);

        Assert.IsTrue(handler.NotifyHostDismissSignal());
        Assert.IsFalse(popup.IsOpen);
        Assert.IsFalse(handler.IsNativeOpen);
        Assert.AreEqual(1, popup.ClosedCount);

        popup.StaysOpen = true;
        handler.Invoke(PopupCommands.Open, null);
        Assert.IsFalse(handler.NotifyHostDismissSignal());
        Assert.IsTrue(popup.IsOpen);
    }

    [TestMethod]
    public void PopupReportsSupportedMountsAboveRootAndBackdropDismisses()
    {
        var host = new OhosArkUINode(OhosArkUINodeType.Stack) { IsRootContent = true };
        host.SetFrame(new Rect(0, 0, 400, 800), 0, 0, 400, 800);
        var target = new TestPanel { Handler = new NodeViewHandler(host) };
        var childNode = new OhosArkUINode(OhosArkUINodeType.Stack);
        var child = new TestPanel { Handler = new NodeViewHandler(childNode) };
        var handler = new PopupHandler();
        var popup = new TestPopup
        {
            Handler = handler,
            PlacementTarget = target,
            Child = child,
            Placement = PopupPlacement.Bottom,
            Width = 200,
            Height = 120,
            StaysOpen = false,
        };
        handler.SetVirtualView(popup);

        var support = new PopupSupportRequest();
        Assert.IsTrue(handler.Invoke(nameof(IPopup.IsPopupSupported), support));
        Assert.IsTrue(support.Result);

        handler.Invoke(PopupCommands.Open, null);
        Assert.IsTrue(popup.IsOpen);
        Assert.AreSame(host, handler.MountedHostRoot);
        Assert.IsNotNull(handler.DismissBackdrop);
        Assert.IsTrue(handler.PlatformView!.View!.ZIndex > handler.DismissBackdrop!.ZIndex);
        Assert.IsTrue(handler.DismissBackdrop.ZIndex >= 10000);

        // Repeat Open repositions without firing Opened twice.
        int openedCount = popup.OpenedCount;
        popup.HorizontalOffset = 20;
        handler.Invoke(PopupCommands.Open, null);
        Assert.AreEqual(openedCount, popup.OpenedCount);
        Assert.AreEqual(20, handler.PlatformView.View.LastLogicalFrame.X, 0.01);

        // Outside tap dismisses when StaysOpen == false.
        handler.DismissBackdrop.RaiseNativeClicked();
        Assert.IsFalse(popup.IsOpen);
        Assert.IsNull(handler.MountedHostRoot);
        Assert.IsNull(handler.DismissBackdrop);
        Assert.AreEqual(0, host.Children.Count);

        // StaysOpen == true skips backdrop installation.
        popup.StaysOpen = true;
        handler.Invoke(PopupCommands.Open, null);
        Assert.IsTrue(popup.IsOpen);
        Assert.IsNull(handler.DismissBackdrop);
        Assert.AreEqual(1, host.Children.Count);

        handler.Invoke(PopupCommands.Close, null);
        Assert.AreEqual(0, host.Children.Count);
    }

    private static OhosArkUINode RootNode(long window = 0)
    {
        var root = new OhosArkUINode(OhosArkUINodeType.Stack) { IsRootContent = true, WindowId = window };
        root.SetFrame(new Rect(0, 0, 400, 800), 0, 0, 400, 800);
        return root;
    }

    private static Popup NativePopup(OhosArkUINode? target, bool staysOpen = false)
    {
        var popup = new Popup { Width = 100, Height = 60, StaysOpen = staysOpen };
        if (target is not null) popup.PlacementTarget = new TestPanel { Handler = new NodeViewHandler(target) };
        var handler = new PopupHandler();
        popup.Handler = handler;
        handler.SetVirtualView(popup);
        return popup;
    }

    [TestMethod]
    public void PopupWithoutAPlaceOnScreenStaysClosedAndCanOpenLater()
    {
        // The anchor exists, but its page is not in a window.
        var page = new OhosArkUINode(OhosArkUINodeType.Stack);
        var anchor = new OhosArkUINode(OhosArkUINodeType.Button);
        page.AddChild(anchor);
        var popup = NativePopup(anchor);
        int opened = 0, closed = 0;
        popup.Opened += (_, _) => opened++;
        popup.Closed += (_, _) => closed++;

        popup.Open();
        Assert.IsFalse(popup.IsOpen, "Nothing is on screen.");
        Assert.AreEqual(1, page.Children.Count);

        RootNode().AddChild(page);
        popup.Open();
        Assert.IsTrue(popup.IsOpen);
        Assert.AreEqual(1, opened);

        // The anchor leaves while the popup is open.
        page.Parent!.RemoveChild(page);
        popup.Handler!.Invoke(PopupCommands.Open, null);
        Assert.IsFalse(popup.IsOpen);
        Assert.AreEqual(1, closed);
    }

    [TestMethod]
    public void PopupWithoutATargetOpensInTheMiddleOfTheWindowInUse()
    {
        HarmonyOSContext.Windows.Clear();
        try
        {
            var popup = NativePopup(null);
            popup.Open();
            Assert.IsFalse(popup.IsOpen, "There is no window.");

            var root = RootNode(7);
            var window = new HarmonyOSWindow(7, 1, 400, 800, 1) { ContentRoot = root };
            HarmonyOSContext.Windows.Register(window, makePrimary: true);
            popup.Open();
            Assert.IsTrue(popup.IsOpen);
            Assert.AreEqual(new Rect(150, 370, 100, 60), ((PopupHandler)popup.Handler!).PlatformView!.View!.LastLogicalFrame);
        }
        finally { HarmonyOSContext.Windows.Clear(); }
    }

    [TestMethod]
    public void BackAndWindowFocusLossCloseOnlyLightDismissPopups()
    {
        HarmonyOSContext.Windows.Clear();
        try
        {
            var root = RootNode(7);
            var window = new HarmonyOSWindow(7, 1, 400, 800, 1);
            HarmonyOSContext.Windows.Register(window, makePrimary: true);
            window.SetVisible(true);
            window.SetFocused(true);
            int back = 0;
            window.BackHandler = () => { back++; return true; };

            var dialog = NativePopup(root, staysOpen: true);
            var menu = NativePopup(root);
            var submenu = NativePopup(root);
            dialog.Open(); menu.Open(); submenu.Open();

            Assert.IsTrue(window.RequestBack());
            Assert.IsFalse(submenu.IsOpen);
            Assert.IsTrue(menu.IsOpen, "Back closes one level.");
            Assert.IsTrue(window.RequestBack());
            Assert.IsFalse(menu.IsOpen);
            Assert.AreEqual(0, back);
            Assert.IsTrue(window.RequestBack());
            Assert.IsTrue(dialog.IsOpen, "The application decides about a popup that stays open.");
            Assert.AreEqual(1, back);

            menu.Open(); submenu.Open();
            window.SetFocused(false);
            Assert.IsFalse(menu.IsOpen || submenu.IsOpen);
            Assert.IsTrue(dialog.IsOpen);
            dialog.Close();
            Assert.AreEqual(0, window.Popups.Count);
            Assert.AreEqual(0, root.Children.Count);
        }
        finally { HarmonyOSContext.Windows.Clear(); }
    }

    [TestMethod]
    public void PopupReportsItsFirstPlacementAndFollowsAScrolledAnchor()
    {
        var root = RootNode();
        var scroll = new OhosArkUINode(OhosArkUINodeType.Scroll);
        scroll.SetFrame(new Rect(10, 20, 300, 300), 10, 20, 300, 300);
        var anchor = new OhosArkUINode(OhosArkUINodeType.Button);
        anchor.SetFrame(new Rect(0, 500, 80, 30), 0, 500, 80, 30);
        root.AddChild(scroll); scroll.AddChild(anchor);
        scroll.SetScrollOffsetPx(0, 400);

        var handler = new PopupHandler();
        var popup = new FeedbackPopup
        {
            Handler = handler, Width = 100, Height = 60, Placement = PopupPlacement.Bottom,
            PlacementTarget = new TestPanel { Handler = new NodeViewHandler(anchor) },
        };
        handler.SetVirtualView(popup);
        popup.Open();
        Assert.AreEqual(new Rect(10, 150, 100, 60), handler.PlatformView!.View!.LastLogicalFrame);
        Assert.AreEqual(new Rect(0, 30, 100, 60), popup.Placed.Single());
    }

    private sealed class FeedbackPopup : Popup, IPopupPlacementFeedback
    {
        public List<Rect> Placed { get; } = [];
        public void OnPlacementResolved(PopupPlacementResult result) => Placed.Add(result.ContentBounds);
    }

    private sealed class NodeViewHandler(OhosArkUINode node) : IViewHandler
    {
        private readonly PlatformView<OhosArkUINode> _pv = new(node, node.NativeHandle, static () => { });
        public bool HasPlatformView => true;
        public IPlatformView PlatformView => _pv;
        public IVirtualView? VirtualView { get; private set; }
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => false;
        public void DisconnectHandler() { }
        public Size Measure(double widthConstraint, double heightConstraint) => default;
        public void PlatformArrange(Rect frame) { }
    }

    [TestMethod]
    public async Task StageReattachesWithoutRestartAndAbilityStopsExactlyOnce()
    {
        var life = new ApplicationLifeCycle();
        life.NotifyForeground();
        var state = life.ApplicationStateSource;
        state.StartWatching();
        Assert.AreEqual(ApplicationVisibility.Foreground, state.Current.Visibility);
        Assert.IsTrue(life.AttachStage(1, 10, 900, 1200, 3));
        var window = HarmonyOSContext.Windows.Primary!;
        var view = new TestWindow();
        var events = new List<string>();
        view.Activated += (_, _) => events.Add("active");
        view.Deactivated += (_, _) => events.Add("inactive");
        view.Hidden += (_, _) => events.Add("hide");
        view.Shown += (_, _) => events.Add("show");
        view.Closed += (_, _) => events.Add("closed");
        HarmonyOSContext.ShutdownCallbacks = new ApplicationShutdownCallbacks
        {
            OnStopping = () => events.Add("stopping"),
            OnStopped = () => events.Add("stopped"),
        };

        life.NotifyFocus(1, true);
        life.NotifyFocus(1, true);
        Assert.AreEqual(ApplicationActivity.Active, state.Current.Activity);
        var request = HarmonyOSAsyncRequests.Create();
        life.NotifyFocus(1, false);
        Assert.AreEqual(ApplicationActivity.Inactive, state.Current.Activity);
        Assert.AreEqual(ApplicationVisibility.Foreground, state.Current.Visibility);
        life.NotifyBackground();
        life.NotifyBackground();
        Assert.AreEqual(ApplicationVisibility.Background, state.Current.Visibility);
        Assert.IsFalse(request.Task.IsCompleted);
        life.NotifyForeground();
        life.DetachStage(1);
        Assert.AreEqual(-1, (await request.Task).StatusCode);
        Assert.AreEqual((nint)0, window.NodeContentHandle);
        life.NotifyForeground();
        Assert.IsFalse(window.IsVisible);
        Assert.IsFalse(life.AttachStage(42, 20, 1200, 900, 2));
        Assert.IsFalse(HarmonyOSContext.Windows.TryGet(1, out _));
        Assert.AreEqual(42L, window.WindowId);
        Assert.AreSame(window, HarmonyOSContext.Windows.Primary);
        Assert.AreEqual((nint)20, view.Handler!.PlatformView!.Handle);
        Assert.AreEqual(600d, view.ClientWidth);
        Assert.AreEqual(450d, view.ClientHeight);
        life.NotifyDestroyed();
        life.NotifyDestroyed();
        Assert.AreEqual(0, HarmonyOSContext.Windows.Count);
        Assert.IsNull(HarmonyOSContext.ShutdownCallbacks);
        CollectionAssert.AreEqual(new[] { "active", "inactive", "hide", "show", "hide", "show",
            "stopping", "hide", "closed", "stopped" }, events, string.Join(", ", events));
    }

    [TestMethod]
    public void BackCanBeOverriddenAndRestoredAndReturnsHandledToSystem()
    {
        var life = new ApplicationLifeCycle();
        life.AttachStage(1, 10, 900, 1200, 3);
        var window = HarmonyOSContext.Windows.Primary!;
        var view = new TestWindow();
        int down = 0, up = 0;
        bool handle = false;
        view.KeyDown += (_, e) => { Assert.AreEqual(Key.Escape, e.Key); down++; e.Handled = handle; };
        view.KeyUp += (_, e) => { Assert.AreEqual(Key.Escape, e.Key); up++; };
        Assert.IsFalse(window.RequestBack());
        window.BackHandler = () => true;
        Assert.IsTrue(window.RequestBack());
        window.BackHandler = () => false;
        Assert.IsFalse(window.RequestBack());
        window.BackHandler = null;
        handle = true;
        Assert.IsTrue(window.RequestBack());
        life.NotifyBackground();
        Assert.IsFalse(window.RequestBack());
        Assert.AreEqual(2, down);
        Assert.AreEqual(2, up);
    }

    [TestMethod]
    public void MessageBoxActionsMatchButtonOrderLabelsAndResultCodes()
    {
        var box = new TestMessageBox { OkText = "", YesText = "Y\"es", NoText = "N", CancelText = "C" };
        foreach (var (buttons, results) in new[]
        {
            (MessageBoxButtons.Ok, new[] { 1 }),
            (MessageBoxButtons.OkCancel, new[] { 1, 2 }),
            (MessageBoxButtons.YesNo, new[] { 3, 4 }),
            (MessageBoxButtons.YesNoCancel, new[] { 3, 4, 2 }),
        })
        {
            box.Buttons = buttons;
            using var json = System.Text.Json.JsonDocument.Parse(HarmonyOSDialogJson.EncodeMessageBoxRequest(box));
            var actions = json.RootElement.GetProperty("actions");
            Assert.AreEqual(results.Length, actions.GetArrayLength());
            for (int i = 0; i < results.Length; i++)
            {
                int code = actions[i].GetProperty("result").GetInt32();
                Assert.AreEqual(results[i], code);
                Assert.AreEqual(new[] { "", "OK", "C", "Y\"es", "N" }[code], actions[i].GetProperty("text").GetString());
                Assert.AreEqual((MessageBoxResult)code, HarmonyOSDialogJson.DecodeMessageBoxResult(code, code.ToString()));
            }
        }
        Assert.AreEqual(MessageBoxResult.None, HarmonyOSDialogJson.DecodeMessageBoxResult(0, "0"));
    }

    [TestMethod]
    public async Task PickerModesReachHostWithoutSwappingSaveAndFolder()
    {
        var handler = new FileDialogHandler();
        var dialog = new TestFileDialog { Handler = handler, SuggestedFileName = "out.txt" };
        handler.SetVirtualView(dialog);
        HarmonyOSContext.SetHostApi(new MxuiOhosHostApiV1
        {
            AbiVersion = 1, StructSize = (uint)sizeof(MxuiOhosHostApiV1), OpenFileDialogAsync = &StubOpenFileDialogAsync
        });
        foreach (var (mode, code) in new[] { (FileDialogMode.Open, 0), (FileDialogMode.SelectFolder, 1), (FileDialogMode.Save, 2) })
        {
            dialog.Mode = mode;
            var pending = handler.ShowAsync(null);
            Assert.AreEqual(code, _lastFileDialogMode);
            StringAssert.Contains(_lastFileDialogPayload, "\"suggestedFileName\":\"out.txt\"");
            HarmonyOSAsyncRequests.Complete(_lastFileDialogRequestId, 0, "[]");
            Assert.IsNotNull(await pending);
        }
    }

    [TestMethod]
    public async Task FileDialogAndMessageBoxDegradeWithoutHostAndRoundTripWithHost()
    {
        var fdHandler = new FileDialogHandler();
        var fd = new TestFileDialog { Handler = fdHandler, Title = "Pick", AllowMultiple = true };
        fdHandler.SetVirtualView(fd);
        Assert.IsNull(await fdHandler.ShowAsync(null));

        var mbHandler = new MessageBoxHandler();
        var mb = new TestMessageBox { Handler = mbHandler, Title = "Confirm", Message = "Proceed?", Buttons = MessageBoxButtons.YesNo };
        mbHandler.SetVirtualView(mb);
        Assert.IsNull(await mbHandler.ShowAsync(null));

        var hostApi = new MxuiOhosHostApiV1
        {
            AbiVersion = HarmonyOSAbiConstants.AbiVersion,
            StructSize = (uint)sizeof(MxuiOhosHostApiV1),
            OpenFileDialogAsync = &StubOpenFileDialogAsync,
            ShowMessageBoxAsync = &StubShowMessageBoxAsync,
        };
        HarmonyOSContext.SetHostApi(in hostApi);

        var fdTask = fdHandler.ShowAsync(null);
        Assert.IsTrue(_lastFileDialogRequestId > 0);
        StringAssert.Contains(_lastFileDialogPayload, "\"allowMultiple\":true");
        HarmonyOSAsyncRequests.Complete(_lastFileDialogRequestId, 0, "[\"file:///data/test.txt\"]");
        var fdResult = await fdTask;
        Assert.IsNotNull(fdResult);
        Assert.AreEqual(1, fdResult.Files.Count);
        Assert.AreEqual("test.txt", fdResult.Files[0].Name);

        var cancelTask = fdHandler.ShowAsync(null);
        HarmonyOSAsyncRequests.Complete(_lastFileDialogRequestId, 0, "[]");
        var cancelResult = await cancelTask;
        Assert.IsNotNull(cancelResult);
        Assert.IsTrue(cancelResult.IsCanceled);

        var mbTask = mbHandler.ShowAsync(null);
        Assert.IsTrue(_lastMessageBoxRequestId > 0);
        StringAssert.Contains(_lastMessageBoxPayload, "Proceed?");
        HarmonyOSAsyncRequests.Complete(_lastMessageBoxRequestId, (int)MessageBoxResult.Yes, null);
        Assert.AreEqual(MessageBoxResult.Yes, await mbTask);
    }

    private static int _fakeNodeSeq;
    private static readonly List<int> FakeCreatedTypes = [];
    private static readonly List<(nint Node, int Attr)> FakeSetAttrs = [];
    private static readonly Dictionary<nint, uint> FakePlaceholderColors = [];
    private static readonly List<(nint Parent, nint Child, int Index)> FakeInserts = [];
    private static int _fakeClearCount;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint FakeCreateNode(int type) { FakeCreatedTypes.Add(type); return ++_fakeNodeSeq; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void FakeDisposeNode(nint handle) => FakeDisposed.Add(handle);
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int FakeAddChild(nint parent, nint child) { FakeInserts.Add((parent, child, -1)); return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int FakeRemoveChild(nint parent, nint child) { FakeRemoved.Add((parent, child)); return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int FakeInsertChildAt(nint parent, nint child, int index) { FakeInserts.Add((parent, child, index)); return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int FakeSetAttribute(nint node, int attr, NativeOhosArkUINodeBackend.ArkUIAttributeItem* item)
    {
        FakeSetAttrs.Add((node, attr));
        if (attr == NativeOhosArkUINodeBackend.NaTextInputPlaceholderColor) FakePlaceholderColors[node] = *(uint*)item->Value;
        return 0;
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int FakeRemoveAllChildren(nint parent) { _fakeClearCount++; return 0; }

    [TestMethod]
    public void NativeArkUIBackendDispatchesVerifiedVtableOffsetsAndDegradesOffDevice()
    {
        _fakeNodeSeq = 0;
        FakeCreatedTypes.Clear();
        FakeSetAttrs.Clear();
        FakeInserts.Clear();
        _fakeClearCount = 0;

        byte* vtable = stackalloc byte[328];
        new Span<byte>(vtable, 328).Clear();
        *(int*)(vtable + NativeOhosArkUINodeBackend.OffVersion) = 1;
        *(nint*)(vtable + NativeOhosArkUINodeBackend.OffCreateNode) = (nint)(delegate* unmanaged[Cdecl]<int, nint>)&FakeCreateNode;
        *(nint*)(vtable + NativeOhosArkUINodeBackend.OffDisposeNode) = (nint)(delegate* unmanaged[Cdecl]<nint, void>)&FakeDisposeNode;
        *(nint*)(vtable + NativeOhosArkUINodeBackend.OffAddChild) = (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&FakeAddChild;
        *(nint*)(vtable + NativeOhosArkUINodeBackend.OffRemoveChild) = (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&FakeRemoveChild;
        *(nint*)(vtable + NativeOhosArkUINodeBackend.OffInsertChildAt) = (nint)(delegate* unmanaged[Cdecl]<nint, nint, int, int>)&FakeInsertChildAt;
        *(nint*)(vtable + NativeOhosArkUINodeBackend.OffSetAttribute) = (nint)(delegate* unmanaged[Cdecl]<nint, int, NativeOhosArkUINodeBackend.ArkUIAttributeItem*, int>)&FakeSetAttribute;
        *(nint*)(vtable + NativeOhosArkUINodeBackend.OffRemoveAllChildren) = (nint)(delegate* unmanaged[Cdecl]<nint, int>)&FakeRemoveAllChildren;

        var backend = new NativeOhosArkUINodeBackend((nint)vtable);
        Assert.AreEqual(1, backend.ApiVersion);
        Assert.AreEqual(32, sizeof(NativeOhosArkUINodeBackend.ArkUIAttributeItem));
        Assert.AreEqual(4, sizeof(NativeOhosArkUINodeBackend.ArkUINumberValue));
        Assert.IsNull(NativeOhosArkUINodeBackend.TryCreate());

        using var stack = new OhosArkUINode(OhosArkUINodeType.Stack, backend);
        using var scroll = new OhosArkUINode(OhosArkUINodeType.Scroll, backend);
        using var button = new OhosArkUINode(OhosArkUINodeType.Button, backend);

        CollectionAssert.AreEqual(new[] { 1000, 1002, 9 }, FakeCreatedTypes);
        stack.AddChild(scroll);
        stack.InsertChild(button, 0);
        Assert.AreEqual(2, FakeInserts.Count);
        Assert.AreEqual(-1, FakeInserts[0].Index);
        Assert.AreEqual(0, FakeInserts[1].Index);

        button.SetText("Tap me");
        button.SetBackgroundColor(Colors.Blue);
        button.SetFrame(new Rect(10, 20, 120, 44), 20, 40, 240, 88);
        Assert.IsTrue(FakeSetAttrs.Any(a => a.Node == button.NativeHandle && a.Attr == NativeOhosArkUINodeBackend.NaButtonLabel));
        Assert.IsTrue(FakeSetAttrs.Any(a => a.Node == button.NativeHandle && a.Attr == NativeOhosArkUINodeBackend.NaBackgroundColor));
        Assert.IsTrue(FakeSetAttrs.Any(a => a.Node == button.NativeHandle && a.Attr == NativeOhosArkUINodeBackend.NaPosition));

        stack.ClearChildren();
        Assert.AreEqual(1, _fakeClearCount);
    }

    [TestMethod]
    public void OhosTextMeasurerMeasuresConstrainedTextAndDegradesOffDevice()
    {
        var offDevice = new OhosTextMeasurer();
        Assert.IsFalse(offDevice.IsSupported);
        Assert.AreEqual(Size.Zero, offDevice.Measure(new TextLayoutRequest("Hello", new FontDescriptor(fontSize: 16), Size.Infinity)));

        var injected = new OhosTextMeasurer((text, fontSize, maxWidth) =>
            new Size(Math.Min(maxWidth, text.Length * fontSize * 0.6), fontSize * 1.4));
        Assert.IsTrue(injected.IsSupported);
        var measured = injected.Measure(new TextLayoutRequest("HarmonyOS", new FontDescriptor(fontSize: 20), new Size(300, 100)));
        Assert.AreEqual(108.0, measured.Width, 1e-6);
        Assert.AreEqual(28.0, measured.Height, 1e-6);
        Assert.AreEqual(Size.Zero, injected.Measure(new TextLayoutRequest("", new FontDescriptor(fontSize: 20), Size.Infinity)));
    }

    [TestMethod]
    public void NativeViewHostAttachesAndDetachesIdempotently()
    {
        var embedded = new OhosArkUINode(OhosArkUINodeType.Custom);
        var hostView = new TestNativeViewHost(embedded);
        if (hostView.Handler is not NativeViewHostHandler handler)
        {
            handler = new NativeViewHostHandler();
            handler.SetVirtualView(hostView);
        }

        var container = handler.PlatformView!.View!;
        Assert.AreEqual(1, hostView.AttachCount);
        Assert.AreEqual(1, container.Children.Count);

        ((IViewHandler)handler).DisconnectHandler();
        Assert.AreEqual(1, hostView.DetachCount);
        Assert.AreEqual(0, container.Children.Count);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int StubOpenFileDialogAsync(long requestId, int mode, byte* optionsJsonUtf8)
    {
        _lastFileDialogRequestId = requestId;
        _lastFileDialogMode = mode;
        _lastFileDialogPayload = optionsJsonUtf8 is null ? null : Marshal.PtrToStringUTF8((nint)optionsJsonUtf8);
        return _fileDialogReturnCode;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int StubShowMessageBoxAsync(long requestId, byte* optionsJsonUtf8)
    {
        _lastMessageBoxRequestId = requestId;
        _lastMessageBoxPayload = optionsJsonUtf8 is null ? null : Marshal.PtrToStringUTF8((nint)optionsJsonUtf8);
        return _messageBoxReturnCode;
    }

    private sealed class TestPanel : View, IPanel
    {
        public IList<IVirtualView> Children { get; } = [];
    }

    private sealed class TestButton : View, IButton
    {
        public string? Content { get; set; }
        public Color? Foreground { get; set; }
        public FontDescriptor TextStyle { get; set; } = new();
        public bool IsEnabled { get; set; } = true;
        public bool IsEnabledEffective => IsEnabled;
        public event EventHandler<ClickEventArgs>? Click;
        public void OnClick(ClickEventArgs? e = null) => Click?.Invoke(this, e ?? new ClickEventArgs());
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnUiThread() => 1;

    internal static void UseBindingDispatcher() => HarmonyOSContext.SetHostApi(new MxuiOhosHostApiV1
    {
        AbiVersion = HarmonyOSAbiConstants.AbiVersion, StructSize = (uint)sizeof(MxuiOhosHostApiV1), IsUiThread = &OnUiThread
    });

    [TestMethod]
    public void NativeEditorCasingProjectsPreeditWithoutChangingNativeText()
    {
        UseBindingDispatcher();
        using var editor = new TextBox { CharacterCasing = CharacterCasing.Upper };
        var handler = (TextBoxHandler)editor.Handler!;
        handler.SetVirtualView(editor);
        var node = handler.PlatformView.View!;
        editor.Text = "ab";
        Assert.AreEqual("ab", node.Text);
        node.RaiseNativeCompositionChanged(true);
        node.RaiseNativeTextChanged("anib");
        Assert.AreEqual("aNIb", editor.Text);
        Assert.AreEqual("anib", node.Text);
        handler.UpdateValue(nameof(TextBox.Text));
        Assert.AreEqual("anib", node.Text);
        node.RaiseNativeCompositionChanged(false);
        node.RaiseNativeTextChanged("a你xb");
        Assert.AreEqual("a你Xb", editor.Text);
        Assert.AreEqual(editor.Text, node.Text);
        editor.CharacterCasing = CharacterCasing.Lower;
        Assert.AreEqual("a你Xb", node.Text);
        editor.IsPassword = true;
        node.RaiseNativeTextChanged("a你XbA");
        Assert.AreEqual("a你XbA", editor.Text);
    }

    [TestMethod]
    public void NativeEditorTwoWayFocusSelectionAndSubmitSurviveRebinding()
    {
        UseBindingDispatcher();
        using var source = new TextBox { Text = "source" };
        using var editor = new TextBox();
        var handler = (TextBoxHandler)editor.Handler!;
        editor[!TextBox.TextProperty] = source[TextBox.TextProperty.Bind(BindingMode.TwoWay)];
        handler.SetVirtualView(editor);
        var node = handler.PlatformView.View!;
        int changed = 0, selections = 0, submitted = 0;
        editor.TextChanged += (_, _) => changed++;
        editor.SelectionChanged += (_, _) => selections++;
        editor.ReturnCommand = new Command(() => submitted++);
        Assert.IsTrue(node.Focusable);
        Assert.IsNotNull(editor.Handler);
        Assert.AreEqual("source", node.Text);
        source.Text = "program";
        Assert.AreEqual("program", node.Text);
        node.RaiseNativeTextChanged("program");
        node.RaiseNativeTextChanged("输入");
        node.RaiseNativeTextChanged("输入");
        Assert.AreEqual(1, changed);
        Assert.AreEqual("输入", source.Text);
        source.Text = "second";
        Assert.AreEqual("second", node.Text);
        node.RaiseNativeFocusChanged(true);
        Assert.IsTrue(editor.IsFocused);
        node.RaiseNativeSelectionChanged();
        Assert.AreEqual(1, selections);
        node.RaiseNativeCompositionChanged(true);
        node.RaiseNativeSubmitted();
        Assert.AreEqual(0, submitted);
        node.RaiseNativeCompositionChanged(false);
        node.RaiseNativeSubmitted();
        Assert.AreEqual(1, submitted);
        node.RaiseNativeFocusChanged(false);
        Assert.IsFalse(editor.IsFocused);
        editor.IsReadOnly = true;
        node.RaiseNativeTextChanged("blocked");
        Assert.AreEqual("second", node.Text);
        Assert.AreEqual("second", source.Text);
        editor.IsReadOnly = false;
        editor.MaxLength = 3;
        node.RaiseNativeTextChanged("1234");
        Assert.AreEqual("second", node.Text);
        node.RaiseNativeTextChanged("secon");
        Assert.AreEqual("secon", source.Text);
        ((IViewHandler)handler).DisconnectHandler();
        Assert.IsTrue(node.IsDisposed);
        using var replacement = new TextBox { Text = "new" };
        replacement.Handler?.DisconnectHandler();
        handler.SetVirtualView(replacement);
        node.RaiseNativeTextChanged("stale");
        node.RaiseNativeSelectionChanged();
        Assert.AreEqual("new", handler.VirtualView.Text);
        Assert.AreEqual(1, selections);
        ((IViewHandler)handler).DisconnectHandler();
    }

    [TestMethod]
    public void ScrollOffsetUsesLogicalCoordinatesAndReleasesContentOnce()
    {
        UseBindingDispatcher();
        using var source = new ScrollViewer();
        using var view = new ScrollViewer();
        var handler = (ScrollViewerHandler)view.Handler!;
        view[!ScrollViewer.VerticalOffsetProperty] = source[ScrollViewer.VerticalOffsetProperty.Bind(BindingMode.TwoWay)];
        handler.SetVirtualView(view);
        var scroll = handler.PlatformView.View!;
        var content = handler.ContentNode!;
        int notifications = 0;
        view.ScrollOffsetChanged += (_, _) => notifications++;
        source.VerticalOffset = 12;
        Assert.AreEqual(12d, scroll.VerticalOffsetPx);
        notifications = 0;
        scroll.RaiseNativeScrolled(0, 12);
        scroll.RaiseNativeScrolled(2, 18.5);
        scroll.RaiseNativeScrolled(2, 18.5);
        scroll.RaiseNativeScrolled(2, double.NaN);
        Assert.AreEqual(1, notifications);
        Assert.AreEqual(18.5, source.VerticalOffset);
        Assert.AreEqual(2d, view.HorizontalOffset);
        ((IViewHandler)handler).DisconnectHandler();
        Assert.IsTrue(content.IsDisposed && scroll.IsDisposed);
        Assert.IsNull(handler.ContentNode);
        scroll.RaiseNativeScrolled(0, 100);
        Assert.AreEqual(18.5, source.VerticalOffset);
    }

    [TestMethod]
    public void ButtonCommandStateAndLateEventsFollowConnection()
    {
        int clicks = 0;
        bool allowed = false;
        var command = new Command(() => clicks++, () => allowed);
        using var button = new Button { Command = command };
        var handler = (ButtonHandler)button.Handler!;
        var node = handler.PlatformView.View!;
        Assert.IsFalse(node.IsEnabled);
        node.RaiseNativeClicked();
        allowed = true;
        command.RaiseCanExecuteChanged();
        Assert.IsTrue(node.IsEnabled);
        node.RaiseNativeClicked();
        Assert.AreEqual(1, clicks);
        ((IViewHandler)handler).DisconnectHandler();
        node.RaiseNativeClicked();
        handler.RaiseNativeClick();
        Assert.AreEqual(1, clicks);
    }

    [TestMethod]
    public async Task PickedFileBookmarkProviderSupportsSaveWriteAndRejectsOpenSaveAsync()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"mxui_ohos_picked_{Guid.NewGuid():N}.bin");
        try
        {
            var uri = new Uri(tempPath).AbsoluteUri;
            byte[] payload = [0x4D, 0x58, 0x55, 0x49];

            var readOnlyFile = PickedFileBookmarkProvider.Create(uri, requestRead: true, writable: false);
            Assert.IsFalse(readOnlyFile.CanSave);
            await using (var src = new MemoryStream(payload))
            {
                var roResult = await readOnlyFile.SaveAsync(src);
                Assert.AreEqual(PickedFileSaveStatus.Unsupported, roResult.Status);
            }
            Assert.IsFalse(File.Exists(tempPath));

            var writableFile = PickedFileBookmarkProvider.Create(uri, requestRead: false, writable: true);
            Assert.IsTrue(writableFile.CanSave);
            await using (var src = new MemoryStream(payload))
            {
                var rwResult = await writableFile.SaveAsync(src);
                Assert.AreEqual(PickedFileSaveStatus.Saved, rwResult.Status);
            }
            CollectionAssert.AreEqual(payload, await File.ReadAllBytesAsync(tempPath));
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [TestMethod]
    public async Task ApplicationLifeCycleInstallsAndRestoresSynchronizationContext()
    {
        UseBindingDispatcher();
        Assert.IsNotNull(MxuiApplication.SharedApplication?.Dispatcher);
        var previousSync = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        var life = new ApplicationLifeCycle();
        try
        {
            Assert.IsTrue(await life.OnStarting());
            var installed = SynchronizationContext.Current;
            Assert.IsNotNull(installed);

            // Idempotent across StartApplication and re-entered cleanly for native UI callbacks.
            Assert.IsTrue(await life.StartApplication(new TestWindow(), new ApplicationShutdownCallbacks()));
            Assert.AreSame(installed, SynchronizationContext.Current);

            SynchronizationContext.SetSynchronizationContext(null);
            using (HarmonyOSContext.EnterUiSynchronizationContext())
            {
                Assert.AreSame(installed, SynchronizationContext.Current);
            }
            Assert.IsNull(SynchronizationContext.Current);

            SynchronizationContext.SetSynchronizationContext(installed);
            life.NotifyDestroyed();
            Assert.IsNull(SynchronizationContext.Current);
            using (HarmonyOSContext.EnterUiSynchronizationContext())
            {
                Assert.IsNull(SynchronizationContext.Current);
            }
        }
        finally
        {
            life.NotifyDestroyed();
            SynchronizationContext.SetSynchronizationContext(previousSync);
        }
    }

    private static readonly List<nint> FakeDisposed = [];
    private static readonly List<(nint Host, nint Child)> FakeRemoved = [];
    private static readonly List<int> FakeReset = [];
    private static readonly List<int> FakeRegistered = [];
    private static readonly List<int> FakeUnregistered = [];
    private static int _receivers;
    private static nint _scrollAttribute;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int ResetAttribute(nint node, int attr) { FakeReset.Add(attr); return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint GetAttribute(nint node, int attr) => attr == NativeOhosArkUINodeBackend.NaScrollOffset ? _scrollAttribute : 0;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int RegisterEvent(nint node, int type, int id, nint token) { FakeRegistered.Add(type); return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void UnregisterEvent(nint node, int type) => FakeUnregistered.Add(type);
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int AddReceiver(nint node, nint receiver) { _receivers++; return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int RemoveReceiver(nint node, nint receiver) { _receivers--; return 0; }

    [TestMethod]
    public void SystemDropUsesContentCoordinatesAndPreservesHtml()
    {
        using var root = new Window();
        using var target = new Panel();
        root.Content = target;
        root.Arrange(new(0, 0, 300, 100));
        target.Arrange(new(0, 0, 300, 100));
        DragData? dropped = null;
        target.EnableDropTarget().Drop += (_, args) => { dropped = args.Data; args.Effect = DragEffect.Copy; };
        using var host = new HarmonyOSWindow(77, density: 2) { DropTarget = root };
        host.SetSystemBars(null, true);
        host.UpdateAvoidArea(new(0, 220, 0, 0, 0));
        var keys = new List<ModifierKeys>();
        target.EnableDropTarget().DragOver += (_, args) => keys.Add(args.Modifiers);
        host.RouteDrag(0, 20, 125, null, null);
        host.RouteDrag(1, 20, 125, null, null, modifiers: ModifierKeys.Shift);
        host.RouteDrag(1, 20, 125, null, null, modifiers: ModifierKeys.Ctrl | ModifierKeys.Alt);
        CollectionAssert.AreEqual(new[] { ModifierKeys.Shift, ModifierKeys.Ctrl | ModifierKeys.Alt }, keys);
        Assert.IsTrue(host.RouteDrag(3, 20, 125, "hello", "<b>hello</b>"));
        Assert.AreEqual("hello", dropped!.Text);
        Assert.AreEqual("<b>hello</b>", dropped.Data.GetText(DataTransferPackage.Html));
        Assert.IsFalse(host.DragActive);
        Assert.IsFalse(host.RouteDrag(3, 10, 120, null, null));
        string path = Path.Combine(Path.GetTempPath(), $"mxui drop {Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "content");
        try
        {
            host.RouteDrag(0, 20, 125, null, null);
            Assert.IsTrue(host.RouteDrag(3, 20, 125, null, null, [new Uri(path).AbsoluteUri]));
            var file = dropped.Files.Single();
            Assert.AreEqual(Path.GetFileName(path), file.Name);
            using var reader = new StreamReader(file.OpenRead());
            Assert.AreEqual("content", reader.ReadToEnd());
        }
        finally { File.Delete(path); }
    }

    private static void SetupNativeTable(byte* table)
    {
        new Span<byte>(table, 328).Clear();
        *(nint*)(table + 8) = (nint)(delegate* unmanaged[Cdecl]<int, nint>)&FakeCreateNode;
        *(nint*)(table + 16) = (nint)(delegate* unmanaged[Cdecl]<nint, void>)&FakeDisposeNode;
        *(nint*)(table + 24) = (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&FakeAddChild;
        *(nint*)(table + 32) = (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&FakeRemoveChild;
        *(nint*)(table + 64) = (nint)(delegate* unmanaged[Cdecl]<nint, int, NativeOhosArkUINodeBackend.ArkUIAttributeItem*, int>)&FakeSetAttribute;
        *(nint*)(table + 72) = (nint)(delegate* unmanaged[Cdecl]<nint, int, nint>)&GetAttribute;
        *(nint*)(table + 80) = (nint)(delegate* unmanaged[Cdecl]<nint, int, int>)&ResetAttribute;
        *(nint*)(table + 88) = (nint)(delegate* unmanaged[Cdecl]<nint, int, int, nint, int>)&RegisterEvent;
        *(nint*)(table + 96) = (nint)(delegate* unmanaged[Cdecl]<nint, int, void>)&UnregisterEvent;
        *(nint*)(table + 256) = (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&AddReceiver;
        *(nint*)(table + 264) = (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&RemoveReceiver;
        FakeCreatedTypes.Clear();
        FakeRegistered.Clear();
        FakeUnregistered.Clear();
        FakeReset.Clear();
        FakeRemoved.Clear();
        FakeDisposed.Clear();
        _receivers = 0;
        HarmonyOSArkUI.Backend = new NativeOhosArkUINodeBackend((nint)table);
    }

    // the system stayed light while the application showed its dark theme.
    [TestMethod]
    public void NativeEditorFollowsTheThemeOfTheApplicationUnlessItHasAColor()
    {
        byte* table = stackalloc byte[328];
        SetupNativeTable(table);
        var app = MxuiApplication.SharedApplication;
        var previous = app.RequestedThemeVariant;
        using var box = new TextBox { Placeholder = "name" };
        using var text = new TextBlock { Text = "label" };
        UseBindingDispatcher();
        try
        {
            app.RequestedThemeVariant = ThemeVariant.Light;
            var node = ((TextBoxHandler)box.Handler!).PlatformView.View!;
            var label = ((TextBlockHandler)text.Handler!).PlatformView.View!;
            Assert.AreEqual(Color.FromArgb(255, 0, 0, 0), node.ForegroundColor);

            FakeSetAttrs.Clear();
            app.RequestedThemeVariant = ThemeVariant.Dark;
            Assert.AreEqual(label.ForegroundColor, node.ForegroundColor, "The same text color as beside it.");
            Assert.AreEqual(Color.FromArgb(255, 226, 232, 240), node.ForegroundColor);
            Assert.IsTrue(FakeSetAttrs.Contains((node.NativeHandle, NativeOhosArkUINodeBackend.NaTextInputPlaceholderColor)));

            box.Foreground = Colors.Red;
            app.RequestedThemeVariant = ThemeVariant.Light;
            Assert.AreEqual(Colors.Red, node.ForegroundColor);
            box.Foreground = null;
            Assert.AreEqual(Color.FromArgb(255, 0, 0, 0), node.ForegroundColor);

            box.Dispose();
            FakeSetAttrs.Clear();
            app.RequestedThemeVariant = ThemeVariant.Dark;
            Assert.IsFalse(FakeSetAttrs.Any(set => set.Node == node.NativeHandle));
        }
        finally { app.RequestedThemeVariant = previous; }
    }

    // the variant of an area counts for its native text, whatever the application shows.
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void NativeTextUsesTheVariantOfItsAreaAndGivesItBack(bool darkArea)
    {
        byte* table = stackalloc byte[328];
        SetupNativeTable(table);
        FakePlaceholderColors.Clear();
        var app = MxuiApplication.SharedApplication;
        var previous = app.RequestedThemeVariant;
        var (own, other) = darkArea ? (ThemeVariant.Dark, ThemeVariant.Light) : (ThemeVariant.Light, ThemeVariant.Dark);
        Color Ink(ThemeVariant variant) => variant.Equals(ThemeVariant.Dark) ? Color.FromArgb(255, 226, 232, 240) : Color.FromArgb(255, 0, 0, 0);
        Color Field(ThemeVariant variant) => variant.Equals(ThemeVariant.Dark) ? Color.FromArgb(51, 255, 255, 255) : Color.FromArgb(12, 0, 0, 0);
        uint Hint(ThemeVariant variant) => variant.Equals(ThemeVariant.Dark) ? 0x99E2E8F0u : 0x99000000u;
        using var area = new StackPanel();
        using var second = new StackPanel();
        using var box = new TextBox { Placeholder = "name" };
        using var text = new TextBlock { Text = "label" };
        using var button = new Button { Content = "button" };
        UseBindingDispatcher();
        try
        {
            app.RequestedThemeVariant = other;
            area.Children.Add(text); area.Children.Add(box); area.Children.Add(button);
            var input = ((TextBoxHandler)box.Handler!).PlatformView.View!;
            var label = ((TextBlockHandler)text.Handler!).PlatformView.View!;
            var native = ((ButtonHandler)button.Handler!).PlatformView.View!;
            void Expect(ThemeVariant variant, string when)
            {
                Assert.AreEqual(Ink(variant), label.ForegroundColor, when);
                Assert.AreEqual(Ink(variant), input.ForegroundColor, when);
                Assert.AreEqual(Hint(variant), FakePlaceholderColors[input.NativeHandle], when);
            }
            Expect(other, "No area asks for a variant.");
            Assert.IsNull(input.BackgroundColor, "The system draws it.");

            FakeSetAttrs.Clear();
            area.RequestedThemeVariant = own;
            Expect(own, "The area starts.");
            Assert.AreEqual(Field(own), input.BackgroundColor);
            Assert.IsFalse(FakeSetAttrs.Any(set => set.Node == native.NativeHandle), "The system's button is readable on both.");

            FakeSetAttrs.Clear();
            app.RequestedThemeVariant = own; app.RequestedThemeVariant = other;
            Expect(own, "The application changes around the area.");
            Assert.IsFalse(FakeSetAttrs.Any(set => set.Node == input.NativeHandle || set.Node == label.NativeHandle), "Nothing changed in the area.");

            text.Foreground = Colors.Red; box.Foreground = Colors.Red; box.Background = new SolidColorBrush(Colors.Blue);
            area.RequestedThemeVariant = other;
            Assert.AreEqual(Colors.Red, label.ForegroundColor);
            Assert.AreEqual(Colors.Red, input.ForegroundColor);
            Assert.AreEqual(Colors.Blue, input.BackgroundColor);
            area.RequestedThemeVariant = own;
            text.Foreground = null; box.Foreground = null; box.Background = null;
            Expect(own, "Without a color of their own they use the area again.");
            Assert.AreEqual(Field(own), input.BackgroundColor);

            second.RequestedThemeVariant = other;
            area.Children.Remove(text); area.Children.Remove(box);
            second.Children.Add(text); second.Children.Add(box);
            input = ((TextBoxHandler)box.Handler!).PlatformView.View!;
            label = ((TextBlockHandler)text.Handler!).PlatformView.View!;
            Expect(other, "Moved to another area.");

            app.RequestedThemeVariant = own;
            Expect(other, "The second area keeps its variant.");
            second.RequestedThemeVariant = ThemeVariant.Default;
            Expect(own, "Without an area they follow the application.");
            Assert.AreEqual(Field(own), input.BackgroundColor);
            app.RequestedThemeVariant = other;
            Expect(other, "And its changes.");
            Assert.AreEqual(Field(other), input.BackgroundColor);
        }
        finally { app.RequestedThemeVariant = previous; }
    }

    [TestMethod]
    public void NativeTextOutsideAnAreaWritesItsColorsOnce()
    {
        byte* table = stackalloc byte[328];
        SetupNativeTable(table);
        using var area = new StackPanel();
        using var box = new TextBox { Placeholder = "name" };
        area.Children.Add(box);
        var node = ((TextBoxHandler)box.Handler!).PlatformView.View!;
        Assert.AreEqual(1, FakeSetAttrs.Count(set => set == (node.NativeHandle, NativeOhosArkUINodeBackend.NaFontColor)));
        Assert.AreEqual(1, FakeSetAttrs.Count(set => set == (node.NativeHandle, NativeOhosArkUINodeBackend.NaTextInputPlaceholderColor)));
        Assert.IsFalse(FakeSetAttrs.Contains((node.NativeHandle, NativeOhosArkUINodeBackend.NaBackgroundColor)));
    }

    // Clean-up of collected nodes never runs by itself on the finalizer thread of a test.
    private static readonly System.Collections.Concurrent.ConcurrentQueue<Action> CleanUps = new();
    private static readonly HashSet<nint> FakeNativeParents = [];
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint FakeGetParent(nint node) => FakeNativeParents.Contains(node) ? 1 : 0;

    private static void CollectNodes()
    {
        for (int i = 0; i < 5; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            while (CleanUps.TryDequeue(out var cleanUp)) cleanUp();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Page, nint[] Handles, OhosArkUINode? Watching) OpenPage(OhosArkUINode window, bool withLooseChild = false)
    {
        var page = new TestPanel();
        var root = ((PanelHandler)page.Handler!).PlatformView!.View!;
        var text = new TextBlock { Text = "title" };
        var box = new TextBox();
        var scroll = new ScrollViewer();
        var button = new Button();
        var views = new View[] { text, box, scroll, button };
        foreach (var view in views)
        {
            page.Children.Add(view);
            var node = ((PlatformView<OhosArkUINode>)view.Handler!.PlatformView!).View!;
            root.AddChild(node);
        }
        button.Click += (_, _) => page.Focus();
        // What the web view does: a node of the page whose place is watched.
        OhosArkUINode? web = new OhosArkUINode(OhosArkUINodeType.Custom);
        root.AddChild(web);
        web.PlacementChanged += static () => { };
        window.AddChild(root);
        List<nint> handles = [];
        void Add(OhosArkUINode node) { handles.Add(node.NativeHandle); foreach (var child in node.Children) Add(child); }
        Add(root);
        return (new WeakReference(page), [.. handles], withLooseChild ? web : null);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ClosePage(OhosArkUINode window) => window.RemoveChild(window.Children[0]);

    // GitHub #15: one button was enough to keep a page, and with it its web view, for ever.
    [TestMethod]
    public void PageThatNobodyDisposedGoesWithItsNativeNodes()
    {
        byte* table = stackalloc byte[328];
        SetupNativeTable(table);
        *(nint*)(table + NativeOhosArkUINodeBackend.OffGetParent) = (nint)(delegate* unmanaged[Cdecl]<nint, nint>)&FakeGetParent;
        HarmonyOSArkUI.Backend = new NativeOhosArkUINodeBackend((nint)table);
        CollectNodes();
        FakeDisposed.Clear();
        FakeNativeParents.Clear();
        using var window = new OhosArkUINode(OhosArkUINodeType.Stack);

        var (page, handles, _) = OpenPage(window);
        CollectNodes();
        Assert.IsTrue(page.IsAlive, "The window shows it.");
        Assert.AreEqual(0, FakeDisposed.Count);

        ClosePage(window);
        CollectNodes();
        Assert.IsFalse(page.IsAlive, "Something static still holds the page.");
        CollectionAssert.AreEquivalent(handles, FakeDisposed);

        // The application keeps one view of a page: nothing around it goes.
        FakeDisposed.Clear();
        var (second, _, kept) = OpenPage(window, withLooseChild: true);
        ClosePage(window);
        CollectNodes();
        Assert.IsTrue(second.IsAlive);
        Assert.AreEqual(0, FakeDisposed.Count);
        GC.KeepAlive(kept);
    }

    [TestMethod]
    public void NodesInUseByTheSystemAloneAreNeverCollected()
    {
        byte* table = stackalloc byte[328];
        SetupNativeTable(table);
        *(nint*)(table + NativeOhosArkUINodeBackend.OffGetParent) = (nint)(delegate* unmanaged[Cdecl]<nint, nint>)&FakeGetParent;
        HarmonyOSArkUI.Backend = new NativeOhosArkUINodeBackend((nint)table);
        CollectNodes();
        FakeDisposed.Clear();
        FakeNativeParents.Clear();

        [MethodImpl(MethodImplOptions.NoInlining)]
        static nint Own() => new OhosArkUINode(OhosArkUINodeType.Stack).NativeHandle;
        [MethodImpl(MethodImplOptions.NoInlining)]
        static nint OfAView()
        {
            var button = new Button();
            var node = ((PanelHandler)new TestPanel().Handler!).PlatformView!.View!;
            node.AddChild(((PlatformView<OhosArkUINode>)button.Handler!.PlatformView!).View!);
            FakeNativeParents.Add(node.NativeHandle);
            return node.NativeHandle;
        }

        nint own = Own(), view = OfAView();
        CollectNodes();
        CollectNodes();
        CollectionAssert.DoesNotContain(FakeDisposed, own);
        CollectionAssert.DoesNotContain(FakeDisposed, view);
        Assert.AreEqual(0, FakeDisposed.Count);
    }

    [TestMethod, TestCategory("Performance")]
    public void NativeVtableRoundTripsWithoutWritingBackAndBalancesResources()
    {
        byte* table = stackalloc byte[328];
        SetupNativeTable(table);
        // The initialized application creates native handlers for real controls.
        using var box = new TextBox { MaxLength = 12, Text = "initial" };
        using var view = new ScrollViewer();
        var editor = (TextBoxHandler)box.Handler!;
        var scroll = (ScrollViewerHandler)view.Handler!;
        try
        {
            var content = scroll.ContentNode!;
            content.SetFrame(default, 0, 0, 320, 616);
            Assert.IsTrue(FakeSetAttrs.Contains((content.NativeHandle, NativeOhosArkUINodeBackend.NaHeight)));
            Assert.IsFalse(FakeSetAttrs.Contains((content.NativeHandle, NativeOhosArkUINodeBackend.NaPosition)));
            var node = editor.PlatformView.View!;
            Assert.IsTrue(FakeRegistered.Contains(7004) && FakeRegistered.Contains(7001));
            box.MaxLength = 0;
            Assert.IsTrue(FakeReset.Contains(7005));
            FakeSetAttrs.Clear();
            node.RaiseNativeTextChanged("native");
            Assert.AreEqual("native", box.Text);
            Assert.IsFalse(FakeSetAttrs.Any(pair => pair.Attr == 7001));
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100000; i++) node.RaiseNativeTextChanged("native");
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            timer.Stop();
            Console.WriteLine($"100000 native text echoes: {timer.Elapsed.TotalMilliseconds:F3} ms, {allocated} bytes");
            Assert.IsTrue(allocated < 1024);
            Assert.IsFalse(FakeSetAttrs.Any(pair => pair.Attr == 7001));
            box.Text = "app";
            Assert.AreEqual(1, FakeSetAttrs.Count(pair => pair.Attr == 7001));
            var values = stackalloc NativeOhosArkUINodeBackend.ArkUINumberValue[2];
            values[0].F32 = 5;
            values[1].F32 = 23.5f;
            var item = new NativeOhosArkUINodeBackend.ArkUIAttributeItem { Value = values, Size = 2 };
            _scrollAttribute = (nint)(&item);
            FakeSetAttrs.Clear();
            NativeOhosArkUINodeBackend.DispatchNodeEvent(scroll.PlatformView.View!, 1002003, 0);
            Assert.AreEqual(23.5, view.VerticalOffset);
            Assert.AreEqual(5d, view.HorizontalOffset);
            Assert.IsFalse(FakeSetAttrs.Any(pair => pair.Attr == 1002009));
            using var host = new OhosArkUINode(OhosArkUINodeType.Stack);
            host.SetEmbeddedNativeView(88888);
            host.SetEmbeddedNativeView(0);
            Assert.IsTrue(FakeRemoved.Contains((host.NativeHandle, 88888)));
            using var label = new OhosArkUINode(OhosArkUINodeType.Text);
            label.SetWrapping(TextLayoutWrapping.NoWrap);
            label.SetMaxLines(3);
            label.SetWrapping(TextLayoutWrapping.Wrap);
            label.SetMaxLines(null);
            label.SetLineHeight(20);
            label.SetLineHeight(null);
            Assert.IsTrue(FakeReset.Contains(1009) && FakeReset.Contains(1005));
        }
        finally
        {
            _scrollAttribute = 0;
            ((IViewHandler)editor).DisconnectHandler();
            ((IViewHandler)scroll).DisconnectHandler();
            HarmonyOSArkUI.Backend = null;
        }
        Assert.AreEqual(5, FakeCreatedTypes.Count);
        Assert.AreEqual(0, _receivers);
        CollectionAssert.AreEquivalent(FakeRegistered, FakeUnregistered);
        Assert.AreEqual(5, FakeDisposed.Distinct().Count());
        Assert.AreEqual(5, FakeDisposed.Count);
        Assert.IsFalse(FakeDisposed.Contains(88888));
    }

    private sealed class TestTextBox : View, ITextBox
    {
        public int TextChangedCount { get; private set; }
        public string? Text { get; set; }
        public string? Placeholder { get; set; }
        public bool IsReadOnly { get; set; }
        public bool IsPassword { get; set; }
        public int MaxLength { get; set; }
        public TextLayoutAlignment TextAlignment { get; set; }
        public FontDescriptor TextStyle { get; set; } = new();
        public Color? Foreground { get; set; }
        public event EventHandler? SelectionChanged;
        public event EventHandler<TextChangedEventArgs>? TextChanged;
        public void OnSelectionChanged() => SelectionChanged?.Invoke(this, EventArgs.Empty);
        public void OnTextChanged(TextChangedEventArgs? e)
        {
            Text = e?.Text;
            TextChangedCount++;
            TextChanged?.Invoke(this, e ?? new TextChangedEventArgs(Text ?? string.Empty));
        }
    }

    private sealed class TestPopup : View, IPopup
    {
        public int OpenedCount { get; private set; }
        public int ClosedCount { get; private set; }
        public IVirtualView? Child { get; set; }
        public IVirtualView? PlacementTarget { get; set; }
        public PopupPlacement Placement { get; set; }
        public double HorizontalOffset { get; set; }
        public double VerticalOffset { get; set; }
        public bool HasArrow { get; set; }
        public bool StaysOpen { get; set; }
        public bool FlipOnOverflow { get; set; }
        public bool IsOpen { get; private set; }
        public bool IsPopupSupported() => true;
        public event EventHandler? Opened;
        public event EventHandler? Closed;
        public void Open() => Handler?.Invoke(PopupCommands.Open);
        public void Close() => Handler?.Invoke(PopupCommands.Close);
        public void OnOpened(EventArgs e) { IsOpen = true; OpenedCount++; Opened?.Invoke(this, e); }
        public void OnClosed(EventArgs e) { IsOpen = false; ClosedCount++; Closed?.Invoke(this, e); }
    }

    private sealed class TestFileDialog : MxObject, IFileDialog
    {
        protected override void OnDispose(bool disposing) { }
        public FileDialogMode Mode { get; set; }
        public string? Title { get; set; }
        public FileTypeFilterCollection Filters { get; }
        public TestFileDialog() { Filters = new FileTypeFilterCollection(this); }
        public bool AllowMultiple { get; set; }
        public string? InitialDirectory { get; set; }
        public FilePickerLocation SuggestedStartLocation { get; set; }
        public string? SuggestedFileName { get; set; }
        public FilePickerViewMode ViewMode { get; set; }
        public string? CommitButtonText { get; set; }
    }

    private sealed class TestMessageBox : MxObject, IMessageBox
    {
        protected override void OnDispose(bool disposing) { }
        public string? Title { get; set; }
        public string? Message { get; set; }
        public string? Detail { get; set; }
        public MessageBoxButtons Buttons { get; set; } = MessageBoxButtons.Ok;
        public string? OkText { get; set; }
        public string? CancelText { get; set; }
        public string? YesText { get; set; }
        public string? NoText { get; set; }
        public MessageBoxIcon Icon { get; set; }
        public MessageBoxResult DefaultResult { get; set; }
    }

    private sealed class TestNativeViewHost(object nativeView) : View, INativeViewHost
    {
        public int AttachCount { get; private set; }
        public int DetachCount { get; private set; }
        public object? NativeView { get; private set; }
        public object? AttachNativeControl() { AttachCount++; NativeView = nativeView; return NativeView; }
        public void DetachNativeControl() { DetachCount++; NativeView = null; }
    }

    private sealed class TestWindow : View, IWindow, IWindowSystemBars
    {
        public double X { get; set; }
        public double Y { get; set; }
        public string? Title { get; set; }
        public IVirtualView? Content { get; set; }
        public WindowState WindowState { get; set; }
        public bool TopMost { get; set; }
        public bool ShowInTaskbar { get; set; }
        public ImageSource? Icon { get; set; }
        public ResizeMode ResizeMode { get; set; }
        public WindowStyle WindowStyle { get; set; }
        public double Opacity { get; set; } = 1.0;
        public StartPosition StartPosition { get; set; }
        public bool IsVisible { get; set; }
        public bool ControlBox { get; set; }
        public bool MaximizeBox { get; set; }
        public bool MinimizeBox { get; set; }
        public double ClientWidth { get; set; }
        public double ClientHeight { get; set; }
        public IVirtualView? TitleBarContent { get; set; }
        public double TitleBarHeight { get; set; }
        public double RequestedTitleBarHeight { get; set; }
        public WindowTitleBarLayout TitleBarLayout { get; set; }
        public Rect? CaptionButtonsArea { get; set; }
        public Thickness CaptionButtonsMargin { get; set; }
        public WindowCaptionButtons VisibleCaptionButtons { get; set; }
        public WindowCaptionButtons EnabledCaptionButtons { get; set; }
        public WindowCaptionButtonMode CaptionButtonMode { get; set; }
        public bool IsFullScreen { get; set; }
        public WindowFullScreenStatus FullScreenStatus { get; private set; } = new(false, false, WindowFullScreenPhase.Windowed);
        public WindowTitleBarLayoutMode TitleBarLayoutMode { get; set; }
        public bool AutoInputRegion { get; set; }
        public WindowBackdropKind Backdrop { get; set; }
        public INativeMenu? NativeMenu { get; set; }
        public double CornerRadius { get; set; }
        public WindowShape? Shape { get; set; }
        public bool IsInputTransparent { get; set; }
        public WindowInputRegion? InputRegion { get; set; }
        public IWindow? Owner { get; set; }
        public IView? FocusedView { get; set; }
        public bool IsPlatformInitialized => true;
        public Color? SystemBarColor { get; set; }
        public bool AutoSafeAreaPadding { get; set; } = true;
        public bool IsTitleBarCustomSupported() => false;
        public bool IsBackdropSupported(WindowBackdropKind kind) => false;
        public bool IsShapeSupported(WindowShapeKind kind) => false;
        public float GetDisplayDensity() => 1.0f;
        public Display? GetCurrentDisplay() => null;
        public void Activate() { }
        public void Close() { }
        public void Show() { }
        public void Hide() { }
        public void OnFullScreenStatusChanged(WindowFullScreenStatus status) { FullScreenStatus = status; FullScreenStatusChanged?.Invoke(this, EventArgs.Empty); }
        public void OnClosing(WindowClosingEventArgs e) => Closing?.Invoke(this, e);
        public void OnClosed(EventArgs e) => Closed?.Invoke(this, e);
        public void OnActivated(EventArgs e) => Activated?.Invoke(this, e);
        public void OnDeactivated(EventArgs e) => Deactivated?.Invoke(this, e);
        public void OnLocationChanged(EventArgs e) => LocationChanged?.Invoke(this, e);
        public void OnShown(EventArgs e) => Shown?.Invoke(this, e);
        public void OnHidden(EventArgs e) => Hidden?.Invoke(this, e);
        public void OnPlatformInitialized() => PlatformInitialized?.Invoke(this, EventArgs.Empty);
        public event EventHandler<CurrentDisplayChangedEventArgs>? CurrentDisplayChanged { add { } remove { } }
        public event EventHandler<WindowClosingEventArgs>? Closing;
        public event EventHandler? Closed;
        public event EventHandler? Activated;
        public event EventHandler? Deactivated;
        public event EventHandler? LocationChanged;
        public event EventHandler? Shown;
        public event EventHandler? Hidden;
        public event EventHandler? PlatformInitialized;
        public event EventHandler? FullScreenStatusChanged;
    }
}
