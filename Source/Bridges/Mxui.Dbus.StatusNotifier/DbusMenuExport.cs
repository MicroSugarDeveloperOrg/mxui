using Tmds.DBus.Protocol;

namespace MicroSugar.Mxui.StatusNotifier;

internal sealed class DbusMenuExport : IPathMethodHandler
{
    private const string Interface = StatusNotifierContract.MenuInterface;
    private static readonly ReadOnlyMemory<byte> Introspection = """
        <interface name="com.canonical.dbusmenu">
          <method name="GetLayout"><arg type="i" direction="in"/><arg type="i" direction="in"/><arg type="as" direction="in"/><arg type="u" direction="out"/><arg type="(ia{sv}av)" direction="out"/></method>
          <method name="GetGroupProperties"><arg type="ai" direction="in"/><arg type="as" direction="in"/><arg type="a(ia{sv})" direction="out"/></method>
          <method name="GetProperty"><arg type="i" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="out"/></method>
          <method name="Event"><arg type="i" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="in"/><arg type="u" direction="in"/></method>
          <method name="EventGroup"><arg type="a(isvu)" direction="in"/><arg type="ai" direction="out"/></method>
          <method name="AboutToShow"><arg type="i" direction="in"/><arg type="b" direction="out"/></method>
          <method name="AboutToShowGroup"><arg type="ai" direction="in"/><arg type="ai" direction="out"/><arg type="ai" direction="out"/></method>
          <signal name="LayoutUpdated"><arg type="u"/><arg type="i"/></signal>
          <signal name="ItemsPropertiesUpdated"><arg type="a(ia{sv})"/><arg type="a(ias)"/></signal>
        </interface>
        """u8.ToArray();

    private readonly DBusConnection _connection;
    private readonly DbusMenuService _menu;

    public string Path => StatusNotifierContract.MenuPath;
    public bool HandlesChildPaths => false;

    internal DbusMenuExport(DBusConnection connection, DbusMenuService menu)
    {
        _connection = connection;
        _menu = menu;
        menu.LayoutUpdated += EmitLayoutUpdated;
        menu.ItemsPropertiesUpdated += EmitItemsPropertiesUpdated;
    }

    public async ValueTask HandleMethodAsync(MethodContext context)
    {
        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml([Introspection]);
            return;
        }
        var request = context.Request;
        if (request.InterfaceAsString != Interface) return;

