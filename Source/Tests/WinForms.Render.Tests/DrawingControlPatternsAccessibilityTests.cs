using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.WinForms.DrawControls;
namespace MicroSugar.Mxui.WinForms.Render.Tests;
[TestClass]
public class DrawingControlPatternsAccessibilityTests
{
    [TestMethod]
    public void LegacyRangeAndDisclosurePeersExposeLiveStatesAndGuardReadonlyWrites()
    {
        Exception? failure = null;
        var thread = new Thread(() => {
            try {
                using var form = new Form(); using var scene = new DrawingScene(null);
                using var slider = new DrawingSlider { Theme = null, Minimum = 0, Maximum = 100, Value = 25, AutomationName = "Volume" };
                using var progress = new DrawingProgressBar { Theme = null, Value = 50 };
                using var disclosure = new DrawingExpander { Theme = null, Header = "Details" };
                scene.Children.Add(slider); scene.Children.Add(progress); scene.Children.Add(disclosure);
                using var mount = new WinFormsDrawingSceneMount(form, scene, new Rect(0, 0, 300, 200));
                slider.Arrange(new Rect(0,0,100,30)); progress.Arrange(new Rect(0,40,100,30)); disclosure.Arrange(new Rect(0,80,100,30));
                var root = form.Controls[0].AccessibilityObject;
                var range = root.GetChild(0)!; var readOnly = root.GetChild(1)!; var expanded = root.GetChild(2)!;
                Assert.AreEqual(AccessibleRole.Slider, range.Role); Assert.AreEqual("Volume", range.Name);
                Assert.AreEqual(25d.ToString(System.Globalization.CultureInfo.CurrentCulture), range.Value);
                range.Value = 40d.ToString(System.Globalization.CultureInfo.CurrentCulture); Assert.AreEqual(40d, slider.Value);
                slider.IsEnabled = false; range.Value = "70"; Assert.AreEqual(40d, slider.Value); Assert.IsTrue((range.State & AccessibleStates.Unavailable) != 0);
                Assert.IsTrue((readOnly.State & AccessibleStates.ReadOnly) != 0); readOnly.Value = "60"; Assert.AreEqual(50d, progress.Value);
                Assert.IsTrue((expanded.State & AccessibleStates.Collapsed) != 0); expanded.DoDefaultAction(); Assert.IsTrue(disclosure.IsExpanded);
                Assert.IsTrue((expanded.State & AccessibleStates.Expanded) != 0); Assert.IsFalse((expanded.State & AccessibleStates.Checked) != 0);
            } catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)));
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
