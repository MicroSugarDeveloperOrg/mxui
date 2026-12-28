using Tmds.DBus.Protocol;

namespace MicroSugar.Mxui.StatusNotifier;

internal sealed class StatusNotifierItemExport : IPathMethodHandler
{
    private const string Interface = StatusNotifierContract.ItemInterface;
    private static readonly ReadOnlyMemory<byte> Introspection = """
        <interface name="org.kde.StatusNotifierItem">
          <property name="Category" type="s" access="read"/>
          <property name="Id" type="s" access="read"/>
          <property name="Title" type="s" access="read"/>
          <property name="Status" type="s" access="read"/>
          <property name="IconName" type="s" access="read"/>
          <property name="IconThemePath" type="s" access="read"/>
          <property name="IconPixmap" type="a(iiay)" access="read"/>
          <property name="Menu" type="o" access="read"/>
          <property name="ItemIsMenu" type="b" access="read"/>
          <method name="Activate"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
          <method name="ContextMenu"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
          <signal name="NewIcon"/>
          <signal name="NewTitle"/>
          <signal name="NewStatus"><arg type="s"/></signal>
          <signal name="NewToolTip"/>
        </interface>
        """u8.ToArray();
    private static readonly string[] PropertyNames =
    [
        "Category", "Id", "Title", "Status", "IconName", "IconThemePath", "IconPixmap", "Menu", "ItemIsMenu",
    ];

    private readonly DBusConnection _connection;
    private readonly StatusNotifierItem _item;

    public string Path => StatusNotifierContract.ItemPath;
    public bool HandlesChildPaths => false;

    internal StatusNotifierItemExport(DBusConnection connection, StatusNotifierItem item)
    {
        _connection = connection;
        _item = item;
        item.NewIcon += () => Emit("NewIcon");
        item.NewTitle += () => Emit("NewTitle");
        item.NewStatus += status => Emit("NewStatus", status);
        item.NewToolTip += () => Emit("NewToolTip");
    }

    public async ValueTask HandleMethodAsync(MethodContext context)
    {
        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml([Introspection]);
            return;
        }

        var request = context.Request;
        var reader = request.GetBodyReader();
        if (request.InterfaceAsString == Interface && request.SignatureAsString == "ii")
        {
            switch (request.MemberAsString)
            {
                case "Activate":
                    await _item.ActivateAsync(reader.ReadInt32(), reader.ReadInt32()).ConfigureAwait(false);
                    break;
                case "ContextMenu":
                    await _item.ContextMenuAsync(reader.ReadInt32(), reader.ReadInt32()).ConfigureAwait(false);
                    break;
                default:
                    return;
            }
            using var reply = context.CreateReplyWriter(null);
            context.Reply(reply.CreateMessage());
            return;
        }

        if (!context.IsPropertiesInterfaceRequest) return;
        switch ((request.MemberAsString, request.SignatureAsString))
        {
            case ("GetAll", "s") when reader.ReadString() == Interface:
                ReplyProperties(context, await _item.GetAllAsync().ConfigureAwait(false), null);
                break;
            case ("Get", "ss") when reader.ReadString() == Interface:
                var property = reader.ReadString();
                if (!PropertyNames.Contains(property))
                {
                    context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", property);
                    return;
                }
                ReplyProperties(context, await _item.GetAllAsync().ConfigureAwait(false), property);
                break;
        }
    }

    private static void ReplyProperties(MethodContext context, StatusNotifierItemProperties properties, string? property)
    {
        var writer = context.CreateReplyWriter(property is null ? "a{sv}" : "v");
        try
        {
            if (property is null)
            {
                var start = writer.WriteArrayStart(DBusType.DictEntry);
                foreach (var name in PropertyNames)
                {
                    writer.WriteDictionaryEntryStart();
                    writer.WriteString(name);
                    WriteProperty(ref writer, properties, name);
                }
                writer.WriteArrayEnd(start);
            }
            else
            {
                WriteProperty(ref writer, properties, property);
            }
            context.Reply(writer.CreateMessage());
        }
        finally { writer.Dispose(); }
    }

    private static void WriteProperty(ref MessageWriter writer, StatusNotifierItemProperties properties, string name)
    {
        if (name == "IconPixmap")
        {
            writer.WriteSignature("a(iiay)");
            var start = writer.WriteArrayStart(DBusType.Struct);
            foreach (var pixmap in properties.IconPixmap)
            {
                writer.WriteStructureStart();
                writer.WriteInt32(pixmap.Width);
                writer.WriteInt32(pixmap.Height);
                writer.WriteArray(pixmap.Data);
            }
            writer.WriteArrayEnd(start);
            return;
        }

        VariantValue value = name switch
        {
            "Category" => properties.Category,
            "Id" => properties.Id,
            "Title" => properties.Title,
            "Status" => properties.Status,
            "IconName" => properties.IconName,
            "IconThemePath" => properties.IconThemePath,
            "Menu" => properties.Menu,
            "ItemIsMenu" => properties.ItemIsMenu,
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
        writer.WriteVariant(value);
    }

    private void Emit(string member, string? status = null)
    {
        using var writer = _connection.GetMessageWriter();
        writer.WriteSignalHeader(path: Path, @interface: Interface, member: member, signature: status is null ? null : "s");
        if (status is not null) writer.WriteString(status);
        _connection.TrySendMessage(writer.CreateMessage());
    }
}
