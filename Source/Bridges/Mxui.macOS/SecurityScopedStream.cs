namespace MicroSugar.Mxui.macOS;

/// <summary>
/// 把一条 <c>FileStream</c> 与一次 <c>StartAccessingSecurityScopedResource()</c> <b>配成一对</b>的包装流：
/// 流被 <c>Dispose</c> 时释放那条安全作用域。
///
/// <para>
/// <b>为什么配对绑在"流被释放"上</b>（iOS 与 macOS 同一条规则）：
/// <c>PickedFile</c> 是一个普通对象、<b>没有 <c>IDisposable</c></b>，
/// 所以"等它被释放时再 Stop"是一条<b>没有触发点</b>的约定；靠 GC 去 Stop 更不可接受
/// （安全作用域的配额有限，泄漏会耗尽）。
/// 而"进入时 Start、流 Dispose 时 Stop"把配对绑在一个<b>必然发生</b>的动作上。
/// 这也正是契约里"<c>OpenReadAsync</c> 可重复调用、每次返回新流"为什么是必须的 ——
/// 每次调用各自配对，互不影响。
/// </para>
///
/// <para>
/// ⚠️ <b>本文件在 iOS 与 macOS 两个桥里各有一份</b>（两个工程是独立的程序集，
/// 桥之间不互相引用 —— 分层上只允许各桥依赖 <c>Core</c>）。
/// 两处内容必须一致；要改就一起改。
/// </para>
/// </summary>
internal sealed class SecurityScopedStream : Stream
{
    private readonly Stream _inner;
    private readonly Action _releaseScope;
    private bool _disposed;

    /// <param name="inner">真正的那条流（<c>FileStream</c>）。</param>
    /// <param name="releaseScope">
    /// 释放安全作用域的动作。**只在还没释放过时被调用一次** ——
    /// <c>StopAccessingSecurityScopedResource</c> 与 Start 必须一一对应，多调一次就是别人的作用域被关掉。
    /// </param>
    public SecurityScopedStream(Stream inner, Action releaseScope)
    {
        _inner = inner;
        _releaseScope = releaseScope;
    }

    public override bool CanRead => true;
    public override bool CanSeek => _inner.CanSeek;
    public override bool CanWrite => false;
    public override long Length => _inner.Length;

    public override long Position
    {
        get => _inner.Position;
        set => _inner.Position = value;
    }

    public override void Flush() => _inner.Flush();

    public override int Read(byte[] buffer, int offset, int count)
        => _inner.Read(buffer, offset, count);

    public override long Seek(long offset, SeekOrigin origin)
        => _inner.Seek(offset, origin);

    /// <summary>只读流：写与改长度一律不支持（契约要的是"只读流"）。</summary>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <summary>只读流：写不支持。</summary>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (_disposed)
        {
            base.Dispose(disposing);
            return;
        }

        _disposed = true;

        try
        {
            if (disposing) _inner.Dispose();
        }
        finally
        {
            // 无论内层流关得成不成功，作用域都必须还回去 ——
            // 否则一次失败就会永久占掉一个配额。
            if (disposing) _releaseScope();
            base.Dispose(disposing);
        }
    }
}
