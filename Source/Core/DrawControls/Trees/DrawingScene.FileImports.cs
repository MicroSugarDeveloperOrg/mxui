using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed class DrawingFileImportEventArgs(FileImportBatch files, Point position) : EventArgs
{
    /// <summary>Borrowed for this callback. Retain before awaiting or storing.</summary>
    public FileImportBatch Files { get; } = files;
    public Point Position { get; } = position;
    public bool Handled { get; set; }
}
public sealed partial class DrawingScene : IDrawingFileImportHost
{
    public static readonly BindableProperty<DrawingScene, ICommand?> FileImportCommandProperty =
        BindableProperty<DrawingScene, ICommand?>.Create(nameof(FileImportCommand), defaultValue: null);
    /// <summary>Receives a borrowed FileImportBatch. Retain it synchronously before asynchronous work.</summary>
    public ICommand? FileImportCommand { get => GetValue(FileImportCommandProperty); set => SetValue(FileImportCommandProperty, value); }
    public event EventHandler<DrawingFileImportEventArgs>? FileImportRequested;
    public bool CanImportFiles(DragData data, Point position)
    {
        if (IsDisposed || !IsInputEnabled || data.Files.Count == 0 && !data.Data.Contains(TransferUriList.Format)) return false;
        try { using var batch = FileImportBatch.FromDrop(data); return batch.Files.Count > 0 && (FileImportRequested is not null || FileImportCommand?.CanExecute(batch) == true); }
        catch { return false; }
    }
    public bool ImportFiles(DragData data, Point position)
    {
        if (!CanImportFiles(data, position)) return false;
        using var batch = FileImportBatch.FromDrop(data);
        var args = new DrawingFileImportEventArgs(batch, position); FileImportRequested?.Invoke(this, args);
        if (!args.Handled && FileImportCommand is { } command && command.CanExecute(batch)) { command.Execute(batch); args.Handled = true; }
        return args.Handled;
    }
}
