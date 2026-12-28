namespace MicroSugar.Mxui.Input;

public sealed class SoftKeyboardCandidate
{
    public string Text { get; }
    public int ConsumedLength { get; }
    public SoftKeyboardCandidate(string text, int consumedLength)
    {
        if (string.IsNullOrEmpty(text)) throw new ArgumentException(nameof(text));
        if (consumedLength <= 0) throw new ArgumentOutOfRangeException(nameof(consumedLength));
        Text = text; ConsumedLength = consumedLength;
    }
}
public sealed class SoftKeyboardCandidatePage
{
    public IReadOnlyList<SoftKeyboardCandidate> Candidates { get; }
    public bool HasMore { get; }
    public SoftKeyboardCandidatePage(IEnumerable<SoftKeyboardCandidate> candidates, bool hasMore = false)
    { Candidates = Array.AsReadOnly((candidates ?? throw new ArgumentNullException(nameof(candidates))).ToArray()); HasMore = hasMore; }
    public static SoftKeyboardCandidatePage Empty { get; } = new(Array.Empty<SoftKeyboardCandidate>());
}
/// <summary>Stateless lookup; each keyboard owns its preedit, target identity and cancellation.</summary>
public interface ISoftKeyboardInputMethod
{
    Task<SoftKeyboardCandidatePage> GetCandidatesAsync(string preedit, int page, int pageSize, CancellationToken cancellationToken);
}