        var reader = request.GetBodyReader();
        try
        {
            switch ((request.MemberAsString, request.SignatureAsString))
            {
                case ("GetLayout", "iias"):
                    var (revision, layout) = await _menu.GetLayoutAsync(reader.ReadInt32(), reader.ReadInt32(),
                        reader.ReadArrayOfString()).ConfigureAwait(false);
                    ReplyLayout(context, revision, layout);
                    break;
                case ("GetGroupProperties", "aias"):
                    var properties = await _menu.GetGroupPropertiesAsync(reader.ReadArrayOfInt32(),
                        reader.ReadArrayOfString()).ConfigureAwait(false);
                    ReplyGroupProperties(context, properties);
                    break;
                case ("GetProperty", "is"):
                    var value = await _menu.GetPropertyAsync(reader.ReadInt32(), reader.ReadString()).ConfigureAwait(false);
                    using (var reply = context.CreateReplyWriter("v"))
                    {
                        reply.WriteVariant(ToVariant(value));
                        context.Reply(reply.CreateMessage());
                    }
                    break;
                case ("Event", "isvu"):
                    var menuEvent = ReadEvent(ref reader);
                    await _menu.EventAsync(menuEvent.Id, menuEvent.EventId, menuEvent.Data, menuEvent.Timestamp).ConfigureAwait(false);
                    using (var reply = context.CreateReplyWriter(null))
                        context.Reply(reply.CreateMessage());
                    break;
                case ("EventGroup", "a(isvu)"):
                    var events = new List<DbusMenuEvent>();
                    var end = reader.ReadArrayStart(DBusType.Struct);
                    while (reader.HasNext(end))
                    {
                        reader.AlignStruct();
                        events.Add(ReadEvent(ref reader));
                    }
                    var rejected = await _menu.EventGroupAsync(events.ToArray()).ConfigureAwait(false);
                    using (var reply = context.CreateReplyWriter("ai"))
                    {
                        reply.WriteArray(rejected);
                        context.Reply(reply.CreateMessage());
                    }
                    break;
                case ("AboutToShow", "i"):
                    var changed = await _menu.AboutToShowAsync(reader.ReadInt32()).ConfigureAwait(false);
                    using (var reply = context.CreateReplyWriter("b"))
                    {
                        reply.WriteBool(changed);
                        context.Reply(reply.CreateMessage());
                    }
                    break;
                case ("AboutToShowGroup", "ai"):
                    var (updates, errors) = await _menu.AboutToShowGroupAsync(reader.ReadArrayOfInt32()).ConfigureAwait(false);
                    using (var reply = context.CreateReplyWriter("aiai"))
                    {
                        reply.WriteArray(updates);
                        reply.WriteArray(errors);
                        context.Reply(reply.CreateMessage());
                    }
                    break;
            }
        }
        catch (KeyNotFoundException error)
        {
            context.ReplyError("com.canonical.dbusmenu.Error.InvalidMenuItem", error.Message);
        }
    }

    private static DbusMenuEvent ReadEvent(ref Reader reader)
        => new(reader.ReadInt32(), reader.ReadString(), reader.ReadVariantValue(), reader.ReadUInt32());

    private static void ReplyLayout(MethodContext context, uint revision, DbusMenuLayoutNode node)
    {
        var writer = context.CreateReplyWriter("u(ia{sv}av)");
        try
        {
            writer.WriteUInt32(revision);
            WriteLayout(ref writer, node);
            context.Reply(writer.CreateMessage());
        }
        finally { writer.Dispose(); }
    }

    private static void WriteLayout(ref MessageWriter writer, DbusMenuLayoutNode node)
    {
        writer.WriteStructureStart();
        writer.WriteInt32(node.Id);
        writer.WriteDictionary(node.Properties.Select(ToVariant));
        var children = writer.WriteArrayStart(DBusType.Variant);
        foreach (DbusMenuLayoutNode child in node.Children)
        {
            writer.WriteSignature("(ia{sv}av)");
            WriteLayout(ref writer, child);
        }
        writer.WriteArrayEnd(children);
    }

    private static void ReplyGroupProperties(MethodContext context, DbusMenuItemProperties[] items)
    {
        var writer = context.CreateReplyWriter("a(ia{sv})");
        try
        {
            WriteGroupProperties(ref writer, items);
            context.Reply(writer.CreateMessage());
        }
        finally { writer.Dispose(); }
    }

    private static void WriteGroupProperties(ref MessageWriter writer, DbusMenuItemProperties[] items)
    {
        var updated = writer.WriteArrayStart(DBusType.Struct);
        foreach (var item in items)
        {
            writer.WriteStructureStart();
            writer.WriteInt32(item.Id);
            writer.WriteDictionary(item.Properties.Select(ToVariant));
        }
        writer.WriteArrayEnd(updated);
    }

    private static KeyValuePair<string, VariantValue> ToVariant(KeyValuePair<string, object> property)
        => new(property.Key, ToVariant(property.Value));

    private static VariantValue ToVariant(object value) => value switch
    {
        string text => text,
        bool boolean => boolean,
        int number => number,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    private void EmitLayoutUpdated(uint revision, int parent)
    {
        using var writer = _connection.GetMessageWriter();
        writer.WriteSignalHeader(path: Path, @interface: Interface, member: "LayoutUpdated", signature: "ui");
        writer.WriteUInt32(revision);
        writer.WriteInt32(parent);
        _connection.TrySendMessage(writer.CreateMessage());
    }

    private void EmitItemsPropertiesUpdated(DbusMenuItemProperties[] changed, DbusMenuRemovedProperties[] removed)
    {
        var writer = _connection.GetMessageWriter();
        try
        {
            writer.WriteSignalHeader(path: Path, @interface: Interface, member: "ItemsPropertiesUpdated", signature: "a(ia{sv})a(ias)");
            WriteGroupProperties(ref writer, changed);
            var start = writer.WriteArrayStart(DBusType.Struct);
            foreach (var item in removed)
            {
                writer.WriteStructureStart();
                writer.WriteInt32(item.Id);
                writer.WriteArray(item.Properties);
            }
            writer.WriteArrayEnd(start);
            _connection.TrySendMessage(writer.CreateMessage());
        }
        finally { writer.Dispose(); }
    }
}
