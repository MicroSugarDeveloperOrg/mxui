using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms.DrawControls;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class ScrolledTextAreaAccessibilityTests
{
    public TestContext TestContext { get; set; } = null!;

    [PerformanceBudget, TestMethod, DataRow(false, "\n"), DataRow(false, "\r\n"), DataRow(true, "\n"), DataRow(true, "\r\n"), TestCategory("Foreground")]
    public void ScrolledTextAreaPublishesBusinessFocusAndExactCrossLineSelection(bool gallery, string newline)
    {
        Exception? failure = null;
        var ready = new TaskCompletionSource<(Form Window, IntPtr Handle, DrawingScene Scene, DrawingScrollViewer Scroll, RenderSampleInputs Page)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ui = new Thread(() =>
        {
            try
            {
                using var window = new Form { Text = "Mxui scrolled TextArea UIA verification", Width = 1280, Height = 840 };
                using var scene = new DrawingScene { AnimationsEnabled = false };
                using var theme = AntDesignStyles.Attach(scene);
                using var shell = new GalleryShell();
                var model = new GalleryWindowViewModel { SelectedKey = "text-box" }; shell.Attach(model);
                using var page = gallery ? Walk(shell).OfType<RenderSampleInputs>().Single() : new RenderSampleInputs();
                if (!gallery)
                {
                    page.Main.AutomationName = "Main"; page.Area.AutomationName = "TextArea";
                    page.ScrollingArea.AutomationName = "ScrollingArea";
                }
                using var outer = new DrawingScrollViewer();
                using var appearance = gallery ? GalleryAppearance.Create().AttachScope(scene) : null;
                DrawingScrollViewer scroll;
                if (gallery)
                {
                    scene.Resources.MergedDictionaries.Add(new GallerySampleApp().Resources);
                    scene.Content = new DrawingInputPaneAvoidance { Child = shell };
                    scroll = Walk(shell).OfType<DrawingScrollViewer>().Single(x => x.StyleClasses.Contains("gallery-content"));
                }
                else { outer.Content = page; scene.Content = outer; scroll = outer; }
                using var mount = new WinFormsDrawingSceneMount(window, scene, new Rect(0, 0, 1264, 801));
                window.Shown += (_, _) =>
                {
                    window.Activate(); window.Controls[0].Focus(); page.Main.Focus(); window.Refresh();
                    ready.TrySetResult((window, window.Controls[0].Handle, scene, scroll, page));
                };
                Application.Run(window);
            }
            catch (Exception error) { failure = error; ready.TrySetException(error); }
        });
        ui.SetApartmentState(ApartmentState.STA); ui.Start();
        var (window, handle, scene, scroll, page) = ready.Task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        try
        {
            var root = AutomationElement.FromHandle(handle);
            AutomationElement Named(string name) => root.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.NameProperty, name))!;
            var main = Named(gallery ? page.Main.Placeholder! : "Main"); Assert.IsNotNull(main);
            Assert.IsTrue(main.Current.HasKeyboardFocus);
            var seed = "ab" + newline + "cd" + newline + "ef";
            var selection = new TextSelection(0, seed.Length - 2);
            window.Invoke(() =>
            {
                window.Activate(); window.Controls[0].Focus();
                page.Area.Text = seed; scroll.ScrollTo(620); page.Area.Focus(); page.Area.Selection = selection;
                window.Controls[0].Refresh();
                Assert.AreSame(page.Area, scene.FocusedElement); Assert.IsFalse(page.Main.IsFocused);
                Assert.AreEqual(seed, window.Controls[0].AccessibilityObject.GetFocused()?.Value);
            });
            // The ordinary Gallery Area has no automation name. Resolve its
            // native peer by document content without changing application names.
            var area = gallery ? root.FindAll(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                new PropertyCondition(AutomationElement.NameProperty, ""))).Cast<AutomationElement>()
                .Single(peer => ((TextPattern)peer.GetCurrentPattern(TextPattern.Pattern)).DocumentRange.GetText(-1) == seed)
                : Named("TextArea");
            Assert.IsNotNull(area);
            var value = (ValuePattern)area.GetCurrentPattern(ValuePattern.Pattern);
            TestContext.WriteLine($"Editable Area ValuePattern.IsReadOnly={value.Current.IsReadOnly}; direct IsReadOnly={area.GetCurrentPropertyValue(ValuePattern.IsReadOnlyProperty, true)}.");
            Assert.IsFalse(value.Current.IsReadOnly);
            Assert.AreEqual(false, area.GetCurrentPropertyValue(ValuePattern.IsReadOnlyProperty, true));
            Assert.AreEqual(seed, area.GetCurrentPropertyValue(ValuePattern.ValueProperty, true));
            var text = (TextPattern)area.GetCurrentPattern(TextPattern.Pattern);
            Assert.AreEqual(false, text.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute),
                "Text ranges must report the same write permission as ValuePattern.");
            Assert.IsFalse(main.Current.HasKeyboardFocus);
            Assert.IsTrue(area.Current.HasKeyboardFocus);
            var timeout = Environment.GetEnvironmentVariable("MXUI_UIA_INTERACTIVE") == "1" ? 45 : 3;
            Assert.IsTrue(SpinWait.SpinUntil(() => area.Equals(AutomationElement.FocusedElement), TimeSpan.FromSeconds(timeout)),
                $"Desktop focus must match business focus, actual '{AutomationElement.FocusedElement?.Current.Name}'.");
            TestContext.WriteLine($"Desktop UIA focus equals Area peer, Name='{area.Current.Name}', runtime ID={string.Join(",", area.GetRuntimeId())}; Main.HasKeyboardFocus={main.Current.HasKeyboardFocus}.");
            var accessibleId = typeof(Accessibility.IAccessible).GUID;
            Marshal.ThrowExceptionForHR(AccessibleObjectFromWindow(handle, 0xFFFFFFFC, ref accessibleId, out var legacy));
            var legacyFocus = legacy.accFocus;
            var legacyValue = legacyFocus is Accessibility.IAccessible child ? child.get_accValue(0)
                : legacy.get_accValue(legacyFocus);
            Assert.AreEqual(seed, legacyValue, "The native COM MSAA focus must match the editor, too.");
            TestContext.WriteLine("Native COM MSAA accFocus value equals the Area document.");
            Assert.AreEqual(seed, text.DocumentRange.GetText(-1));
            void SelectionIs(string expected)
            {
                var ranges = text.GetSelection(); Assert.HasCount(1, ranges);
                Assert.AreEqual(expected, ranges[0].GetText(-1), "UIA must retain the final selected newline.");
                Assert.AreEqual(area, ranges[0].GetEnclosingElement());
            }
            SelectionIs(seed[..^2]);
            window.Invoke(() => { scene.OnTextComposition(new("ni")); scene.OnTextComposition(new("")); window.Controls[0].Refresh(); });
            SelectionIs(seed[..^2]);
            window.Invoke(() => { scene.OnTextComposition(new("ni")); scene.OnTextInput(new("你")); window.Controls[0].Refresh(); });
            Assert.AreEqual("你ef", text.DocumentRange.GetText(-1)); SelectionIs("");
            window.Invoke(() => { Assert.IsTrue(page.Area.Undo()); window.Controls[0].Refresh(); });
            Assert.AreEqual(seed, text.DocumentRange.GetText(-1)); SelectionIs(seed[..^2]);

            var retainedRange = text.DocumentRange;
            var readOnlyChanges = new System.Collections.Concurrent.ConcurrentQueue<bool>();
            AutomationPropertyChangedEventHandler onReadOnly = (_, e) =>
            { if (e.NewValue is bool changed) readOnlyChanges.Enqueue(changed); };
            Automation.AddAutomationPropertyChangedEventHandler(area, TreeScope.Element, onReadOnly, ValuePattern.IsReadOnlyProperty);
            try
            {
                window.Invoke(() => { page.Area.IsReadOnly = true; window.Controls[0].Refresh(); });
                Assert.IsTrue(value.Current.IsReadOnly);
                Assert.AreEqual(true, retainedRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute));
                Assert.AreEqual(seed, retainedRange.FindAttribute(TextPattern.IsReadOnlyAttribute, true, false)!.GetText(-1));
                Assert.IsNull(retainedRange.FindAttribute(TextPattern.IsReadOnlyAttribute, false, true));
                Assert.IsTrue(SpinWait.SpinUntil(() => readOnlyChanges.Contains(true), TimeSpan.FromSeconds(3)));
                window.Invoke(() => { page.Area.IsReadOnly = false; window.Controls[0].Refresh(); });
                Assert.IsFalse(value.Current.IsReadOnly);
                Assert.AreEqual(false, retainedRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute));
                Assert.AreEqual(seed, retainedRange.FindAttribute(TextPattern.IsReadOnlyAttribute, false, true)!.GetText(-1));
                Assert.IsNull(retainedRange.FindAttribute(TextPattern.IsReadOnlyAttribute, true, false));
                Assert.IsTrue(SpinWait.SpinUntil(() => readOnlyChanges.Contains(false), TimeSpan.FromSeconds(3)));
            }
            finally { Automation.RemoveAutomationPropertyChangedEventHandler(area, onReadOnly); }

            var watch = Stopwatch.StartNew(); var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 50; i++)
            {
                SelectionIs(seed[..^2]);
                Assert.AreEqual(false, retainedRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute));
            }
            watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            TestContext.WriteLine($"{(gallery ? "Full Gallery shell" : "Full Inputs page")}, 1280x840 window; 50 native UIA cross-line selection and read-only attribute reads: {watch.Elapsed.TotalMilliseconds:F2} ms, {bytes} client-thread B; no input-to-display latency claim.");
            Assert.IsLessThan(10, watch.Elapsed.TotalSeconds);
            Assert.IsLessThan(128L * 1024 * 1024, bytes);
        }
        finally
        {
            window.BeginInvoke((Action)(() => window.Close()));
            Assert.IsTrue(ui.Join(TimeSpan.FromSeconds(10)));
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static IEnumerable<IDrawingElement> Walk(IDrawingElement node)
    { yield return node; if (node is IDrawingContainer container) foreach (var child in container.Children) foreach (var nested in Walk(child)) yield return nested; }

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(IntPtr window, uint objectId, ref Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out Accessibility.IAccessible accessible);
}
