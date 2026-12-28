using System.Runtime.ExceptionServices;
using System.Diagnostics;
using System.Windows.Automation;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.WinForms.DrawControls;
using Forms = System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class PickerValueAccessibilityTests
{
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void NativeValueIsReadOnlyAndPopupSelectionCommitsWithoutRenamingThePicker(bool cascader)
    {
        Exception? failure = null;
        var ready = new TaskCompletionSource<(Forms.Form Window, IntPtr Handle, DrawingTreeSelect Picker)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ui = new Thread(() =>
        {
            try
            {
                using var form = new Forms.Form { ClientSize = new System.Drawing.Size(800, 600) };
                using var scene = new DrawingScene(); using var appearance = AntDesignStyles.Attach(scene);
                var parent = new DrawingTreeViewItem { Header = "浙江" }; parent.Items.Add(new DrawingTreeViewItem { Header = "杭州" });
                DrawingTreeSelect picker = cascader ? new DrawingCascader() : new DrawingTreeSelect();
                picker.AutomationName = "地区"; picker.PlaceholderText = "请选择地区"; picker.Width = 320; picker.ItemsSource = new[] { parent };
                scene.Content = picker;
                using var mount = new WinFormsDrawingSceneMount(form, scene, new Rect(0, 0, 800, 600));
                form.Shown += (_, _) => { form.Refresh(); ready.TrySetResult((form, form.Controls[0].Handle, picker)); };
                Forms.Application.Run(form);
            }
            catch (Exception error) { failure = error; ready.TrySetException(error); }
        });
        ui.SetApartmentState(ApartmentState.STA); ui.Start();
        var (window, handle, control) = ready.Task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        try
        {
            var root = AutomationElement.FromHandle(handle);
            var picker = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox));
            Assert.IsNotNull(picker); Assert.AreEqual("地区", picker.Current.Name);
            var value = (ValuePattern)picker.GetCurrentPattern(ValuePattern.Pattern);
            Assert.IsTrue(value.Current.IsReadOnly); Assert.AreEqual("", value.Current.Value, "A placeholder is not a selected value.");
            Assert.IsFalse(picker.TryGetCurrentPattern(TextPattern.Pattern, out _), "A selected display value is not an editable text document.");
            Assert.Throws<InvalidOperationException>(() => value.SetValue("任意文本"));
            ((ExpandCollapsePattern)picker.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
            var source = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, cascader ? ControlType.List : ControlType.Tree));
            Assert.IsNotNull(source);
            var container = (ItemContainerPattern)source.GetCurrentPattern(ItemContainerPattern.Pattern);
            var parent = container.FindItemByProperty(null, AutomationElement.NameProperty, "浙江"); Assert.IsNotNull(parent);
            ((SelectionItemPattern)parent.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            if (cascader)
            {
                Assert.AreEqual("", value.Current.Value, "Browsing a parent must not commit a leaf-only picker.");
                source = WaitForElement(() => root.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.List),
                    new PropertyCondition(AutomationElement.NameProperty, "浙江"))));
                Assert.IsNotNull(source);
                var leaf = ((ItemContainerPattern)source.GetCurrentPattern(ItemContainerPattern.Pattern)).FindItemByProperty(null, AutomationElement.NameProperty, "杭州");
                Assert.IsNotNull(leaf); ((SelectionItemPattern)leaf.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            }
            Assert.AreEqual(cascader ? "浙江 / 杭州" : "浙江", value.Current.Value);
            Assert.AreEqual("地区", picker.Current.Name);
            Assert.AreEqual(ExpandCollapseState.Collapsed, ((ExpandCollapsePattern)picker.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Current.ExpandCollapseState);
            window.Invoke((Action)(() => { control.SelectedItem = null; window.Refresh(); }));
            Assert.AreEqual("", value.Current.Value);
        }
        finally
        {
            window.BeginInvoke((Action)(() => window.Close())); Assert.IsTrue(ui.Join(TimeSpan.FromSeconds(10)));
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
    private static AutomationElement? WaitForElement(Func<AutomationElement?> query)
    {
        var watch = Stopwatch.StartNew();
        do { if (query() is { } element) return element; Thread.Sleep(10); } while (watch.Elapsed < TimeSpan.FromSeconds(5));
        return null;
    }
}
