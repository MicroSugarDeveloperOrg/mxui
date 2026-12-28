namespace MicroSugar.Mxui.DrawControls;

/// <summary>UI-thread message scope owned by one scene. No process-wide host, theme or timer.</summary>
public sealed class DrawingMessageService : IDisposable
{
    private readonly DrawingScene _scene;
    private readonly List<DrawingMessage> _messages = new();
    private readonly Dictionary<string, DrawingMessage> _keys = new(StringComparer.Ordinal);
    private bool _disposed;
    private int _maxCount;
    private TimeSpan _duration = TimeSpan.FromSeconds(3);
    private double? _top;
    internal DrawingMessageService(DrawingScene scene) { _scene = scene; Messages = _messages.AsReadOnly(); }
    public IReadOnlyList<DrawingMessage> Messages { get; }
    /// <summary>Zero leaves the count unlimited. Positive limits evict the oldest message.</summary>
    public int MaxCount { get => _maxCount; set { Check(); if (value < 0) throw new ArgumentOutOfRangeException(nameof(value)); _maxCount = value; Trim(); } }
    public TimeSpan Duration { get => _duration; set { Check(); if (value < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(value)); _duration = value; } }
    /// <summary>Null lets the template's theme supply the top offset.</summary>
    public double? Top { get => _top; set { Check(); if (value is { } top && (!DrawingRangeBase.Finite(top) || top < 0)) throw new ArgumentOutOfRangeException(nameof(value)); _top = value; } }
    public DrawingMessage Information(object? content, TimeSpan? duration = null, string? key = null) => Open(content, MessageKind.Information, duration, key);
    public DrawingMessage Success(object? content, TimeSpan? duration = null, string? key = null) => Open(content, MessageKind.Success, duration, key);
    public DrawingMessage Warning(object? content, TimeSpan? duration = null, string? key = null) => Open(content, MessageKind.Warning, duration, key);
    public DrawingMessage Error(object? content, TimeSpan? duration = null, string? key = null) => Open(content, MessageKind.Error, duration, key);
    public DrawingMessage Loading(object? content, TimeSpan? duration = null, string? key = null) => Open(content, MessageKind.Loading, duration, key);
    public DrawingMessage Open(object? content, MessageKind kind = MessageKind.Information, TimeSpan? duration = null, string? key = null)
    {
        Check();
        var lifetime = duration ?? Duration;
        if (lifetime < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));
        if (kind < MessageKind.Information || kind > MessageKind.Loading) throw new ArgumentOutOfRangeException(nameof(kind));
        if (key is not null && string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A message key cannot be empty.", nameof(key));
        if (key is not null && _keys.TryGetValue(key, out var current))
        {
            current.Content = content; current.Kind = kind; current.Duration = lifetime;
            if (Top is { } updatedTop) current.Top = updatedTop;
            if (!current.IsOpen && !current.Show(_scene)) throw new InvalidOperationException("The message scope is not available.");
            current.RestartDuration(); return current;
        }
        var message = new DrawingMessage { Content = content, Kind = kind, Duration = lifetime, Key = key };
        if (Top is { } top) message.Top = top;
        _messages.Add(message); if (key is not null) _keys.Add(key, message);
        message.Closed += Closed; message.Disposed += Closed;
        try
        {
            if (!message.Show(_scene)) throw new InvalidOperationException("The message scope is not available.");
            Trim(); return message;
        }
        catch { Remove(message); throw; }
    }
    public bool Destroy(string key)
    {
        Check();
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (!_keys.TryGetValue(key, out var message)) return false;
        message.CloseImmediately(false); return true;
    }
    public void DestroyAll() { Check(); CloseAll(); }
    private void Trim() { while (_maxCount > 0 && _messages.Count > _maxCount) _messages[0].CloseImmediately(false); }
    private void Closed(object? sender, EventArgs args) { if (sender is DrawingMessage message) Remove(message); }
    private void Remove(DrawingMessage message)
    {
        message.Closed -= Closed; message.Disposed -= Closed;
        _messages.Remove(message);
        if (message.Key is { } key && _keys.TryGetValue(key, out var current) && ReferenceEquals(current, message)) _keys.Remove(key);
        if (!message.IsDisposed) message.Dispose();
    }
    private void CloseAll()
    {
        var cleanup = new DrawingNotificationBatch();
        foreach (var message in _messages.ToArray()) cleanup.Run(() => message.CloseImmediately(false));
        cleanup.ThrowIfAny();
    }
    private void Check() { if (_disposed || _scene.IsDisposed) throw new ObjectDisposedException(nameof(DrawingMessageService)); }
    public void Dispose() { if (_disposed) return; _disposed = true; CloseAll(); }
}

public static class DrawingMessages
{
    public static DrawingMessageService For(IDrawingElement context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (context.IsDisposed) throw new ObjectDisposedException(nameof(context));
        return (DrawingTree.GetVisualRoot(context) as DrawingScene ?? throw new InvalidOperationException("A message context must belong to a DrawingScene.")).Messages;
    }
}
