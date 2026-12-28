using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.SampleDesignVerification;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

/// <summary>A closing popup is input-disabled without an IsEnabled change; controls inside must re-match their
/// :disabled styles (template parts included), as they do for a disabled ancestor.</summary>
[TestClass]
public sealed class PopupClosingInputStateTests
{
    private static byte LabelAlpha(DrawingButton button) => DrawingTemplatedControl.EnumerateGeneratedTree(button)
        .OfType<DrawingContentPresenter>().Select(p => p.Foreground).OfType<SolidColorBrush>().Min(brush => brush.Color.A);

    [TestMethod]
    public void ButtonsInAClosingModalTakeTheirDisabledStyle()
    {
        using var frame = new AntDesignInputTests.InputRasterFixture(false);
        var board = new ComponentVerificationView(); frame.Scene.Content = board; frame.Paint(TimeSpan.Zero);
        frame.Scene.IsReducedMotionPreferred = false;
        var modal = board.Modal; Assert.IsTrue(modal.Show(board.TipAnchor)); frame.Paint(TimeSpan.Zero); frame.Paint(TimeSpan.FromMilliseconds(300));
        var cancel = modal.TemplateNameScope!.Get<DrawingButton>("PART_CancelButton");
        var open = LabelAlpha(cancel);
        modal.Close(false); Assert.IsTrue(modal.IsClosing); frame.Paint(TimeSpan.Zero); frame.Paint(TimeSpan.FromMilliseconds(100));
        CollectionAssert.Contains(cancel.StyleStates.ToArray(), "disabled");
        Assert.IsTrue(LabelAlpha(cancel) < open, $"The unfocused Cancel label must move toward the disabled color while closing ({LabelAlpha(cancel)} vs {open}).");
    }
}
