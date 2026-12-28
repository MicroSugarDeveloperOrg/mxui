using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>Font requests for OH_Drawing paragraphs and ArkUI nodes, including the application's own fonts.</summary>
internal static unsafe class OhosTextStyle
{
    internal const string SystemFamily = "HarmonyOS Sans";
    private static int _next;
    private static readonly ConditionalWeakTable<FontAsset, string> Aliases = new();
    private static readonly ConditionalWeakTable<FontAsset, object> ControlFonts = new();
    [ThreadStatic] private static nint _collection;
    [ThreadStatic] private static ConditionalWeakTable<FontAsset, object>? _registered;

    /// <summary>One collection for each thread. Unlike a surface's collection it survives a resize, so application fonts
    /// are registered once, and nothing has to release it.</summary>
    internal static nint Collection => _collection != 0 ? _collection : _collection = Abi.OH_Drawing_CreateSharedFontCollection();

    /// <summary>The families to request, in order. Empty means the system default. Application fallback families
    /// follow; the system default goes before them when the text asks for nothing else.</summary>
    internal static string[] Families(FontDescriptor style, Func<FontAsset, string?> register, out bool usesAssets)
    {
        usesAssets = false;
        List<string>? names = null;
        foreach (var (source, asset) in FontFamilyResolver.CandidatesWithFallbacks(style))
        {
            string? name = asset is null ? source.Identifier : register(asset);
            if (name is null) continue;
            usesAssets |= asset is not null;
            (names ??= []).Add(name);
        }
        if (names is null) return [];
        if (!FontFamilyResolver.Candidates(style).Any()) names.Insert(0, SystemFamily);
        return names.ToArray();
    }

    // A name of its own never replaces a system family.
    private static string Alias(FontAsset asset) => Aliases.GetValue(asset, static _ => $"mxui-font-{Interlocked.Increment(ref _next)}");

    /// <summary>Registers an application font in <see cref="Collection"/>. Null when the system cannot read it.</summary>
    internal static string? Register(FontAsset asset)
    {
        var registered = _registered ??= new();
        if (registered.TryGetValue(asset, out var known)) return known as string;
        string? name = Alias(asset);
        var bytes = asset.GetBytes();
        fixed (byte* data = bytes)
        fixed (byte* text = Utf8(name))
        {
            uint status = Abi.OH_Drawing_RegisterFontBuffer(Collection, (nint)text, (nint)data, (ulong)bytes.Length);
            if (status != 0)
            {
                HarmonyOSErrors.Log(new InvalidOperationException($"The font asset {asset.Key} cannot be registered ({status})."));
                name = null;
            }
        }
        registered.Add(asset, name ?? new object());
        return name;
    }

    /// <summary>The comma-separated families for an ArkUI node, or null for the system default.</summary>
    internal static string? ControlFamilies(FontDescriptor style)
    {
        // The list has no escape for a comma.
        var names = Families(style, RegisterForControls, out _).Where(static name => !name.Contains(',')).ToArray();
        return names.Length == 0 ? null : string.Join(',', names);
    }

    // ArkUI reads the application's global collection, which only ArkTS can fill from API 12 on, and only from a file.
    private static string? RegisterForControls(FontAsset asset)
    {
        string name = Alias(asset);
        if (ControlFonts.TryGetValue(asset, out _)) return name;
        try
        {
            // Without a host yet the next style tries again.
            if (!HarmonyOSHostCommands.Post("loadFont", $"{name}\n{FontAssetFile.For(asset).Path}")) return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            HarmonyOSErrors.Log(error);
            return null;
        }
        ControlFonts.AddOrUpdate(asset, name);
        return name;
    }

    internal static OhosFontStyle FontStyle(FontDescriptor style) => new()
    {
        Weight = Math.Clamp((style.Weight.ToOpenTypeWeight() + 50) / 100, 1, 9) - 1,
        Width = (int)style.Stretch,
        Slant = style.Style == Typography.FontStyle.Italic ? 1 : 0,
    };

    /// <summary>Sets everything of the request but the color on an OH_Drawing text style.</summary>
    internal static void Apply(nint textStyle, FontDescriptor font, string[] families)
    {
        var native = FontStyle(font);
        Abi.OH_Drawing_SetTextStyleFontSize(textStyle, font.FontSize);
        if (font.Stretch != FontStretch.Normal) OhosFontApi.SetTextStyle(textStyle, native);
        else
        {
            Abi.OH_Drawing_SetTextStyleFontWeight(textStyle, native.Weight);
            Abi.OH_Drawing_SetTextStyleFontStyle(textStyle, native.Slant);
        }
        Abi.OH_Drawing_SetTextStyleLetterSpacing(textStyle, font.LetterSpacing);
        foreach (var feature in font.Features)
            fixed (byte* tag = Utf8(feature.Tag))
                Abi.OH_Drawing_TextStyleAddFontFeature(textStyle, (nint)tag, feature.Value);
        if (families.Length == 0) return;
        nint* names = stackalloc nint[families.Length];
        new Span<nint>(names, families.Length).Clear();
        try
        {
            for (int i = 0; i < families.Length; i++) names[i] = Marshal.StringToCoTaskMemUTF8(families[i]);
            Abi.OH_Drawing_SetTextStyleFontFamilies(textStyle, families.Length, (nint)names);
        }
        finally { for (int i = 0; i < families.Length; i++) Marshal.FreeCoTaskMem(names[i]); }
    }

    internal static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value + "\0");
}
