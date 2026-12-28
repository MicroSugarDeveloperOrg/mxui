using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native;

// g_signal_emit_by_name is variadic. Use the ABI-stable GValue vector instead,
// including the emitting instance at index zero and an optional detail quark.
internal static unsafe class AccessibleSignals
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Value
    {
        internal UIntPtr Type;
        internal ulong First, Second;
    }

    internal static bool TryEmit(IntPtr instance, string name, params object[] arguments)
    {
        GtkThread.Check();
        if (instance == IntPtr.Zero) return false;
        var type = **(UIntPtr**)instance;
        uint signal = 0, detail = 0;
        fixed (byte* utf8 = Utf8.Terminated(name))
            if (Abi.g_signal_parse_name((IntPtr)utf8, type, (IntPtr)(&signal), (IntPtr)(&detail), 1) == 0)
                return false;

        // Largest supported signature: text-insert / text-remove (start, length, text).
        if (arguments.Length > 3) throw new ArgumentOutOfRangeException(nameof(arguments));
        Value* values = stackalloc Value[4];
        for (int i = 0; i <= arguments.Length; i++) values[i] = default;
        try
        {
            Abi.g_value_init((IntPtr)values, type);
            Abi.g_value_set_object((IntPtr)values, instance);
            for (int i = 0; i < arguments.Length; i++)
            {
                var slot = (IntPtr)(values + i + 1);
                switch (arguments[i])
                {
                    case int number:
                        Abi.g_value_init(slot, (UIntPtr)(6u << 2)); // G_TYPE_INT
                        Abi.g_value_set_int(slot, number);
                        break;
                    case uint index:
                        Abi.g_value_init(slot, (UIntPtr)(7u << 2)); // G_TYPE_UINT
                        Abi.g_value_set_uint(slot, index);
                        break;
                    case double scalar:
                        Abi.g_value_init(slot, (UIntPtr)(15u << 2)); // G_TYPE_DOUBLE
                        Abi.g_value_set_double(slot, scalar);
                        break;
                    case string text:
                        Abi.g_value_init(slot, (UIntPtr)(16u << 2)); // G_TYPE_STRING
                        fixed (byte* encoded = Utf8.Terminated(text))
                            Abi.g_value_set_string(slot, (IntPtr)encoded);
                        break;
                    case IntPtr child:
                        Abi.g_value_init(slot, (UIntPtr)(17u << 2)); // G_TYPE_POINTER
                        Abi.g_value_set_pointer(slot, child);
                        break;
                    default:
                        throw new ArgumentException("Unsupported ATK signal argument.", nameof(arguments));
                }
            }
            Abi.g_signal_emitv((IntPtr)values, signal, detail, IntPtr.Zero);
            return true;
        }
        finally
        {
            for (int i = arguments.Length; i >= 0; i--)
                if (values[i].Type != UIntPtr.Zero) Abi.g_value_unset((IntPtr)(values + i));
        }
    }
}
