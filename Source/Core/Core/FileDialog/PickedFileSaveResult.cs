using System;

namespace MicroSugar.Mxui;

/// <summary>内容提交的结果；与 FileDialogResult 的“用户选取/取消”分开。</summary>
public enum PickedFileSaveStatus
{
    Unsupported,
    Saved,
    DownloadRequested,
    Canceled,
    Failed,
}

/// <summary>保存失败保留原始异常供诊断，不把错误伪装成取消或成功。</summary>
public sealed class PickedFileSaveResult
{
    public PickedFileSaveResult(PickedFileSaveStatus status, Exception? error = null)
    {
        Status = status;
        Error = error;
    }

    public PickedFileSaveStatus Status { get; }
    public Exception? Error { get; }
}
