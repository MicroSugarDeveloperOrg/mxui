namespace MicroSugar.Mxui;

/// <summary>
/// 文本输入内容变化的事件参数 —— 平台上报的<b>最终值</b>的如实转述。
///
/// <para>
/// <b>「平台报上来的就是最终值」</b>（与 <see cref="IScrollViewer"/> 的偏移上报同一条契约）：
/// 平台会在自己的输入管道里做过滤（MaxLength 截断、只读拒绝、IME 提交），
/// 报进 <see cref="ITextBox.OnTextChanged"/> 的就是它落下来的文本 ——
/// 实现方必须<b>原样接受</b>，不得二次加工。订阅方要的也是这一份：
/// <see cref="Text"/> 就是 <see cref="ITextBox.Text"/> 在本次回调里的值。
/// </para>
///
/// <para>
/// <b>参数是「平台有什么就报什么」，不要求非空</b>：与 <see cref="ClickEventArgs"/>
/// 同一立场 —— 早期无参调用点（第三方桥 / 程序化触发）会自然写出
/// <c>OnTextChanged(null)</c>，接收方（<c>TextBox</c>）必须容错补参。
/// </para>
/// </summary>
public sealed class TextChangedEventArgs : EventArgs
{
    /// <summary>变化后的完整文本（平台的最终值，非增量）。</summary>
    public string Text { get; }

    /// <summary>平台原始事件对象（如 WinForms EventArgs / DOM Event）——
    /// 需要按下层原生细节时读它（代价是平台耦合）。可能为 <c>null</c>。</summary>
    public object? NativeEvent { get; }

    /// <summary>平台原始参数（如 .NET 事件的事件参数）——与 <see cref="NativeEvent"/> 同一立场。可能为 <c>null</c>。</summary>
    public object? NativeArgs { get; }

    public TextChangedEventArgs(string text, object? nativeEvent = null, object? nativeArgs = null)
    {
        Text = text ?? throw new ArgumentNullException(nameof(text));
        NativeEvent = nativeEvent;
        NativeArgs = nativeArgs;
    }
}
