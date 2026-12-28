using Tmds.DBus.Protocol;

namespace MicroSugar.Mxui.PortalTheme;

/// <summary>Reads the XDG Portal color scheme and watches changes on the session bus.</summary>
internal sealed class PortalThemeClient : IDisposable
{
    private readonly object _gate = new();
    private DBusConnection? _connection;
    private IDisposable? _subscription;
    private Action<string>? _onChanged;
    private long _watchGeneration;
    private bool _disposed;

    public async Task<bool> StartAsync(Action<string> onChanged)
    {
        long generation;
        lock (_gate)
        {
            if (_disposed) return false;
            _onChanged = onChanged;
            if (_connection is not null) return true;
            generation = ++_watchGeneration;
        }

        if (DBusAddress.Session is not { } address) return false;
        DBusConnection? candidate = null;
        IDisposable? subscription = null;
        try
        {
            var connection = candidate = new DBusConnection(address);
            await connection.ConnectAsync().ConfigureAwait(false);
            subscription = await connection.AddMatchAsync(new MatchRule
            {
                Type = MessageType.Signal,
                Sender = PortalSettingsContract.Service,
                Interface = PortalSettingsContract.Interface,
                Path = PortalSettingsContract.Path,
                Member = "SettingChanged",
                Arg0 = PortalSettingsContract.AppearanceNamespace
            }, ReadSettingChanged, notification =>
            {
                if (notification.HasValue && notification.Value is { } scheme)
                    OnSettingChanged(connection, scheme);
            }, emitOnCapturedContext: false).ConfigureAwait(false);

            lock (_gate)
            {
                if (_disposed || generation != _watchGeneration) return false;
                _connection = connection;
                _subscription = subscription;
                candidate = null;
                subscription = null;
            }
            return true;
        }
        catch { return false; }
        finally { Release(subscription, candidate); }
    }

    public Task StopAsync()
    {
        Retire(dispose: false);
        return Task.CompletedTask;
    }

    public void Dispose() => Retire(dispose: true);

    private void Retire(bool dispose)
    {
        IDisposable? subscription;
        DBusConnection? connection;
        lock (_gate)
        {
            _disposed |= dispose;
            _watchGeneration++;
            subscription = _subscription;
            connection = _connection;
            _subscription = null;
            _connection = null;
            _onChanged = null;
        }
        Release(subscription, connection);
    }

    private static void Release(IDisposable? subscription, DBusConnection? connection)
    {
        try { subscription?.Dispose(); } catch { }
        try { connection?.Dispose(); } catch { }
    }

    public async Task<string?> ReadColorSchemeAsync()
    {
        DBusConnection? connection;
        lock (_gate)
        {
            if (_disposed) return null;
            connection = _connection;
        }

        try
        {
            if (connection is not null) return await ReadAsync(connection).ConfigureAwait(false);
            if (DBusAddress.Session is not { } address) return null;
            using var transient = new DBusConnection(address);
            var connect = transient.ConnectAsync().AsTask();
            if (await Task.WhenAny(connect, Task.Delay(250)).ConfigureAwait(false) != connect)
            {
                _ = ObserveLate(connect);
                return null;
            }

            await connect.ConfigureAwait(false);
            var read = ReadAsync(transient);
            if (await Task.WhenAny(read, Task.Delay(250)).ConfigureAwait(false) != read)
            {
                _ = ObserveLate(read);
                return null;
            }
            return await read.ConfigureAwait(false);
        }
        catch { return null; }
    }

    private static Task<string?> ReadAsync(DBusConnection connection)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(PortalSettingsContract.Service, PortalSettingsContract.Path,
            PortalSettingsContract.Interface, member: "ReadOne", signature: "ss");
        writer.WriteString(PortalSettingsContract.AppearanceNamespace);
        writer.WriteString(PortalSettingsContract.ColorSchemeKey);
        return connection.CallMethodAsync(writer.CreateMessage(),
            static (message, _) => message.SignatureAsString == "v" ? Decode(message.GetBodyReader().ReadVariantValue()) : null);
    }

    private static string? ReadSettingChanged(Message message, object? _)
    {
        if (message.SignatureAsString != "ssv") return null;
        var reader = message.GetBodyReader();
        if (reader.ReadString() != PortalSettingsContract.AppearanceNamespace ||
            reader.ReadString() != PortalSettingsContract.ColorSchemeKey) return null;
        return Decode(reader.ReadVariantValue());
    }

    private static string? Decode(VariantValue value) => value.Type switch
    {
        VariantValueType.UInt32 => PortalColorScheme.Decode(value.GetUInt32()),
        VariantValueType.String => PortalColorScheme.Decode(value.GetString()),
        _ => null
    };

    private void OnSettingChanged(DBusConnection connection, string scheme)
    {
        Action<string>? callback;
        lock (_gate) callback = ReferenceEquals(_connection, connection) ? _onChanged : null;
        // Exceptions from event subscribers must not disconnect the protocol observer.
        try { callback?.Invoke(scheme); } catch { }
    }

    private static async Task ObserveLate(Task task)
    {
        try { await task.ConfigureAwait(false); } catch { }
    }
}
