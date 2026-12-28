using System.IO;

namespace MicroSugar.Mxui.Headless;

public sealed record HeadlessDialogRequest
{
    internal HeadlessDialogRequest(FileDialogOptions? file, MessageBoxOptions? message, bool queued)
        => (File, Message, WasQueued) = (file, message, queued);

    public FileDialogOptions? File { get; }
    public MessageBoxOptions? Message { get; }
    public bool WasQueued { get; }
}

public sealed class HeadlessDialogs
{
    private readonly Dictionary<FileDialogMode, Queue<string[]>> _files = new();
    private readonly Queue<MessageBoxResult> _messages = new();
    private readonly List<HeadlessDialogRequest> _requests = new();
    public IReadOnlyList<HeadlessDialogRequest> Requests => _requests.AsReadOnly();

    public void Enqueue(FileDialogMode mode, params string[] paths)
    {
        if (paths is null) throw new ArgumentNullException(nameof(paths));
        if (!Enum.IsDefined(typeof(FileDialogMode), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (paths.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("A path cannot be empty.", nameof(paths));
        if (!_files.TryGetValue(mode, out var queue)) _files.Add(mode, queue = new());
        queue.Enqueue(paths.ToArray());
    }

    public void Enqueue(MessageBoxResult result) => _messages.Enqueue(result);

    internal MessageBoxResult Show(IMessageBox box)
    {
        var options = new MessageBoxOptions
        {
            Title = box.Title, Message = box.Message, Detail = box.Detail, Buttons = box.Buttons,
            Icon = box.Icon, DefaultResult = box.DefaultResult, OkText = box.OkText,
            CancelText = box.CancelText, YesText = box.YesText, NoText = box.NoText
        };
        _requests.Add(new(null, options, _messages.Count > 0));
        return _messages.Count > 0 ? _messages.Dequeue() : MessageBoxResult.Cancel;
    }

    internal FileDialogResult Show(IFileDialog file)
    {
        var options = new FileDialogOptions
        {
            Title = file.Title, Mode = file.Mode, AllowMultiple = file.AllowMultiple,
            InitialDirectory = file.InitialDirectory, SuggestedStartLocation = file.SuggestedStartLocation,
            SuggestedFileName = file.SuggestedFileName, CommitButtonText = file.CommitButtonText,
            ViewMode = file.ViewMode, Filters = file.Filters.Select(f => f.Snapshot()).ToArray()
        };
        var queued = _files.TryGetValue(file.Mode, out var queue) && queue.Count > 0;
        _requests.Add(new(options, null, queued));
        var paths = queued ? queue!.Dequeue() : Array.Empty<string>();
        if (paths.Length > 1 && (!file.AllowMultiple || file.Mode == FileDialogMode.Save))
            throw new InvalidOperationException("Multiple paths queued for a single selection.");
        return new FileDialogResult(paths.Select(path => new PickedFile(path, Path.GetFileName(path), null, null,
            () => Task.FromResult<Stream?>(File.OpenRead(path)))));
    }
}
