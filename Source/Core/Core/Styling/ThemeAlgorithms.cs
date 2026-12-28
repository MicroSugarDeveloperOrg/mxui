using System.Collections.ObjectModel;

namespace MicroSugar.Mxui;

/// <summary>Algorithms only calculate immutable data; they never create controls or renderer resources.</summary>
public interface IThemeAlgorithm<TSeed>
{
    ThemeTokenSnapshot Generate(TSeed seed, ThemeAlgorithmContext context);
}

public abstract class ThemeTokenKey
{
    private protected ThemeTokenKey(string name, Type valueType)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A namespaced token name is required.", nameof(name));
        Name = name; ValueType = valueType;
    }
    public string Name { get; }
    public Type ValueType { get; }
}

/// <summary>Use immutable values (Color, numbers, strings, or immutable application data).</summary>
public sealed class ThemeTokenKey<T> : ThemeTokenKey
{
    private readonly Func<T, bool>? _validate;
    public ThemeTokenKey(string name) : this(name, null) { }
    public ThemeTokenKey(string name, Func<T, bool>? validate) : base(name, typeof(T)) => _validate = validate;
    public void Validate(T value)
    { if (_validate?.Invoke(value) == false) throw new ArgumentException($"Invalid value for theme token '{Name}'.", nameof(value)); }
}

/// <summary>Defensively copied token table. Token values must themselves be immutable.</summary>
public sealed class ThemeTokenSnapshot
{
    internal readonly IReadOnlyDictionary<string, (ThemeTokenKey Key, object? Value)> Entries;
    internal ThemeTokenSnapshot(Dictionary<string, (ThemeTokenKey Key, object? Value)> entries)
        => Entries = new ReadOnlyDictionary<string, (ThemeTokenKey Key, object? Value)>(new Dictionary<string, (ThemeTokenKey Key, object? Value)>(entries, StringComparer.Ordinal));
    public static ThemeTokenSnapshot Empty { get; } = new(new(StringComparer.Ordinal));
    public int Count => Entries.Count;
    public bool TryGet<T>(ThemeTokenKey<T> key, out T value)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (Entries.TryGetValue(key.Name, out var entry))
        {
            if (entry.Key.ValueType != key.ValueType) throw new ArgumentException("Token name already has a different value type.", nameof(key));
            value = (T)entry.Value!; return true;
        }
        value = default!; return false;
    }
    public T Get<T>(ThemeTokenKey<T> key) => TryGet(key, out var value) ? value : throw new KeyNotFoundException(key.Name);
}

public sealed class ThemeTokenBuilder
{
    private readonly Dictionary<string, (ThemeTokenKey Key, object? Value)> _entries = new(StringComparer.Ordinal);
    public ThemeTokenBuilder Set<T>(ThemeTokenKey<T> key, T value)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        key.Validate(value);
        SetCore(key, value); return this;
    }
    private void SetCore(ThemeTokenKey key, object? value)
    {
        if (_entries.TryGetValue(key.Name, out var old) && old.Key.ValueType != key.ValueType)
            throw new ArgumentException("Token name already has a different value type.", nameof(key));
        _entries[key.Name] = (key, value);
    }
    public ThemeTokenBuilder Merge(ThemeTokenSnapshot snapshot)
    {
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        foreach (var entry in snapshot.Entries.Values) SetCore(entry.Key, entry.Value);
        return this;
    }
    public ThemeTokenSnapshot Build() => new(_entries);
}

public sealed class ThemeAlgorithmContext
{
    public ThemeAlgorithmContext(ThemeVariant variant, ThemeTokenSnapshot? input = null)
    {
        Variant = variant ?? throw new ArgumentNullException(nameof(variant));
        Input = input ?? ThemeTokenSnapshot.Empty;
    }
    public ThemeVariant Variant { get; }
    public ThemeTokenSnapshot Input { get; }
}

/// <summary>Explicit, ordered composition. Later algorithms override earlier tokens, without reflection or discovery.</summary>
public sealed class ThemeAlgorithmPipeline<TSeed> : IThemeAlgorithm<TSeed>
{
    private readonly IThemeAlgorithm<TSeed>[] _algorithms;
    public ThemeAlgorithmPipeline(params IThemeAlgorithm<TSeed>[] algorithms)
    {
        if (algorithms is null) throw new ArgumentNullException(nameof(algorithms));
        _algorithms = (IThemeAlgorithm<TSeed>[])algorithms.Clone();
        if (Array.Exists(_algorithms, algorithm => algorithm is null)) throw new ArgumentException("Null algorithm.", nameof(algorithms));
    }
    public ThemeTokenSnapshot Generate(TSeed seed, ThemeAlgorithmContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        var tokens = context.Input;
        foreach (var algorithm in _algorithms)
            tokens = new ThemeTokenBuilder().Merge(tokens).Merge(algorithm.Generate(seed, new(context.Variant, tokens))
                ?? throw new InvalidOperationException("Algorithm returned a null snapshot.")).Build();
        return tokens;
    }
}
