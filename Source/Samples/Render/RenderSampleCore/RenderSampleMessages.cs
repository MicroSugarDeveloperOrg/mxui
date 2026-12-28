using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleMessages : DrawingStack
{
    public RenderSampleMessages()
    {
        Spacing = 12;
        Children.Add(new DrawingTextBlock { Text = "顶部居中的场景全局提示：不抢占焦点，默认 3 秒关闭；悬停暂停，同 key 可更新内容。", Wrapping = TextLayoutWrapping.Wrap });
        void Add(string title, Action<DrawingMessageService> action)
        {
            var button = new DrawingButton { Content = title, Height = 40 };
            button.Command = new Command(() => action(DrawingMessages.For(this))); Children.Add(button);
        }
        Add("Information / 信息", messages => messages.Information("这是一条信息提示"));
        Add("Success / 成功", messages => messages.Success("保存成功"));
        Add("Warning / 警告", messages => messages.Warning("请检查输入内容"));
        Add("Error / 错误", messages => messages.Error("操作失败，请重试"));
        Add("Loading / 持续显示", messages => messages.Loading("正在处理…", TimeSpan.Zero, "sample.loading"));
        Add("更新 Loading → Success", messages => messages.Success("处理完成", key: "sample.loading"));
        Add("最多显示 3 条（连续点击可验证）", messages => { messages.MaxCount = 3; messages.Information("Message " + DateTime.Now.ToString("HH:mm:ss.fff")); });
        Add("长文本 / 自动换行", messages => messages.Information("这是一条较长的提示，用于观察窄视口中的文本自动换行、图标对齐和内容自适应宽度。"));
        Add("清除全部提示", messages => messages.DestroyAll());
    }
}
