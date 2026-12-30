using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using Panel = System.Windows.Forms.Panel;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.WinForms.DrawControls;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class DrawingAccessibilityTests
{
    [TestMethod, TestCategory("Foreground")]
    [DoNotParallelize]
    public void UiaPointQueryRejectsGeometryClipHole()
    {
        Exception? failure = null;
        var ready = new TaskCompletionSource<(Form Form, IntPtr Handle, System.Drawing.Point Inside, System.Drawing.Point Hole)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var ui = new Thread(() =>
        {
            try
            {
                // AutomationElement.FromPoint queries the desktop, including unrelated windows.
                using var form = new PointQueryForm
                {
                    Width = 300, Height = 230, StartPosition = FormStartPosition.CenterScreen,
                    TopMost = true, ShowInTaskbar = false
                };
                using var scene = new DrawingScene();
                using var panel = new DrawingPanel { Clip = MicroSugar.Mxui.Rendering.DrawingGeometry.Parse("F0 M0 0H100V100H0Z M30 30H70V70H30Z") };
                using var button = new DrawingButton { Width = 100, Height = 100, AutomationName = "Clipped button" };
                scene.Children.Add(panel); panel.Children.Add(button);
                using var mount = new WinFormsDrawingSceneMount(form, scene, new Rect(0, 0, 120, 120));
                panel.Arrange(new Rect(0, 0, 100, 100)); button.Arrange(new Rect(0, 0, 100, 100));
                form.Shown += (_, _) =>
                {
                    // Raise the shown window without activation, then verify the exact query points below.
                    MicroSugar.Mxui.ContractTests.WindowsCompositionHandoverTests.BringToFront(form);
                    form.Refresh(); var control = form.Controls[0]; var scale = control.DeviceDpi / 96d;
                    ready.TrySetResult((form, control.Handle,
                        control.PointToScreen(new System.Drawing.Point((int)(10 * scale), (int)(10 * scale))),
                        control.PointToScreen(new System.Drawing.Point((int)(50 * scale), (int)(50 * scale)))));
                };
                Application.Run(form);
            }
            catch (Exception error) { failure = error; ready.TrySetException(error); }
        });
        ui.SetApartmentState(ApartmentState.STA); ui.Start();
        var (window, handle, inside, hole) = ready.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        try
        {
            var root = AutomationElement.FromHandle(handle);
            Assert.AreEqual(handle, WindowFromPoint(inside), "The button test point is covered.");
            Assert.AreEqual(handle, WindowFromPoint(hole), "The clip hole test point is covered.");
            Assert.AreEqual("Clipped button", AutomationElement.FromPoint(new System.Windows.Point(inside.X, inside.Y)).Current.Name);
            Assert.AreEqual(root, AutomationElement.FromPoint(new System.Windows.Point(hole.X, hole.Y)));
        }
        finally
        {
            window.BeginInvoke((Action)(() => window.Close())); Assert.IsTrue(ui.Join(TimeSpan.FromSeconds(10)));
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
    [TestMethod]
    public void DataGridUiaSupportsIndexedFarCellSelectionAndEditing()
    {
        Exception? failure = null;
        var ready = new TaskCompletionSource<(Form, IntPtr)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ui = new Thread(() =>
        {
            try
            {
                using var form = new Form { Width = 640, Height = 400 };
                using var scene = new DrawingScene(); using var appearance = AntDesignStyles.Attach(scene);
                using var grid = new DrawingDataGrid { Width = 600, Height = 320, AutomationName = "Inventory", FrozenColumnCount = 1 };
                var models = Enumerable.Range(0, 1000).Select(i => new GridRow { Name = "Row " + i }).ToArray();
                for (var i = 0; i < 32; i++) grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Column " + i, Width = GridLength.Pixels(120),
                    Binding = new DrawingDataGridValueAccessor<GridRow, string>(row => row.Name, (row, value) => row.Name = value, DrawingDataGridValueParsers.String) });
                grid.ItemsSource = models; scene.Children.Add(grid);
                using var mount = new WinFormsDrawingSceneMount(form, scene, new Rect(0, 0, 600, 320));
                grid.Arrange(new Rect(0, 0, 600, 320));
                form.Shown += (_, _) => { form.Refresh(); ready.TrySetResult((form, form.Controls[0].Handle)); };
                Application.Run(form);
            }
            catch (Exception error) { failure = error; ready.TrySetException(error); }
        });
        ui.SetApartmentState(ApartmentState.STA); ui.Start();
        var (window, handle) = ready.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        try
        {
            var root = AutomationElement.FromHandle(handle);
            var table = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataGrid));
            Assert.IsNotNull(table); Assert.AreEqual("Inventory", table.Current.Name);
            var pattern = (GridPattern)table.GetCurrentPattern(GridPattern.Pattern);
            Assert.AreEqual(1000, pattern.Current.RowCount); Assert.AreEqual(32, pattern.Current.ColumnCount);
            var cell = pattern.GetItem(999, 31); Assert.IsNotNull(cell);
            var item = (GridItemPattern)cell.GetCurrentPattern(GridItemPattern.Pattern);
            Assert.AreEqual(999, item.Current.Row); Assert.AreEqual(31, item.Current.Column);
            Assert.AreEqual(table, item.Current.ContainingGrid);
            var selected = (SelectionItemPattern)cell.GetCurrentPattern(SelectionItemPattern.Pattern);
            selected.Select(); Assert.IsTrue(selected.Current.IsSelected);
            var value = (ValuePattern)cell.GetCurrentPattern(ValuePattern.Pattern); Assert.IsFalse(value.Current.IsReadOnly);
            Assert.AreEqual("Row 999", value.Current.Value); value.SetValue("Updated 中文"); Assert.AreEqual("Updated 中文", value.Current.Value);
        }
        finally
        {
            window.BeginInvoke((Action)(() => window.Close())); Assert.IsTrue(ui.Join(TimeSpan.FromSeconds(10)));
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
    private sealed class GridRow { public string Name { get; set; } = ""; }
    [TestMethod]
    public void ChoiceControlsExposeLiveCheckedMixedAndRadioStates() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel(); using var scene = new DrawingScene();
        using var check = new DrawingCheckBox { Content = "Mixed", IsChecked = null, IsThreeState = true };
        using var first = new DrawingRadioButton { Content = "A" }; using var second = new DrawingRadioButton { Content = "B" };
        scene.Children.Add(check); scene.Children.Add(first); scene.Children.Add(second);
        check.Arrange(new Rect(0, 0, 100, 24)); first.Arrange(new Rect(0, 24, 100, 24)); second.Arrange(new Rect(0, 48, 100, 24));
        using var mount = new WinFormsDrawingSceneMount(container, scene, new Rect(0, 0, 140, 80));
        var root = container.Controls[0].AccessibilityObject;
        var mixed = root.GetChild(0)!; var a = root.GetChild(1)!; var b = root.GetChild(2)!;
        Assert.AreEqual(AccessibleRole.CheckButton, mixed.Role);
        Assert.IsTrue((mixed.State & AccessibleStates.Mixed) != 0);
        mixed.DoDefaultAction(); Assert.AreEqual(false, check.IsChecked);
        Assert.AreEqual(AccessibleRole.RadioButton, a.Role);
        a.DoDefaultAction(); Assert.IsTrue((a.State & AccessibleStates.Checked) != 0);
        b.DoDefaultAction(); Assert.IsFalse((a.State & AccessibleStates.Checked) != 0);
        Assert.IsTrue((b.State & AccessibleStates.Checked) != 0);
        check.IsEnabled = false; mixed.DoDefaultAction(); Assert.AreEqual(false, check.IsChecked);
    });

    [TestMethod]
    public void DirectMountExposesLiveButtonSemanticsAndAction() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel();
        using var scene = new DrawingScene();
        using var layer = new DrawingPanel();
        using var button = new DrawingButton { Content = "Save" };
        layer.Arrange(new Rect(10, 5, 100, 50));
        button.Arrange(new Rect(4, 3, 60, 24));
        layer.Children.Add(button); scene.Children.Add(layer);
        var clicks = 0; button.Click += (_, _) => clicks++;
        using var mount = new WinFormsDrawingSceneMount(container, scene, new Rect(0, 0, 140, 80));
        var native = container.Controls[0].AccessibilityObject;
        Assert.AreEqual(1, native.GetChildCount());
        var accessible = native.GetChild(0)!;
        Assert.AreEqual(AccessibleRole.PushButton, accessible.Role);
        Assert.AreEqual("Save", accessible.Name);
        Assert.AreEqual(native, accessible.Parent);
        Assert.IsTrue((accessible.State & AccessibleStates.Focusable) != 0);
        Assert.IsFalse((accessible.State & AccessibleStates.Unavailable) != 0);
        // Accessibility exposes enclosing screen pixels, including fractional edges.
        var view = container.Controls[0];
        var scale = view.DeviceDpi / 96d;
        var expected = System.Drawing.Rectangle.FromLTRB(
            (int)Math.Floor(14 * scale), (int)Math.Floor(8 * scale),
            (int)Math.Ceiling(74 * scale), (int)Math.Ceiling(32 * scale));
        Assert.AreEqual(expected.Width, accessible.Bounds.Width);
        Assert.AreEqual(expected.Height, accessible.Bounds.Height);
        Assert.AreEqual(view.RectangleToScreen(expected), accessible.Bounds);
        accessible.DoDefaultAction(); Assert.AreEqual(1, clicks);

        button.AutomationName = "Save document";
        Assert.AreEqual("Save document", accessible.Name);
        button.IsEnabled = false;
        Assert.IsTrue((accessible.State & AccessibleStates.Unavailable) != 0);
        accessible.DoDefaultAction(); Assert.AreEqual(1, clicks);
        button.IsEnabled = true;
        button.IsVisible = false;
        Assert.AreEqual(0, native.GetChildCount());
        accessible.DoDefaultAction(); Assert.AreEqual(1, clicks);
        button.IsVisible = true;
        Assert.AreSame(accessible, native.GetChild(0));
        mount.Dispose();
        Assert.AreEqual(0, native.GetChildCount());
        accessible.DoDefaultAction(); Assert.AreEqual(1, clicks);
    });

    [TestMethod]
    public void SemanticTreeTracksVisualChildrenAndTransformedBounds() => Sta(() =>
    {
        using var scene = new DrawingScene();
        using var layer = new DrawingPanel();
        using var button = new DrawingButton { Content = "Action" };
        scene.Children.Add(layer); layer.Children.Add(button);
        layer.Arrange(new Rect(10, 20, 100, 50));
        button.Arrange(new Rect(2, 3, 30, 12));
        button.RenderTransform = MicroSugar.Mxui.Rendering.DrawingTransform.Translation(5, 4);
        Assert.AreSame(button, DrawingSemanticTree.GetChildren(scene).Single());
        Assert.AreEqual(new Rect(17, 27, 30, 12), DrawingSemanticTree.GetBounds(scene, button));
        layer.IsVisible = false;
        Assert.AreEqual(0, DrawingSemanticTree.GetChildren(scene).Count);
        Assert.IsNull(DrawingSemanticTree.GetBounds(scene, button));
    });

    [TestMethod]
    public void ImageIsExposedAsNonInvokableGraphicOnlyWhenNamed() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel();
        using var scene = new DrawingScene();
        using var image = new DrawingImageView();
        image.Arrange(new Rect(8, 9, 40, 30));
        scene.Children.Add(image);
        using var mount = new WinFormsDrawingSceneMount(container, scene, new Rect(0, 0, 100, 80));
        var native = container.Controls[0].AccessibilityObject;
        Assert.AreEqual(0, native.GetChildCount());

        image.AlternativeText = "Route map";
        Assert.AreEqual(1, native.GetChildCount());
        var accessible = native.GetChild(0)!;
        Assert.AreEqual(AccessibleRole.Graphic, accessible.Role);
        Assert.AreEqual("Route map", accessible.Name);
        Assert.IsNull(accessible.DefaultAction);
        Assert.IsFalse((accessible.State & AccessibleStates.Focusable) != 0);
        image.IsDecorative = true;
        Assert.AreEqual(0, native.GetChildCount());
        Assert.IsNull(accessible.Name);
    });

    [TestMethod]
    public void TextBoxExposesLiveValueReadOnlyStateAndEditableValue() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel();
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A😀B", AutomationName = "Search" };
        box.Arrange(new Rect(8, 9, 120, 30));
        scene.Children.Add(box);
        using var mount = new WinFormsDrawingSceneMount(container, scene, new Rect(0, 0, 160, 60));
        var native = container.Controls[0].AccessibilityObject;
        var accessible = native.GetChild(0)!;
        Assert.AreEqual(AccessibleRole.Text, accessible.Role);
        Assert.AreEqual("Search", accessible.Name);
        Assert.AreEqual("A😀B", accessible.Value);
        accessible.Value = "中文";
        Assert.AreEqual("中文", box.Text);
        Assert.IsTrue(box.Undo());
        Assert.AreEqual("A😀B", accessible.Value);
        box.IsReadOnly = true;
        Assert.IsTrue((accessible.State & AccessibleStates.ReadOnly) != 0);
        accessible.Value = "blocked";
        Assert.AreEqual("A😀B", box.Text);
        mount.Dispose();
        Assert.IsNull(accessible.Value);
        accessible.Value = "stale";
        Assert.AreEqual("A😀B", box.Text);
    });

    [TestMethod]
    public void UiaTextPatternIsRegisteredForDrawingTextBox()
    {
        var ready = new TaskCompletionSource<(Form Form, IntPtr Handle)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        Exception? failure = null;
        var clicks = 0;
        var ui = new Thread(() =>
        {
            try
            {
                using var form = new Form { Width = 240, Height = 140 };
                using var scene = new DrawingScene();
                using var appearance = AntDesignStyles.Attach(scene);
                using var box = new DrawingTextBox { Text = "A😀B", AutomationName = "Search" };
                using var button = new DrawingButton { Content = "Submit" };
                box.Arrange(new Rect(8, 9, 160, 30));
                button.Arrange(new Rect(8, 48, 100, 30));
                button.Click += (_, _) => Interlocked.Increment(ref clicks);
                scene.Children.Add(box); scene.Children.Add(button);
                using var mount = new WinFormsDrawingSceneMount(form, scene, new Rect(0, 0, 200, 90));
                form.Shown += (_, _) => { form.Refresh(); ready.TrySetResult((form, form.Controls[0].Handle)); };
                Application.Run(form);
            }
            catch (Exception error) { failure = error; ready.TrySetException(error); }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        var (window, handle) = ready.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        try
        {
            var root = AutomationElement.FromHandle(handle);
            Assert.AreEqual(ControlType.Pane, root.Current.ControlType,
                "WM_GETOBJECT should return the drawing UIA fragment root.");
            AutomationElement? edit;
            try
            {
                edit = root.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            }
            catch (System.Runtime.InteropServices.COMException error)
            { Assert.Fail($"UIA fragment query failed: 0x{error.HResult:X8}"); throw; }
            Assert.IsNotNull(edit, "The drawing text box must be a UIA Edit fragment.");
            var pattern = (TextPattern)edit.GetCurrentPattern(TextPattern.Pattern);
            Assert.AreEqual("A😀B", pattern.DocumentRange.GetText(-1));
            Assert.AreEqual(1, pattern.GetSelection().Length);
            Assert.IsGreaterThan(0, pattern.DocumentRange.GetBoundingRectangles().Length,
                "A painted text box should expose character geometry to UIA.");
            var firstCharacter = pattern.DocumentRange;
            Assert.AreEqual(-2, firstCharacter.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, -2));
            Assert.AreEqual("A", firstCharacter.GetText(-1));
            firstCharacter.Select();
            Assert.AreEqual("A", pattern.GetSelection()[0].GetText(-1));

            var value = (ValuePattern)edit.GetCurrentPattern(ValuePattern.Pattern);
            value.SetValue("中文");
            Assert.AreEqual("中文", value.Current.Value);
            Assert.AreEqual("中文", pattern.DocumentRange.GetText(-1));

            var action = root.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            Assert.IsNotNull(action, "Existing drawing buttons must remain visible to UIA.");
            ((InvokePattern)action.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            Assert.AreEqual(1, Volatile.Read(ref clicks));
        }
        finally
        {
            window.BeginInvoke((Action)(() => window.Close()));
            Assert.IsTrue(ui.Join(TimeSpan.FromSeconds(10)));
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private sealed class PointQueryForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint WindowFromPoint(System.Drawing.Point point);

    private static void Sta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception error) { failure = error; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
