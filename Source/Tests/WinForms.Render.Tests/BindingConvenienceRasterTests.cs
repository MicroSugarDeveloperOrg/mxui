using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void BindingShortcutSampleSynchronizesThroughNormalTextInputAndReattachment(bool skia)
    {
        using var f = new InputRasterFixture(skia);
        var timer = Stopwatch.StartNew(); var allocated = GC.GetAllocatedBytesForCurrentThread();
        var page = new RenderSampleStyleCompatibility(); f.Scene.Content = page; f.Paint();
        Console.WriteLine($"Binding shortcuts first frame: {timer.Elapsed.TotalMilliseconds:F2} ms, {(GC.GetAllocatedBytesForCurrentThread() - allocated) / 1048576d:F2} MiB");
        var fields = SelectWalk(page.BindingShortcuts).OfType<DrawingTextBox>().ToArray();
        Assert.AreEqual(2, fields.Length);
        f.Click(fields[0]); fields[0].Selection = new(0, fields[0].Text.Length);
        timer.Restart(); f.Scene.OnTextInput(new TextInputEventArgs("快捷绑定")); f.Paint();
        Console.WriteLine($"Binding shortcuts input: {timer.Elapsed.TotalMilliseconds:F2} ms");
        Assert.IsTrue(fields.All(field => field.Text == "快捷绑定"));
        var labels = SelectWalk(page.BindingShortcuts).OfType<DrawingTextBlock>().Select(text => text.Text).ToArray();
        CollectionAssert.Contains(labels, "逻辑父级: 快捷绑定");
        CollectionAssert.Contains(labels, "祖先 DataContext: 快捷绑定");
        CollectionAssert.Contains(labels, "XAML #name: 快捷绑定");
        f.Click(fields[1]); fields[1].Selection = new(0, fields[1].Text.Length);
        f.Scene.OnTextInput(new TextInputEventArgs("反向写回")); f.Paint();
        Assert.AreEqual("反向写回", page.BindingEditor.Text);
        f.Scene.Content = null; f.Scene.Content = page; f.Paint();
        page.BindingEditor.Text = "重新挂载"; f.Paint();
        Assert.AreEqual("重新挂载", fields[1].Text);
        Assert.IsTrue(SelectWalk(page.BindingShortcuts).OfType<DrawingTextBlock>().Any(text => text.Text == "祖先 DataContext: 重新挂载"));
    }
}
