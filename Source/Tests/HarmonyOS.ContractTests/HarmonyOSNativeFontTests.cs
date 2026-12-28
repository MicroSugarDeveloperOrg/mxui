using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.ContractTests;

[TestClass]
[DoNotParallelize]
public sealed unsafe class HarmonyOSNativeFontTests
{
    private static readonly Dictionary<(nint Node, int Attribute), string?> Strings = new();
    private static readonly List<(nint Node, int Attribute)> Resets = [];
    // Units and font sizes in the order in which the system got them.
    private static readonly List<(nint Node, string What, double Value)> Sizes = [];
    private static nint _next;
    private Func<string, long, string, int>? _send;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint Create(int type) => ++_next;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Set(nint node, int attribute, NativeOhosArkUINodeBackend.ArkUIAttributeItem* item)
    {
        Strings[(node, attribute)] = Marshal.PtrToStringUTF8((nint)item->String);
        if (attribute is NativeOhosArkUINodeBackend.NaFontSize or NativeOhosArkUINodeBackend.NaPlaceholderFont)
            Sizes.Add((node, attribute == NativeOhosArkUINodeBackend.NaFontSize ? "text" : "placeholder", item->Value[0].F32));
        return 0;
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int SetUnit(nint node, int unit) { Sizes.Add((node, "unit", unit)); return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Reset(nint node, int attribute)
    { Strings.Remove((node, attribute)); Resets.Add((node, attribute)); return 0; }

    [TestInitialize]
    public void Save() { _send = HarmonyOSHostCommands.Send; Strings.Clear(); Resets.Clear(); Sizes.Clear(); }
    [TestCleanup]
    public void Restore() => HarmonyOSHostCommands.Send = _send;

    private static OhosArkUINode Node(OhosArkUINodeType type, byte* table)
    {
        new Span<byte>(table, 328).Clear();
        *(int*)(table + NativeOhosArkUINodeBackend.OffVersion) = 1;
        *(nint*)(table + NativeOhosArkUINodeBackend.OffCreateNode) = (nint)(delegate* unmanaged[Cdecl]<int, nint>)&Create;
        *(nint*)(table + NativeOhosArkUINodeBackend.OffSetAttribute) = (nint)(delegate* unmanaged[Cdecl]<nint, int, NativeOhosArkUINodeBackend.ArkUIAttributeItem*, int>)&Set;
        *(nint*)(table + NativeOhosArkUINodeBackend.OffResetAttribute) = (nint)(delegate* unmanaged[Cdecl]<nint, int, int>)&Reset;
        *(nint*)(table + NativeOhosArkUINodeBackend.OffSetLengthMetricUnit) = (nint)(delegate* unmanaged[Cdecl]<nint, int, int>)&SetUnit;
        return new(type, new NativeOhosArkUINodeBackend((nint)table));
    }

    private static FontDescriptor Style(double size = 14)
    {
        var family = FontFamily.FromAssets([new FontAsset("contract", "Contract Sans", [0, 1, 0, 0, .. new byte[60]])])
            .WithFallback(new(FontFamilySourceKind.Installed, "Second")).WithFallback(new(FontFamilySourceKind.Installed, "A,B"));
        return FontDescriptor.ForFamily(family, size).WithTypography(FontStretch.Condensed, 0, FontFeatureCollection.Parse("liga=0, tnum"));
    }

    [TestMethod]
    public void ControlsLoadAnApplicationFontOnceAndRequestItByName()
    {
        var loads = new List<string>();
        HarmonyOSHostCommands.Send = (command, _, payload) => { if (command == "loadFont") loads.Add(payload); return 0; };
        byte* table = stackalloc byte[328];
        using var text = Node(OhosArkUINodeType.Text, table);
        var style = Style();
        text.SetTextStyle(style);
        text.SetTextStyle(style.WithFontSize(20));

        Assert.AreEqual(1, loads.Count);
        var parts = loads[0].Split('\n');
        Assert.IsTrue(File.Exists(parts[1]), "The system reads the font from a file.");
        Assert.AreEqual($"{parts[0]},Second", Strings[(text.NativeHandle, NativeOhosArkUINodeBackend.NaFontFamily)], "A name with a comma cannot be listed.");
        Assert.AreEqual("\"liga\" 0, \"tnum\" 1", Strings[(text.NativeHandle, NativeOhosArkUINodeBackend.NaFontFeature)]);

        text.SetTextStyle(FontDescriptor.ForFamily(FontFamily.System));
        Assert.IsTrue(Resets.Contains((text.NativeHandle, NativeOhosArkUINodeBackend.NaFontFamily)));
        Assert.IsTrue(Resets.Contains((text.NativeHandle, NativeOhosArkUINodeBackend.NaFontFeature)));
    }

    [TestMethod]
    public void AFontTheHostRefusedFallsThroughAndIsTriedAgain()
    {
        int result = -1;
        HarmonyOSHostCommands.Send = (_, _, _) => result;
        byte* table = stackalloc byte[328];
        using var button = Node(OhosArkUINodeType.Button, table);
        var style = Style();
        button.SetTextStyle(style);
        Assert.AreEqual("Second", Strings[(button.NativeHandle, NativeOhosArkUINodeBackend.NaFontFamily)]);
        result = 0;
        button.SetTextStyle(style.WithFontSize(20));
        StringAssert.EndsWith(Strings[(button.NativeHandle, NativeOhosArkUINodeBackend.NaFontFamily)], ",Second");
        Assert.IsFalse(Strings.ContainsKey((button.NativeHandle, NativeOhosArkUINodeBackend.NaFontFeature)), "Buttons have no feature attribute.");
    }

    [TestMethod]
    public void PlaceholdersUseTheSameFamilyAsTheText()
    {
        HarmonyOSHostCommands.Send = static (_, _, _) => 0;
        byte* table = stackalloc byte[328];
        using var input = Node(OhosArkUINodeType.TextInput, table);
        input.SetTextStyle(Style());
        var family = Strings[(input.NativeHandle, NativeOhosArkUINodeBackend.NaFontFamily)];
        Assert.IsNotNull(family);
        Assert.AreEqual(family, Strings[(input.NativeHandle, NativeOhosArkUINodeBackend.NaPlaceholderFont)]);
    }

    // ArkUI scales sizes in fp with the text size of the system; Core measures without that scale.
    [TestMethod]
    [DataRow(OhosArkUINodeType.Text)]
    [DataRow(OhosArkUINodeType.Button)]
    [DataRow(OhosArkUINodeType.TextInput)]
    public void TextKeepsItsSizeWhenTheSystemTextGrows(OhosArkUINodeType type)
    {
        HarmonyOSHostCommands.Send = static (_, _, _) => 0;
        float scale = HarmonyOSContext.SystemFontScale;
        byte* table = stackalloc byte[328];
        try
        {
            HarmonyOSContext.SystemFontScale = 1;
            using var node = Node(type, table);
            node.SetTextStyle(new FontDescriptor(fontSize: 16));
            var measured = new List<double>();
            var measurer = new OhosTextMeasurer((_, size, _) => { measured.Add(size); return new Size(size, size); });
            var request = new TextLayoutRequest("Text", new FontDescriptor(fontSize: 16), Size.Infinite);
            var before = measurer.Measure(request);

            HarmonyOSContext.SystemFontScale = 1.45f;
            Assert.AreEqual(before, measurer.Measure(request));
            CollectionAssert.AreEqual(new[] { 16d, 16d }, measured);
            node.SetTextStyle(new FontDescriptor(fontSize: 20));

            var expected = new List<(string, double)> { ("unit", NativeOhosArkUINodeBackend.UnitVp), ("text", 16) };
            if (type == OhosArkUINodeType.TextInput) expected.Add(("placeholder", 16));
            expected.Add(("text", 20));
            if (type == OhosArkUINodeType.TextInput) expected.Add(("placeholder", 20));
            CollectionAssert.AreEqual(expected, Sizes.Where(entry => entry.Node == node.NativeHandle).Select(entry => (entry.What, entry.Value)).ToList(),
                "The unit must come before the first size, and sizes must not contain the scale.");
        }
        finally { HarmonyOSContext.SystemFontScale = scale; }
    }

    [TestMethod]
    public void WidthClassWeightAndSlantUseTheSystemValues()
    {
        var style = OhosTextStyle.FontStyle(new FontDescriptor(null, 14, FontWeight.Bold, FontStyle.Italic).WithTypography(FontStretch.Condensed, 1, null));
        Assert.AreEqual((6, 3, 1), (style.Weight, style.Width, style.Slant));
        Assert.AreEqual(12, sizeof(Native.OhosFontStyle));
        // Nodes cannot show another width, so their size must not depend on it.
        var node = OhosTextMeasurer.ForNodes(Style());
        Assert.AreEqual(FontStretch.Normal, node.Stretch);
        Assert.AreEqual(2, node.Features.Count);
    }
}
