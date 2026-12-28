using System.Collections.Generic;

namespace MicroSugar.Mxui;

/// <summary>
/// 一次文件对话框交互的结果。它与 <c>"用户取消"</c> 是<b>两件不同的事</b>，
/// 区分见 <see cref="Files"/>。
/// </summary>
public sealed class FileDialogResult
{
    private readonly List<PickedFile> _files;

    /// <param name="files">
    /// 用户选中的项。<b>空列表是合法的，且唯一对应"用户取消"</b>，
    /// 见 <see cref="Files"/>。
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="files"/> 为 <c>null</c>。</exception>
    public FileDialogResult(IEnumerable<PickedFile> files)
    {
        if (files is null) throw new ArgumentNullException(nameof(files));
        _files = new List<PickedFile>(files);
    }

    /// <summary>
    /// 用户选中的项。
    ///
    /// <para>
    /// <b>空列表 = 用户取消 / 关闭了对话框</b>（一个明确的、正常的答案）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么"取消"不复用 <c>null</c></b>：在能力接口里 <c>null</c> 的既有含义是
    /// <b>"没拿到结果"</b>（WebView 的截图能力就是这么用 <c>null</c> 的），
    /// 而"用户取消"是一个正常的返回。把两者并成一个值，
    /// 会让"我要区分『没这功能』和『用户不想选』"这个合理需求无法表达。
    /// 于是三条出路各占一个位，见 <see cref="IFileDialogPresenter.ShowAsync"/>。
    /// </para>
    ///
    /// <para>
    /// <b>为什么空列表在这里是安全的</b>（对照 WebView 截图能力明确要求
    /// "不要返回空数组"）：那里的空数组与"一张合法的空图"不可分；
    /// 而文件对话框<b>不存在"选中 0 个文件"这种情形</b> ——
    /// 用户要么选了至少一个，要么取消。所以空列表<b>唯一</b>对应取消，不歧义。
    /// 两处的取舍方向不同，是因为歧义性不同，不是标准不一。
    /// </para>
    /// </summary>
    public IList<PickedFile> Files => _files;

    /// <summary>用户取消了这次交互（等价于 <see cref="Files"/> 为空）。</summary>
    public bool IsCanceled => _files.Count == 0;
}
