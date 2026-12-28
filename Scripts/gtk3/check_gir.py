"""Check the pinned ABI against the installed compiled GIR on Linux arm64/x64."""
import ctypes
from pathlib import Path
import gi
gi.require_version('GIRepository', '2.0')
from gi.repository import GIRepository as gi

repo = gi.Repository.get_default()
symbols = {}
for namespace, version in [('Atk','1.0'), ('GdkPixbuf','2.0'), ('Gio','2.0'), ('Pango','1.0'), ('PangoCairo','1.0'), ('Gdk','3.0'), ('Gtk', '3.0'), ('WebKit2', '4.1'), ('JavaScriptCore','4.1'),
                           ('GObject','2.0'), ('GLib','2.0')]:
    repo.require(namespace, version, 0)
    for i in range(repo.get_n_infos(namespace)):
        item = repo.get_info(namespace, i)
        kind = item.get_type()
        if kind == gi.InfoType.FUNCTION:
            symbols[gi.function_info_get_symbol(item)] = item
        elif kind in (gi.InfoType.OBJECT, gi.InfoType.STRUCT, gi.InfoType.INTERFACE):
            family = kind.value_nick + '_info_'
            for j in range(getattr(gi, family+'get_n_methods')(item)):
                method = getattr(gi, family+'get_method')(item, j)
                symbols[gi.function_info_get_symbol(method)] = method

def lower(t):
    if gi.type_info_is_pointer(t):
        return 'p'
    tag = gi.type_info_get_tag(t)
    if tag == gi.TypeTag.INTERFACE:
        info = gi.type_info_get_interface(t)
        if info.get_type() == gi.InfoType.CALLBACK:
            return 'p'
        if info.get_type() in (gi.InfoType.ENUM, gi.InfoType.FLAGS):
            return 'i'
    return {'float':'f', 'void':'v', 'boolean':'i', 'int32':'i', 'uint32':'u', 'uint64':'n', 'int64':'s',
            'gtype':'n', 'double':'d'}.get(tag.value_nick, tag.value_nick)

def signature(method):
    args = ['p'] if gi.function_info_get_flags(method) & gi.FunctionInfoFlags.IS_METHOD else []
    for i in range(gi.callable_info_get_n_args(method)):
        arg = gi.callable_info_get_arg(method, i)
        args.append('p' if gi.arg_info_get_direction(arg) != gi.Direction.IN else lower(gi.arg_info_get_type(arg)))
    if gi.callable_info_can_throw_gerror(method):
        args.append('p')
    return [lower(gi.callable_info_get_return_type(method)), *args]

libs = {'atk':'libatk-1.0.so.0', 'pangocairo':'libpangocairo-1.0.so.0', 'pixbuf':'libgdk_pixbuf-2.0.so.0', 'gio':'libgio-2.0.so.0', 'pango':'libpango-1.0.so.0', 'gdk':'libgdk-3.so.0', 'object':'libgobject-2.0.so.0', 'glib':'libglib-2.0.so.0', 'gtk':'libgtk-3.so.0',
        'webkit':'libwebkit2gtk-4.1.so.0', 'jsc':'libjavascriptcoregtk-4.1.so.0',
        'module':'libgmodule-2.0.so.0', 'cairo':'libcairo.so.2'}
errors = []
for row in Path(__file__).with_name('abi.tsv').read_text().splitlines():
    if not row or row.startswith('#'):
        continue
    lib, symbol, *tokens = row.split()
    getattr(ctypes.CDLL(libs[lib]), symbol)
    if symbol not in symbols:
        print('header/export',symbol)
        continue
    actual = signature(symbols[symbol])
    if symbol in ('g_file_info_get_size', 'gdk_frame_clock_get_frame_time') and actual[0] == 's':
        actual[0] = 'l'  # goffset and frame times are gint64 even on 32-bit platforms
    print('GIR', symbol, *actual)
    if tokens != actual:
        errors.append((symbol, tokens, actual))
if errors:
    raise SystemExit(str(errors))

# ClipFixed overrides these GTK3 vfuncs relative to the GInitiallyUnownedClass prefix.
widget_class = repo.find_by_name('Gtk', 'WidgetClass')
base_size = gi.struct_info_get_size(repo.find_by_name('GObject', 'InitiallyUnownedClass'))
fields = [gi.struct_info_get_field(widget_class, i) for i in range(gi.struct_info_get_n_fields(widget_class))]
offsets = {f.get_name(): gi.field_info_get_offset(f) for f in fields}
for name, slot in [('get_preferred_height', 21), ('get_preferred_width', 23), ('get_accessible', 69)]:
    expected = base_size + slot * ctypes.sizeof(ctypes.c_void_p)
    if offsets[name] != expected:
        raise SystemExit(f'GtkWidgetClass.{name}: {offsets[name]} != {expected}')
    print('GIR GtkWidgetClass', name, expected)

for line in Path(__file__).with_name('atk.tsv').read_text().splitlines():
    group, index, name, *_ = line.split()
    table = repo.find_by_name('Atk', 'ObjectClass' if group == 'Object' else group + 'Iface')
    fields = [gi.struct_info_get_field(table, i) for i in range(gi.struct_info_get_n_fields(table))]
    offsets = {field.get_name(): gi.field_info_get_offset(field) for field in fields}
    if offsets[name] != int(index) * ctypes.sizeof(ctypes.c_void_p):
        raise SystemExit(f'Invalid ATK {group}.{name} slot {index}')
    print('GIR Atk', group, name, index)

# LayoutContainer installs the GtkContainer vfuncs after the entire GtkWidgetClass.
widget_size = gi.struct_info_get_size(repo.find_by_name('Gtk', 'WidgetClass'))
container = repo.find_by_name('Gtk', 'ContainerClass')
for name, slot in [('add', 0), ('remove', 1), ('forall', 3)]:
    field = gi.struct_info_find_field(container, name)
    assert gi.field_info_get_offset(field) == widget_size + slot * ctypes.sizeof(ctypes.c_void_p)
