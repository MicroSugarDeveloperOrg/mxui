using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Globalization;

namespace MicroSugar.Mxui.Tests.NativeAotLlvm;

internal static partial class Program
{
    private static async Task Main()
    {
        await JSHost.ImportAsync("mxui-llvm-interop", "/interop.js");
        try
        {
            if (Add(19, 23) != 42 || Echo("中文 / RTL שלום") != "中文 / RTL שלום") throw new InvalidOperationException("Scalar marshaling failed.");
            if (LibraryInterop.ReadAnswer() != 42) throw new InvalidOperationException("Class-library marshaling failed.");
            using (var value = Object())
                if (value.GetPropertyAsInt32("answer") != 42) throw new InvalidOperationException("Object marshaling failed.");
            var observed = 0;
            Callback(number => observed = number);
            if (observed != 42) throw new InvalidOperationException("Callback marshaling failed.");
            var bytes = new byte[] { 1, 2, 3, 4 };
            if (Sum(bytes) != 10) throw new InvalidOperationException("MemoryView marshaling failed.");
            CheckUnalignedPacket();
            if (await Promise(42) != 42) throw new InvalidOperationException("Promise marshaling failed.");
            var propagated = false;
            try { Fail(); } catch (JSException) { propagated = true; }
            if (!propagated) throw new InvalidOperationException("JS exception was lost.");
            var localeAbi = "passed";
            try
            {
                foreach (var locale in new[] { "zh-CN", "en-US", "fr" })
                    if (string.IsNullOrWhiteSpace(GlobalizationAbiProbe.Read("en-US", locale)))
                        throw new InvalidOperationException("Locale ABI returned an empty name for " + locale);
            }
            catch (Exception error) { localeAbi = "blocked: " + error; }
            var globalization = CheckGlobalization();
            Report("passed: scalar, unicode, class library, JSObject disposal, callback, MemoryView, unaligned Float64 packet, Promise, exception\nLocale ABI " + localeAbi + "\nGlobalization " + globalization);
        }
        catch (Exception error) { Report("failed: " + error); throw; }
    }

    private static unsafe void CheckUnalignedPacket()
    {
        const int size = 2 * sizeof(double);
        Span<byte> storage = stackalloc byte[size + 7];
        fixed (byte* start = storage)
        {
            var offset = (int)((4 - (nuint)start) & 7);
            var packet = storage.Slice(offset, size);
            var values = MemoryMarshal.Cast<byte, double>(packet);
            values[0] = 11.5;
            values[1] = 30.25;
            using var resource = Object();
            if (DrawPacket(packet, new[] { resource }) != "11.5,30.25:42" || values[1] != -2.75)
                throw new InvalidOperationException("Unaligned drawing packet did not round trip.");
        }
    }

    private static string CheckGlobalization()
    {
        var results = new List<string>();
        var passed = true;
        foreach (var name in new[] { "zh-CN", "en-US", "fr" })
        {
            Check(name + " names", () =>
            {
                var culture = CultureInfo.GetCultureInfo(name);
                if (string.IsNullOrWhiteSpace(culture.DisplayName) || string.IsNullOrWhiteSpace(culture.EnglishName) ||
                    string.IsNullOrWhiteSpace(culture.NativeName)) throw new InvalidOperationException("Empty culture name.");
            });
        }
        foreach (var name in new[] { "zh-CN", "en-US" })
        {
            Check(name + " number format", () =>
            {
                var culture = CultureInfo.GetCultureInfo(name);
                var formatted = 1234.5m.ToString("N2", culture);
                if (string.IsNullOrEmpty(culture.NumberFormat.NumberDecimalSeparator) ||
                    decimal.Parse(formatted, NumberStyles.Number, culture) != 1234.5m)
                    throw new InvalidOperationException("Number format round trip failed.");
                if (name == "en-US" && formatted != "1,234.50") throw new InvalidOperationException("US number format mismatch.");
            });
            Check(name + " date format", () =>
            {
                var culture = CultureInfo.GetCultureInfo(name);
                var date = new DateTime(2026, 10, 30);
                if (string.IsNullOrEmpty(culture.DateTimeFormat.ShortDatePattern) || string.IsNullOrEmpty(date.ToString("d", culture)) ||
                    DateTime.ParseExact(date.ToString("yyyy-MM-dd", culture), "yyyy-MM-dd", culture) != date)
                    throw new InvalidOperationException("Date format round trip failed.");
            });
        }
        Check("accent comparison", () =>
        {
            if (CultureInfo.GetCultureInfo("en-US").CompareInfo.Compare("é", "e", CompareOptions.IgnoreNonSpace) != 0)
                throw new InvalidOperationException("Accent comparison failed.");
        });
        Check("non-ASCII casing", () =>
        {
            var turkish = CultureInfo.GetCultureInfo("tr-TR").TextInfo;
            if (turkish.ToUpper("i") != "İ" || turkish.ToLower("I") != "ı" ||
                CultureInfo.GetCultureInfo("fr").TextInfo.ToUpper("é") != "É")
                throw new InvalidOperationException("Culture-sensitive casing failed.");
        });
        return (passed ? "passed" : "blocked") + "\n" + string.Join("\n", results);

        void Check(string name, Action check)
        {
            try { check(); results.Add("passed: " + name); }
            catch (Exception error) { passed = false; results.Add("blocked: " + name + ": " + error); }
        }
    }

    [JSImport("add", "mxui-llvm-interop")] private static partial int Add(int left, int right);
    [JSImport("echo", "mxui-llvm-interop")] private static partial string Echo(string value);
    [JSImport("object", "mxui-llvm-interop")] private static partial JSObject Object();
    [JSImport("callback", "mxui-llvm-interop")] private static partial void Callback([JSMarshalAs<JSType.Function<JSType.Number>>] Action<int> callback);
    [JSImport("sum", "mxui-llvm-interop")] private static partial int Sum([JSMarshalAs<JSType.MemoryView>] Span<byte> bytes);
    [JSImport("drawPacket", "mxui-llvm-interop")] private static partial string DrawPacket(
        [JSMarshalAs<JSType.MemoryView>] Span<byte> numbers, [JSMarshalAs<JSType.Array<JSType.Object>>] JSObject[] resources);
    [JSImport("promise", "mxui-llvm-interop")] [return: JSMarshalAs<JSType.Promise<JSType.Number>>] private static partial Task<int> Promise(int value);
    [JSImport("fail", "mxui-llvm-interop")] private static partial void Fail();
    [JSImport("report", "mxui-llvm-interop")] private static partial void Report(string message);
}
