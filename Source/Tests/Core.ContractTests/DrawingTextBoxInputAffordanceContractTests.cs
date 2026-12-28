using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Core input affordances (InnerLeft/RightContent, clear, password toggle, count) usable by any theme.</summary>
[TestClass]
public class DrawingTextBoxInputAffordanceContractTests
{
    [TestMethod]
    public void DerivedStateFollowsTextPasswordAndSwitches()
    {
        using var box = new DrawingTextBox();
        Assert.IsFalse(box.IsClearButtonVisible);
        box.AllowClear = true; box.Text = "ab";
        Assert.IsTrue(box.IsClearButtonVisible, "Allowed and there is text to clear.");
        box.IsReadOnly = true; box.InvalidateVisual();
        Assert.IsFalse(box.IsClearButtonVisible, "Read-only text cannot be cleared.");
        box.IsReadOnly = false; box.Text = ""; box.InvalidateVisual();
        Assert.IsFalse(box.IsClearButtonVisible, "Nothing to clear.");

        Assert.IsFalse(box.IsPasswordToggleVisible);
        box.IsPassword = true; box.InvalidateVisual();
        Assert.IsTrue(box.IsPasswordToggleVisible);
        box.ShowPasswordToggle = false;
        Assert.IsFalse(box.IsPasswordToggleVisible);

        box.IsPassword = false; box.Text = "é😀x"; box.InvalidateVisual();
        Assert.AreEqual(3, box.TextElementCount, "Counted in user-perceived characters.");
        Assert.AreEqual("3", box.CountText);
        box.CountLimit = 2;
        Assert.AreEqual("3 / 2", box.CountText); Assert.IsTrue(box.IsCountLimitExceeded);
        box.CountLimit = 5;
        Assert.IsFalse(box.IsCountLimitExceeded);
    }

    [TestMethod]
    public void InputAssistAliasesAreTheCoreProperties()
    {
        using var box = new DrawingTextBox();
        InputAssist.SetPrefix(box, "¥"); InputAssist.SetSuffix(box, "元");
        InputAssist.SetAllowClear(box, true); InputAssist.SetShowCount(box, true); InputAssist.SetCountLimit(box, 10);
        InputAssist.SetShowPasswordToggle(box, false);
        Assert.AreEqual("¥", box.InnerLeftContent); Assert.AreEqual("元", box.InnerRightContent);
        Assert.IsTrue(box.AllowClear); Assert.IsTrue(box.ShowCount); Assert.AreEqual(10, box.CountLimit); Assert.IsFalse(box.ShowPasswordToggle);
        Assert.AreSame(DrawingTextBox.InnerLeftContentProperty, InputAssist.PrefixProperty);
    }

    [TestMethod]
    public void ACoreOnlyTemplateGetsAffixesAndTheClearActionWithoutTheAntDesignLibrary()
    {
        // <DockPanel><ContentPresenter Dock=Left Content={TemplateBinding InnerLeftContent}/>
        //   <Button Dock=Right IsVisible={TemplateBinding IsClearButtonVisible} Command={TemplateBinding ClearCommand}/>
        //   <TextBoxPresenter x:Name=PART_TextPresenter/></DockPanel>
        var template = new DrawingControlTemplate(_ =>
        {
            var dock = new DrawingDockPanel();
            var prefix = new DrawingContentPresenter(); DrawingDockPanel.SetDock(prefix, Dock.Left);
            var clear = new DrawingButton { Content = "×" }; DrawingDockPanel.SetDock(clear, Dock.Right);
            dock.Children.Add(prefix); dock.Children.Add(clear); dock.Children.Add(new DrawingTextBoxPresenter());
            return dock;
        }, context =>
        {
            var dock = (DrawingDockPanel)context.Root;
            context.RegisterName("PART_Prefix", dock.Children[0]); context.RegisterName("PART_Clear", dock.Children[1]);
            context.RegisterName("PART_TextPresenter", dock.Children[2]);
            context.Bind((DrawingElement)dock.Children[0], DrawingContentPresenter.ContentProperty, DrawingTextBox.InnerLeftContentProperty);
            context.Bind((DrawingElement)dock.Children[1], DrawingElement.IsVisibleProperty, DrawingTextBox.IsClearButtonVisibleProperty);
        });
        using var scene = new DrawingScene(); scene.OnLoaded();
        using var box = new DrawingTextBox { Template = template, InnerLeftContent = "@", AllowClear = true, Width = 200, Height = 32 };
        scene.Children.Add(box); box.Arrange(new Rect(0, 0, 200, 32)); box.UpdateLayout();
        var names = box.TemplateNameScope!;
        var prefix = names.Get<DrawingContentPresenter>("PART_Prefix"); var clear = names.Get<DrawingButton>("PART_Clear");
        Assert.AreEqual("@", prefix.Content);
        Assert.IsFalse(clear.IsVisible, "Nothing to clear yet.");
        box.Text = "hello"; box.UpdateLayout();
        Assert.IsTrue(clear.IsVisible);
        clear.Command = box.ClearCommand; clear.OnClick();
        Assert.AreEqual("", box.Text, "The core ClearCommand clears.");
        Assert.IsFalse(clear.IsVisible);
        scene.Children.Remove(box);
    }
}
