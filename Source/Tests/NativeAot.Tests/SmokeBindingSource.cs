using System.ComponentModel;

namespace MicroSugar.Mxui.AotSmoke;

internal sealed class SmokeBindingSource : INotifyPropertyChanged
{
    private string? _caption;
    private SmokeBindingProfile? _profile;
    public string? Caption
    {
        get => _caption;
        set
        {
            _caption = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Caption)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public SmokeBindingProfile? Profile
    {
        get => _profile;
        set
        {
            _profile = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Profile)));
        }
    }
}

internal sealed class SmokeBindingProfile : INotifyPropertyChanged
{
    private string? _caption;
    public int PropertyChangedSubscriberCount => PropertyChanged?.GetInvocationList().Length ?? 0;
    public string? Caption
    {
        get => _caption;
        set
        {
            _caption = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Caption)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

internal static class SmokeBindingConverters
{
    public static double? Length(string? text, double extra) => text is null ? null : text.Length + extra;
    public static string? AppendNullable(string? text, string? suffix) => text is null ? null : text + suffix;
    public static string? Prefix(string? text, string prefix) => text is null ? null : prefix + text;
    public static string? Unprefix(string? text, string prefix) => text is null ? null :
        text.StartsWith(prefix, StringComparison.Ordinal) ? text.Substring(prefix.Length) : text;
}
