using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.SampleDesignVerification;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod, DataRow(SecondEngine.On)]
    public void ComponentMotionTokensControlRealTimelinesAndZeroDurationDoesNotDeferClose(bool skia)
    {
        using var frame = new InputRasterFixture(skia); var board = new ComponentVerificationView(); frame.Scene.Content = board; frame.Paint();
        frame.Scene.IsReducedMotionPreferred = false;
        board.Resources.SetToken(AntDesignComponentTokens.SwitchMotionDuration, TimeSpan.FromMilliseconds(400));
        board.Resources.SetToken(AntDesignComponentTokens.SliderMotionDuration, TimeSpan.FromMilliseconds(400));
        board.Resources.SetToken(AntDesignComponentTokens.MenuMotionDuration, TimeSpan.FromMilliseconds(400));
        var toggle = board.Toggle.TemplateNameScope!.Get<AntDesignSwitchPresenter>("PART_Switch");
        var slider = board.Slider.TemplateNameScope!.Get<AntDesignSliderPresenter>("PART_Track");
        var menu = board.Menu.TemplateNameScope!.Get<AntDesignMenuPresenter>("PART_ItemsPresenter");
        board.Toggle.IsChecked = true; board.Menu.IsInlineCollapsed = true; slider.IsActive = true; frame.Paint(TimeSpan.Zero);
        frame.Paint(TimeSpan.FromMilliseconds(200));
        Assert.IsTrue(toggle.ThumbPosition > 0 && toggle.ThumbPosition < 1); Assert.IsTrue(menu.CollapseProgress > 0 && menu.CollapseProgress < 1);
        Assert.IsTrue(slider.HandleScale > 1 && slider.HandleScale < slider.ActiveScale);
        // Changing a timing token affects the next interaction, preserving the captured timeline.
        board.Resources.SetToken(AntDesignComponentTokens.SwitchMotionDuration, TimeSpan.FromMilliseconds(800));
        frame.Paint(TimeSpan.FromMilliseconds(200)); Assert.AreEqual(1d, toggle.ThumbPosition); Assert.AreEqual(1d, menu.CollapseProgress);
        board.Resources.SetToken(AntDesignComponentTokens.SwitchMotionDuration, TimeSpan.Zero);
        board.Resources.SetToken(AntDesignComponentTokens.MenuMotionDuration, TimeSpan.Zero);
        board.Toggle.IsChecked = false; board.Menu.IsInlineCollapsed = false; frame.Paint(TimeSpan.Zero);
        Assert.AreEqual(0d, toggle.ThumbPosition); Assert.IsFalse(toggle.IsAnimating); Assert.AreEqual(0d, menu.CollapseProgress); Assert.IsFalse(menu.IsAnimating);
        slider.HandleScale = 1.75; slider.IsActive = false; frame.Paint(TimeSpan.Zero); Assert.AreEqual(1.75, slider.HandleScale);
        board.Resources.SetToken(AntDesignComponentTokens.DrawerMotionDuration, TimeSpan.Zero);
        board.Resources.SetToken(AntDesignComponentTokens.OverlayMotionDuration, TimeSpan.Zero);
        board.Resources.SetToken(AntDesignComponentTokens.ToolTipMotionDuration, TimeSpan.Zero);
        Assert.IsTrue(board.Drawer.Show(board.TipAnchor)); frame.Paint(TimeSpan.Zero); Assert.IsTrue(((DrawingElement)board.Drawer.TemplateRoot!).RenderTransform.IsIdentity);
        board.Drawer.Close(false); Assert.IsFalse(board.Drawer.IsClosing); Assert.IsNull(board.Drawer.VisualParent);
        Assert.IsTrue(board.Modal.Show(board.TipAnchor)); frame.Paint(TimeSpan.Zero); board.Modal.Close(false); Assert.IsFalse(board.Modal.IsClosing);
        Assert.IsTrue(board.Tip.ShowAt(board.TipAnchor)); frame.Paint(TimeSpan.Zero); board.Tip.Close(false); Assert.IsFalse(board.Tip.IsClosing);
        frame.Scene.AnimationsEnabled = false; board.Toggle.IsChecked = true; frame.Paint(TimeSpan.Zero); Assert.AreEqual(1d, toggle.ThumbPosition); Assert.IsFalse(toggle.IsAnimating);
    }

    [TestMethod, DataRow(SecondEngine.On)]
    public void OptionalPopupShadowCanUpdateAndWithdrawWithoutReplacingItsTemplate(bool skia)
    {
        using var frame = new InputRasterFixture(skia); var board = new ComponentVerificationView(); frame.Scene.Content = board; frame.Paint();
        board.Select.IsDropDownOpen = true; frame.Paint(); var part = (AntDesignSelectPopupPresenter)board.Select.DropDownPopup.TemplateRoot!;
        var template = board.Select.DropDownPopup.TemplateRoot;
        var shadow = new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 4, 10, color: Color.FromArgb(80, 20, 40, 120)));
        board.Resources.SetToken(AntDesignComponentTokens.SelectShadow, shadow); frame.Paint();
        Assert.AreSame(template, board.Select.DropDownPopup.TemplateRoot);
        Assert.IsTrue(part.LocalInkBounds is { } ink && ink.Left < 0 && ink.Bottom > part.LayoutRect.Height);
        board.Resources.SetToken(AntDesignComponentTokens.SelectShadow, DrawingBoxShadowCollection.Empty); frame.Paint();
        Assert.AreEqual(new Rect(0, 0, part.LayoutRect.Width, part.LayoutRect.Height), part.LocalInkBounds);
        board.Resources.RemoveToken(AntDesignComponentTokens.SelectShadow); frame.Paint(); Assert.AreSame(template, board.Select.DropDownPopup.TemplateRoot);
        Assert.IsTrue(part.LocalInkBounds is { Left: < 0 });
        board.Select.IsDropDownOpen = false;
        Assert.IsTrue(board.Modal.Show(board.TipAnchor)); frame.Paint();
        var overlay = (AntDesignOverlayBorder)board.Modal.TemplateRoot!;
        board.Resources.SetToken(AntDesignComponentTokens.OverlayShadow, shadow); frame.Paint();
        var local = new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 12, 48, color: Color.FromArgb(80, 0, 0, 0)));
        overlay.BoxShadow = local; frame.Paint();
        Assert.AreSame(local, overlay.BoxShadow);
        Assert.AreEqual(DrawingBoxShadowRasterCache.GetInkBounds(new Rect(0, 0, overlay.LayoutRect.Width, overlay.LayoutRect.Height), local, Math.Max(frame.Info.ScaleX, frame.Info.ScaleY)), overlay.LocalInkBounds);
        overlay.ShadowEnabled = false; frame.Paint(); Assert.AreSame(local, overlay.BoxShadow);
        overlay.ClearValue(DrawingBorder.BoxShadowProperty); frame.Paint();
        Assert.AreEqual(new Rect(0, 0, overlay.LayoutRect.Width, overlay.LayoutRect.Height), overlay.LocalInkBounds);
        board.Modal.Close(false);
    }
}
