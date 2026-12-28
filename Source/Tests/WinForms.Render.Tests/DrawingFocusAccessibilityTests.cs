using System.Runtime.ExceptionServices;
using System.Windows.Automation;
using System.Windows.Forms;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.WinForms.DrawControls;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class DrawingFocusAccessibilityTests
{
    private static void DesktopFocusIs(Form window, AutomationElement expected)
    {
        // Interactive runs allow the computer-use client to foreground this test's
        // own window. No UIA SetFocus call substitutes for the business focus path.
        var timeout = Environment.GetEnvironmentVariable("MXUI_UIA_INTERACTIVE") == "1" ? 45 : 3;
        var matched = SpinWait.SpinUntil(() => expected.Equals(AutomationElement.FocusedElement), TimeSpan.FromSeconds(timeout));
        var actual = AutomationElement.FocusedElement;
        Assert.IsTrue(matched, $"Expected desktop focus '{expected.Current.Name}', actual '{actual?.Current.Name}', window focus: {window.Invoke(() => window.ContainsFocus)}.");
    }

    [TestMethod, TestCategory("Foreground")]
    public void BusinessFocusChangesReachDesktopUiaWithoutClientSetFocus()
    {
        Exception? failure = null;
        var ready = new TaskCompletionSource<(Form Form, IntPtr Handle, DrawingTextBox Search, DrawingButton Anchor, DrawingDrawer Drawer, DrawingTextBox Editor)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ui = new Thread(() =>
        {
            try
            {
                using var form = new Form { Text = "Mxui UIA focus verification", Width = 1280, Height = 840 };
                using var scene = new DrawingScene { AnimationsEnabled = false };
                using var theme = AntDesignStyles.Attach(scene);
                using var panel = new DrawingStack { Spacing = 12 };
                using var search = new DrawingTextBox { AutomationName = "Search", Height = 40 };
                using var anchor = new DrawingButton { Content = "Open drawer", AutomationName = "Open drawer" };
                using var editor = new DrawingTextBox { AutomationName = "Drawer editor", Height = 40 };
                using var drawer = new DrawingDrawer { Content = editor };
                panel.Children.Add(search); panel.Children.Add(anchor); scene.Children.Add(panel);
                using var mount = new WinFormsDrawingSceneMount(form, scene, new Rect(0, 0, 1240, 780));
                panel.Measure(1240, 780); panel.Arrange(new Rect(0, 0, 1240, 780));
                form.Shown += (_, _) =>
                {
                    form.Activate(); form.Controls[0].Focus(); search.Focus(); form.Refresh();
                    ready.TrySetResult((form, form.Controls[0].Handle, search, anchor, drawer, editor));
                };
                Application.Run(form);
            }
            catch (Exception error) { failure = error; ready.TrySetException(error); }
        });
        ui.SetApartmentState(ApartmentState.STA); ui.Start();
        var (window, handle, search, anchor, drawer, editor) = ready.Task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        AutomationElement? root = null;
        var structures = 0;
        var focusEvents = new System.Collections.Concurrent.ConcurrentQueue<string>();
        AutomationFocusChangedEventHandler onFocus = (sender, _) =>
        {
            try { if (sender is AutomationElement peer) focusEvents.Enqueue(peer.Current.Name); }
            catch (ElementNotAvailableException) { }
        };
        StructureChangedEventHandler onStructure = (sender, args) =>
        {
            try
            {
                if (sender is AutomationElement peer && peer.Current.ProcessId == Environment.ProcessId &&
                    args.StructureChangeType == StructureChangeType.ChildrenInvalidated)
                    Interlocked.Increment(ref structures);
            }
            catch (ElementNotAvailableException) { }
        };
        try
        {
            root = AutomationElement.FromHandle(handle);
            Automation.AddAutomationFocusChangedEventHandler(onFocus);
            // HWND roots can be represented by the WinForms host provider rather
            // than the custom fragment root. Listen at the desktop and restrict
            // callbacks to this test process, including the fragment root sender.
            Automation.AddStructureChangedEventHandler(AutomationElement.RootElement, TreeScope.Subtree, onStructure);
            AutomationElement Named(string name) => root.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.NameProperty, name))!;
            var searchPeer = Named("Search"); var anchorPeer = Named("Open drawer");
            Assert.IsNotNull(searchPeer); Assert.IsNotNull(anchorPeer);
            window.Invoke(() => { window.Activate(); window.Controls[0].Focus(); search.Focus(); window.Controls[0].Refresh(); });
            Assert.IsTrue(searchPeer.Current.HasKeyboardFocus);
            DesktopFocusIs(window, searchPeer);
            for (var cycle = 0; cycle < 3; cycle++)
            {
                window.Invoke(() => { anchor.Focus(); window.Controls[0].Refresh(); });
                Assert.IsFalse(searchPeer.Current.HasKeyboardFocus, "The old search peer must lose focus.");
                Assert.IsTrue(anchorPeer.Current.HasKeyboardFocus);
                DesktopFocusIs(window, anchorPeer);
                Interlocked.Exchange(ref structures, 0);
                window.Invoke(() => { Assert.IsTrue(drawer.Show(anchor)); editor.Focus(); window.Controls[0].Refresh(); });
                var editorPeer = Named("Drawer editor"); Assert.IsNotNull(editorPeer);
                Assert.IsNull(Named("Search"), "The modal must remove background peers from native navigation.");
                Assert.IsNull(Named("Open drawer"));
                Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref structures) > 0, TimeSpan.FromSeconds(3)),
                    $"Modal scope changes must invalidate native UIA navigation caches. Focus events: {string.Join(", ", focusEvents)}; framework: {root.Current.FrameworkId}.");
                Assert.IsTrue(SpinWait.SpinUntil(() => focusEvents.Contains("Drawer editor"), TimeSpan.FromSeconds(3)));
                Assert.IsTrue(editorPeer.Current.HasKeyboardFocus);
                DesktopFocusIs(window, editorPeer);
                window.Invoke(() => { drawer.Close(); window.Controls[0].Refresh(); });
                Assert.IsTrue(anchorPeer.Current.HasKeyboardFocus);
                DesktopFocusIs(window, anchorPeer);
                Assert.IsNull(Named("Drawer editor"));
            }
        }
        finally
        {
            if (root is not null) Automation.RemoveStructureChangedEventHandler(AutomationElement.RootElement, onStructure);
            Automation.RemoveAutomationFocusChangedEventHandler(onFocus);
            window.BeginInvoke((Action)(() => window.Close()));
            Assert.IsTrue(ui.Join(TimeSpan.FromSeconds(10)));
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    [TestMethod, TestCategory("Foreground")]
    public void NewlyMountedEditorPublishesUiaFocusAndReturningFocusRetiresIt()
    {
        Exception? failure = null;
        var ready = new TaskCompletionSource<(Form Form, IntPtr Handle, DrawingStack Panel, DrawingButton Anchor)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ui = new Thread(() =>
        {
            try
            {
                using var form = new Form { Text = "Mxui UIA mounted editor verification", Width = 800, Height = 600 };
                using var scene = new DrawingScene(); using var theme = AntDesignStyles.Attach(scene);
                using var panel = new DrawingStack(); using var anchor = new DrawingButton { Content = "Document", AutomationName = "Document anchor" };
                panel.Children.Add(anchor); scene.Children.Add(panel);
                using var mount = new WinFormsDrawingSceneMount(form, scene, new Rect(0, 0, 780, 560));
                panel.Measure(780, 560); panel.Arrange(new Rect(0, 0, 780, 560));
                form.Shown += (_, _) => { anchor.Focus(); form.Refresh(); ready.TrySetResult((form, form.Controls[0].Handle, panel, anchor)); };
                Application.Run(form);
            }
            catch (Exception error) { failure = error; ready.TrySetException(error); }
        });
        ui.SetApartmentState(ApartmentState.STA); ui.Start();
        var (window, handle, panel, anchor) = ready.Task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        var focused = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var returned = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        AutomationFocusChangedEventHandler onFocus = (sender, _) =>
        {
            try
            {
                if (sender is not AutomationElement element) return;
                if (element.Current.Name == "Draft source") focused.TrySetResult(true);
                else if (focused.Task.IsCompleted && element.Current.Name == "Document anchor") returned.TrySetResult(true);
            }
            catch (ElementNotAvailableException) { }
        };
        DrawingTextBox? draft = null;
        AutomationElement? input = null;
        var lost = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        AutomationPropertyChangedEventHandler onProperty = (_, args) => { if (args.Property == AutomationElement.HasKeyboardFocusProperty && args.NewValue is false) lost.TrySetResult(true); };
        try
        {
            var root = AutomationElement.FromHandle(handle);
            Assert.IsNotNull(root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Document anchor")));
            Automation.AddAutomationFocusChangedEventHandler(onFocus);
            window.Invoke(() => { draft = new DrawingTextBox { AutomationName = "Draft source", Text = "draft", Height = 80 }; panel.Children.Add(draft); panel.Measure(780, 560); panel.Arrange(new Rect(0, 0, 780, 560)); draft.Focus(); window.Refresh(); });
            Assert.IsTrue(focused.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult(), "New semantic peers must publish a focus event on their first frame.");
            input = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Draft source"));
            Assert.IsNotNull(input); Assert.IsTrue(input.Current.HasKeyboardFocus);
            // Ask the native UIA client to focus the fragment before comparing the
            // desktop focus; a background window's logical focus is insufficient.
            input.SetFocus();
            DesktopFocusIs(window, input);
            Automation.AddAutomationPropertyChangedEventHandler(input, TreeScope.Element, onProperty, AutomationElement.HasKeyboardFocusProperty);
            window.Invoke(() => { anchor.Focus(); window.Refresh(); });
            Assert.IsTrue(returned.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult());
            Assert.IsTrue(lost.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult());
            Assert.IsFalse(input.Current.HasKeyboardFocus);
            window.Invoke(() => { panel.Children.Remove(draft!); window.Refresh(); });
            var original = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Document anchor"));
            Assert.IsTrue(original.Current.HasKeyboardFocus);
        }
        finally
        {
            Automation.RemoveAutomationFocusChangedEventHandler(onFocus);
            if (input is not null) Automation.RemoveAutomationPropertyChangedEventHandler(input, onProperty);
            window.BeginInvoke((Action)(() => { draft?.Dispose(); window.Close(); }));
            Assert.IsTrue(ui.Join(TimeSpan.FromSeconds(10)));
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
