namespace MicroSugar.Mxui;

/// <summary>
/// 将工作调度到平台 UI 线程的抽象。
/// </summary>
public interface IMxuiDispatcher
{
    /// <summary>
    /// 当前调用方不在 UI 线程，执行 UI 操作前需要调用 Invoke 或 InvokeAsync。
    /// </summary>
    bool IsInvokeRequired { get; }

    /// <summary>在 UI 线程执行操作；实现不得要求调用方同步等待 UI 队列。</summary>
    void Invoke(Action action);

    /// <summary>在 UI 线程执行操作，并在其完成后返回任务。</summary>
    Task InvokeAsync(Action action, CancellationToken cancellationToken = default);

    /// <summary>在 UI 线程执行操作，并返回操作结果。</summary>
    Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default);

    /// <summary>在 UI 线程执行异步操作，并返回操作结果。</summary>
    Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default);
}
