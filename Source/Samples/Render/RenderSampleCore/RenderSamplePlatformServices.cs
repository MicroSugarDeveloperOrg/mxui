using System.IO;
using System.Text;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>All host entries register providers; this shared page owns the demonstration and its state.</summary>
public sealed class RenderSamplePlatformServices : DrawingStack
{
    readonly DrawingTextBlock _status = new() { Wrapping = Rendering.TextLayoutWrapping.Wrap };
    readonly CancellationTokenSource _lifetime = new();
    PickedFile? _picked;
    PickedFileBookmark? _bookmark;
    DrawingScene? _importScene;
    ImportedFile? _lastImport;
    FileExportBatch? _export;
    readonly DrawingTextBlock _fileDragLabel = new() { Text = "准备文件后，选中这段文字并 Alt 拖出（移动端长按选区）", IsSelectable = true, Wrapping = Rendering.TextLayoutWrapping.Wrap };
    Func<IDrawingDataTransferSource, DataTransferPackage, FileExportBatch?>? _oldFileFactory;
    Input.ModifierKeys? _oldModifiers;
    public RenderSamplePlatformServices()
    {
        Spacing = 12;
        Loaded += (_, _) => AttachImports(); Unloaded += (_, _) => DetachImports();
        Children.Add(new DrawingTextBlock { Text = "平台服务：能力不代表权限。浏览器系统打开必须直接由点击触发；书签可能失效。", Wrapping = Rendering.TextLayoutWrapping.Wrap });
        Button("系统打开 https://example.com", async () =>
        {
            var result = await MxuiApplication.SharedApplication.GetExternalOpen().OpenAsync(new(ExternalOpenKind.Uri, "https://example.com/"), _lifetime.Token);
            Show($"系统打开：{result.Status} {result.Message}");
        });
        Button("选择文件并记录可选书签", () => PickAsync(FileDialogMode.Open));
        Button("选择目录并枚举", () => PickAsync(FileDialogMode.SelectFolder));
        Button("选择保存目标", () => PickAsync(FileDialogMode.Save));
        Button("恢复最近的书签", async () =>
        {
            var provider = MxuiApplication.SharedApplication.GetPickedFileBookmarks();
            if (_bookmark is null || provider is null) { Show("没有可恢复的书签/平台能力。"); return; }
            _picked = await provider.RestoreAsync(_bookmark, _lifetime.Token); Show(_picked is null ? "授权失效或无法恢复，请重新选择。" : "已恢复：" + _picked.Name);
        });
        Button("原子保存示例内容（不降级覆盖）", async () =>
        {
            if (_picked is null) { Show("请先选择保存目标。"); return; }
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Mxui shared atomic save example"));
            var result = await _picked.SaveAtomicallyAsync(stream, _lifetime.Token); Show($"原子保存：{result.Status}");
        });
        Button("读取剪贴板图片并报告尺寸", async () =>
        {
            var clipboard = MxuiApplication.SharedApplication.Clipboard;
            if ((clipboard.GetCapabilities() & ClipboardCapabilities.ReadImage) == 0) { Show("平台未支持剪贴板图片读取。"); return; }
            var image = await clipboard.GetImageAsync(); Show(image is null ? "没有可读取的图片或权限不足。" : $"图片：{image.PixelWidth} × {image.PixelHeight}");
        });
        Button("导入剪贴板文件／URI（首项最多 2 MiB）", async () =>
        {
            using var files = await MxuiApplication.SharedApplication.Clipboard.GetFileImportsAsync(_lifetime.Token);
            if (files is null || files.Files.Count == 0) { Show("没有可导入的文件／URI 或系统拒绝访问。"); return; }
            await ReadImportAsync(files);
        });
        Button("按需生成两个文件快照（不改源文件）", async () =>
        {
            var app = MxuiApplication.SharedApplication;
            using var first = new ImportedFile("Mxui-note.txt", contentType: "text/plain", openReadAsync: _ => Task.FromResult<Stream?>(new MemoryStream(Encoding.UTF8.GetBytes("Mxui file transfer / 中文"))));
            using var second = new ImportedFile("Mxui-data.json", contentType: "application/json", openReadAsync: _ => Task.FromResult<Stream?>(new MemoryStream(Encoding.UTF8.GetBytes("{\"framework\":\"Mxui\"}"))));
            var prepared = await FileExportBatch.CreateAsync(app.GetFileImports(), new[] { first, second }, cancellationToken: _lifetime.Token);
            if (IsDisposed) { prepared.Dispose(); return; }
            _export?.Dispose(); _export = prepared; _fileDragLabel.Selection = new(0, _fileDragLabel.Text?.Length ?? 0);
            Show("已生成两个有界文件快照，可复制或从下面选区拖出；源文件不删除。");
        });
        Button("将已准备文件发布到系统剪贴板", async () =>
        {
            var clipboard = MxuiApplication.SharedApplication.Clipboard;
            if (_export is null) { Show("请先准备文件。"); return; }
            Show(!clipboard.CanPublishFiles() ? "当前平台没有文件列表剪贴板发布能力（浏览器仍可拖动 File）。" : await clipboard.SetFilesAsync(_export, _lifetime.Token) ? "已发布文件；应用运行期间保留快照。" : "系统拒绝文件发布。");
        });
        Children.Add(_fileDragLabel);
        Button("模拟撤销最近导入，重新选择文件恢复", async () =>
        {
            if (_lastImport is null) { Show("请先导入一个文件。"); return; }
            _lastImport.Revoke();
            using var recovered = await MxuiApplication.SharedApplication.GetFileImports().RecoverReadAccessAsync(_lastImport, FileImportStatus.Revoked, _lifetime.Token);
            if (!IsDisposed && recovered.File is { } file) { _lastImport.Dispose(); _lastImport = file.Retain(); }
            Show("重新授权：" + recovered.Status + "；原句柄保持撤销，替换使用新句柄。");
        });
        Children.Add(new DrawingTextBlock { Text = "可将文件或 URI 拖到此页面：文件按读取预算导入，纯 URI 默认拒绝打开；示例不会自动联网或启动外部程序。", Wrapping = Rendering.TextLayoutWrapping.Wrap });
        Button("显式切换跟随系统 UI 偏好", () =>
        {
            if (MxuiApplication.SharedApplication is IDrawingUiPreferencePolicyHost host)
            { host.DrawingUiPreferencePolicy = host.DrawingUiPreferencePolicy == DrawingUiPreferencePolicy.None ? DrawingUiPreferencePolicy.All : DrawingUiPreferencePolicy.None; Show("策略：" + host.DrawingUiPreferencePolicy); }
            return Task.CompletedTask;
        });
        Children.Add(_status);
    }
    void Button(string caption, Func<Task> action)
    {
        var button = new DrawingButton { Content = caption };
        button.Click += async (_, _) => { try { await action(); } catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { } catch (Exception error) { Show(error.Message); } };
        Children.Add(button);
    }
    async Task PickAsync(FileDialogMode mode)
    {
        using var dialog = new OpenFileDialog { Mode = mode };
        var result = await dialog.ShowAsync(MxuiApplication.SharedApplication.MainView);
        if (IsDisposed) return;
        _picked = result?.Files.FirstOrDefault(); _bookmark = null;
        if (_picked is null) { Show("取消或选择器未提供结果。"); return; }
        _bookmark = await (_picked.StorageAccess?.PersistAsync(_lifetime.Token) ?? Task.FromResult<PickedFileBookmark?>(null));
        if (_picked.StorageAccess?.Directory is { } directory)
        { var items = await directory.GetItemsAsync(_lifetime.Token); Show($"目录：{_picked.Name}; {items.Count} 项；书签={_bookmark is not null}"); }
        else Show($"文件：{_picked.Name}; 书签={_bookmark is not null}; 原子保存={_picked.StorageAccess?.CanSaveAtomically == true}");
    }
    void Show(string text) { if (!IsDisposed) _status.Text = text; }
    void AttachImports()
    {
        DetachImports(); _importScene = DrawingDataTransfer.FindScene(this) as DrawingScene;
        if (_importScene is not null)
        {
            _importScene.FileImportRequested += ImportRequested;
            _oldFileFactory = _importScene.SystemDragFilesFactory; _oldModifiers = _importScene.SelectionDragModifiers;
            _importScene.SelectionDragModifiers ??= Input.ModifierKeys.Alt; _importScene.SystemDragFilesFactory = FilesForDrag;
        }
    }
    void DetachImports()
    {
        if (_importScene is not null)
        {
            _importScene.FileImportRequested -= ImportRequested;
            if (_importScene.SystemDragFilesFactory == FilesForDrag) { _importScene.SystemDragFilesFactory = _oldFileFactory; _importScene.SelectionDragModifiers = _oldModifiers; }
        }
        _importScene = null; _oldFileFactory = null;
    }
    FileExportBatch? FilesForDrag(IDrawingDataTransferSource source, DataTransferPackage data) => ReferenceEquals(source, _fileDragLabel) ? _export : _oldFileFactory?.Invoke(source, data);
    void ImportRequested(object? sender, DrawingFileImportEventArgs args)
    { var retained = args.Files.Retain(); args.Handled = true; _ = ReadOwnedImportAsync(retained); }
    async Task ReadOwnedImportAsync(FileImportBatch files)
    { using (files) { try { await ReadImportAsync(files); } catch (OperationCanceledException) { } catch (Exception error) { Show(error.Message); } } }
    async Task ReadImportAsync(FileImportBatch files)
    {
        if (files.Files.Count == 0) return;
        var first = files.Files[0];
        _lastImport?.Dispose(); _lastImport = first.Retain();
        var status = await MxuiApplication.SharedApplication.GetFileImports().CopyToAsync(first, Stream.Null, _lifetime.Token);
        if (!IsDisposed) Show($"导入 {files.Files.Count} 项；首项 {first.Name}：{status}。读取不修改文件，也不自动保留长期权限。");
    }
    protected override void OnDispose()
    { DetachImports(); _lifetime.Cancel(); _lifetime.Dispose(); _lastImport?.Dispose(); _export?.Dispose(); _picked = null; _bookmark = null; base.OnDispose(); }
}
