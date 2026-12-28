using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

public enum DrawingCssValueKind
{ String, Double, Boolean, Color, Brush, Opacity, Effects, Transform, ImageSource, FontFamily, FontWeight, FontStyle, Thickness, CornerRadius,
    Integer, Orientation, ImageStretch, ImageSampling, TextLayoutWrapping, TextLayoutAlignment, TextLayoutTrimming, TextLayoutDirection, GridLength,
    HorizontalAlignment, VerticalAlignment, RowDefinitions, ColumnDefinitions, DataTemplate, Object, ItemsPanelTemplate, Transitions, Command, Decimal, DateTime, TimeSpan, RelativePoint, TransformSource, Point, Size, PageTransition, Character, SlideNavigationTransitionEffect, BoxShadow, BrushPositionList, BrushSizeList, Uri, CacheMode }

/// <summary>A statically named bindable-property field supplied by the build configuration.</summary>
public sealed record DrawingCssPropertySymbol(string FieldName, DrawingCssValueKind ValueKind,
    bool IsNullable = false, IReadOnlyDictionary<string, string>? OwnerFields = null,
    IReadOnlyDictionary<string, bool>? OwnerNullable = null, string DefaultBindingMode = "OneWay", bool IsReadOnly = false,
    IReadOnlyDictionary<string, bool>? OwnerReadOnly = null,
    IReadOnlyDictionary<string, DrawingCssValueKind>? OwnerKinds = null,
    IReadOnlyDictionary<string, string>? OwnerBindingModes = null,
    string? Keywords = null, IReadOnlyDictionary<string, string>? OwnerKeywords = null)
{
    private string? UnscopedKeywords { get; init; }
    private DrawingCssValueKind? UnscopedKind { get; init; }
    private bool? UnscopedNullable { get; init; }
    private bool? UnscopedReadOnly { get; init; }
    private string? UnscopedBindingMode { get; init; }
    internal DrawingCssPropertySymbol ForOwner(string owner)
    {
        if (OwnerFields is null) return this;
        var alternate = owner.StartsWith("global::", StringComparison.Ordinal) ? owner[8..] : "global::" + owner;
        var field = OwnerFields.TryGetValue(owner, out var member) || OwnerFields.TryGetValue(alternate, out member) ? member : owner.Length == 0 ? "" : FieldName;
        var nullable = OwnerNullable is not null &&
            (OwnerNullable.TryGetValue(owner, out var optional) || OwnerNullable.TryGetValue(alternate, out optional))
            ? optional : UnscopedNullable ?? IsNullable;
        var readOnly = OwnerReadOnly is not null && (OwnerReadOnly.TryGetValue(owner, out var read) || OwnerReadOnly.TryGetValue(alternate, out read)) ? read : UnscopedReadOnly ?? IsReadOnly;
        var kind = OwnerKinds is not null && (OwnerKinds.TryGetValue(owner, out var ownerKind) || OwnerKinds.TryGetValue(alternate, out ownerKind)) ? ownerKind : UnscopedKind ?? ValueKind;
        var mode = OwnerBindingModes is not null && (OwnerBindingModes.TryGetValue(owner, out var bindingMode) || OwnerBindingModes.TryGetValue(alternate, out bindingMode)) ? bindingMode : UnscopedBindingMode ?? DefaultBindingMode;
        var keywords = OwnerKeywords is not null && (OwnerKeywords.TryGetValue(owner, out var ownerKeywords) || OwnerKeywords.TryGetValue(alternate, out ownerKeywords)) ? ownerKeywords : UnscopedKeywords ?? Keywords;
        return this with { Keywords = keywords, UnscopedKeywords = UnscopedKeywords ?? Keywords, FieldName = field, ValueKind = kind, IsNullable = nullable, IsReadOnly = readOnly, DefaultBindingMode = mode, UnscopedBindingMode = UnscopedBindingMode ?? DefaultBindingMode, UnscopedKind = UnscopedKind ?? ValueKind, UnscopedNullable = UnscopedNullable ?? IsNullable, UnscopedReadOnly = UnscopedReadOnly ?? IsReadOnly };
    }
}

/// <summary>
/// A deliberately small build-time CSS-to-C# compiler. The generated factory constructs the
/// existing DrawingStyleSheet IR; no CSS parser, reflection lookup, or dynamic code runs in the app.
/// Unsupported syntax is an error rather than a silently ignored rule.
/// </summary>
public static class DrawingCssCompiler
{
    internal static bool IsScalarKind(DrawingCssValueKind kind) => kind is DrawingCssValueKind.String or
        DrawingCssValueKind.Double or DrawingCssValueKind.Opacity or DrawingCssValueKind.Boolean or DrawingCssValueKind.Integer or
        DrawingCssValueKind.Decimal or DrawingCssValueKind.DateTime or DrawingCssValueKind.TimeSpan or DrawingCssValueKind.Character ||
        EnumType(kind) is not null || DrawingClrValueScope.IsCustom(kind);

    // Null declarations do not expand the scalar binding/converter type system.
    internal static bool IsNullableKind(DrawingCssValueKind kind) => IsScalarKind(kind) ||
        kind is DrawingCssValueKind.FontWeight or DrawingCssValueKind.FontStyle or DrawingCssValueKind.Color or
            DrawingCssValueKind.Thickness or DrawingCssValueKind.CornerRadius or DrawingCssValueKind.GridLength or
            DrawingCssValueKind.Transform or DrawingCssValueKind.RelativePoint or DrawingCssValueKind.Point or DrawingCssValueKind.Size ||
        kind is DrawingCssValueKind.Brush or DrawingCssValueKind.ImageSource or DrawingCssValueKind.DataTemplate or DrawingCssValueKind.ItemsPanelTemplate or DrawingCssValueKind.Object or DrawingCssValueKind.Transitions or DrawingCssValueKind.Command or DrawingCssValueKind.TransformSource or DrawingCssValueKind.CacheMode;

    internal static bool IsBindingKind(DrawingCssValueKind kind) => Enum.IsDefined(kind) || DrawingClrValueScope.IsCustom(kind);

    internal static string ScalarType(DrawingCssValueKind kind, bool nullable = false, bool referenceAnnotations = false)
    {
        if (DrawingClrValueScope.IsCustom(kind))
        {
            var custom = DrawingClrValueScope.Type(kind, nullable);
            return referenceAnnotations && nullable && !custom.EndsWith("?", StringComparison.Ordinal) ? custom + "?" : custom;
        }
        var type = kind switch
        {
            DrawingCssValueKind.String => "string",
            DrawingCssValueKind.Object => "object",
            DrawingCssValueKind.Command => "global::System.Windows.Input.ICommand",
            DrawingCssValueKind.Transitions => "global::MicroSugar.Mxui.DrawControls.Transitions",
            DrawingCssValueKind.CacheMode => "global::MicroSugar.Mxui.DrawControls.CacheMode",
            DrawingCssValueKind.DataTemplate => "global::MicroSugar.Mxui.DrawControls.IDrawingDataTemplate",
            DrawingCssValueKind.ItemsPanelTemplate => "global::MicroSugar.Mxui.DrawControls.IDrawingItemsPanelTemplate",
            DrawingCssValueKind.Double or DrawingCssValueKind.Opacity => "double",
            DrawingCssValueKind.Boolean => "bool",
            DrawingCssValueKind.Character => "char",
            DrawingCssValueKind.Integer => "int",
            DrawingCssValueKind.Decimal => "decimal",
            DrawingCssValueKind.DateTime => "global::System.DateTime",
            DrawingCssValueKind.TimeSpan => "global::System.TimeSpan",
            DrawingCssValueKind.Uri => "global::System.Uri",
            DrawingCssValueKind.Color => "global::MicroSugar.Mxui.Media.Color",
            DrawingCssValueKind.Brush => "global::MicroSugar.Mxui.Media.Brush",
            DrawingCssValueKind.ImageSource => "global::MicroSugar.Mxui.ImageSource",
            DrawingCssValueKind.FontFamily => "global::MicroSugar.Mxui.Typography.FontFamily",
            DrawingCssValueKind.FontWeight => "global::MicroSugar.Mxui.Typography.FontWeight",
            DrawingCssValueKind.FontStyle => "global::MicroSugar.Mxui.Typography.FontStyle",
            DrawingCssValueKind.Thickness => "global::MicroSugar.Mxui.Thickness",
            DrawingCssValueKind.CornerRadius => "global::MicroSugar.Mxui.CornerRadius",
            DrawingCssValueKind.GridLength => "global::MicroSugar.Mxui.GridLength",
            DrawingCssValueKind.Transform => "global::MicroSugar.Mxui.Rendering.DrawingTransform",
            DrawingCssValueKind.RelativePoint => "global::MicroSugar.Mxui.Rendering.RelativePoint",
            DrawingCssValueKind.Point => "global::MicroSugar.Mxui.Point",
            DrawingCssValueKind.Size => "global::MicroSugar.Mxui.Size",
            DrawingCssValueKind.TransformSource => "global::MicroSugar.Mxui.Rendering.Transform",
            DrawingCssValueKind.Effects => "global::MicroSugar.Mxui.Rendering.IDrawingEffectChain",
            DrawingCssValueKind.BoxShadow => "global::MicroSugar.Mxui.Rendering.DrawingBoxShadowCollection",
            DrawingCssValueKind.BrushPositionList => "global::MicroSugar.Mxui.DrawControls.DrawingBrushList<global::MicroSugar.Mxui.DrawControls.DrawingBrushPosition>",
            DrawingCssValueKind.BrushSizeList => "global::MicroSugar.Mxui.DrawControls.DrawingBrushList<global::MicroSugar.Mxui.DrawControls.DrawingBrushSize>",
            DrawingCssValueKind.RowDefinitions => "global::System.Collections.Generic.IList<global::MicroSugar.Mxui.RowDefinition>",
            DrawingCssValueKind.ColumnDefinitions => "global::System.Collections.Generic.IList<global::MicroSugar.Mxui.ColumnDefinition>",
            _ => EnumType(kind) ?? throw new FormatException($"Unsupported scalar kind: '{kind}'.")
        };
        return nullable && (referenceAnnotations || kind is not (DrawingCssValueKind.String or DrawingCssValueKind.Brush or DrawingCssValueKind.ImageSource or
            DrawingCssValueKind.FontFamily or DrawingCssValueKind.Effects or DrawingCssValueKind.BoxShadow or DrawingCssValueKind.RowDefinitions or DrawingCssValueKind.ColumnDefinitions or DrawingCssValueKind.DataTemplate or DrawingCssValueKind.ItemsPanelTemplate or DrawingCssValueKind.Object or DrawingCssValueKind.Transitions or DrawingCssValueKind.TransformSource or DrawingCssValueKind.CacheMode)) ? type + "?" : type;
    }

    private static string? EnumType(DrawingCssValueKind kind) => kind switch
    {
        DrawingCssValueKind.Orientation => "global::MicroSugar.Mxui.Orientation",
        DrawingCssValueKind.PageTransition => "global::MicroSugar.Mxui.DrawControls.DrawingPageTransition",
        DrawingCssValueKind.SlideNavigationTransitionEffect => "global::MicroSugar.Mxui.DrawControls.DrawingSlideNavigationTransitionEffect",
        DrawingCssValueKind.HorizontalAlignment => "global::MicroSugar.Mxui.HorizontalAlignment",
        DrawingCssValueKind.VerticalAlignment => "global::MicroSugar.Mxui.VerticalAlignment",
        DrawingCssValueKind.ImageStretch or DrawingCssValueKind.ImageSampling => "global::MicroSugar.Mxui.Media." + kind,
        DrawingCssValueKind.TextLayoutWrapping or DrawingCssValueKind.TextLayoutAlignment or
            DrawingCssValueKind.TextLayoutTrimming or DrawingCssValueKind.TextLayoutDirection => "global::MicroSugar.Mxui.Rendering." + kind,
        _ => null
    };

    private static string CompileEnum(string value, DrawingCssValueKind kind)
    {
        var names = kind switch
        {
            DrawingCssValueKind.Orientation => "Horizontal Vertical",
            DrawingCssValueKind.PageTransition => "None Fade Entrance Slide Drill Flip FlipVertical",
            DrawingCssValueKind.SlideNavigationTransitionEffect => "FromRight FromLeft FromBottom",
            DrawingCssValueKind.HorizontalAlignment => "Left Center Right Stretch",
            DrawingCssValueKind.VerticalAlignment => "Top Center Bottom Stretch",
            DrawingCssValueKind.ImageStretch => "None Fill Uniform UniformToFill",
            DrawingCssValueKind.ImageSampling => "Linear Nearest HighQuality",
            DrawingCssValueKind.TextLayoutWrapping => "NoWrap Wrap",
            DrawingCssValueKind.TextLayoutAlignment => "Start Center End",
            DrawingCssValueKind.TextLayoutTrimming => "None CharacterEllipsis WordEllipsis",
            DrawingCssValueKind.TextLayoutDirection => "Auto LeftToRight RightToLeft",
            _ => throw new FormatException($"Unsupported enum kind: '{kind}'.")
        };
        var member = names.Split(' ').FirstOrDefault(name => name.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase) ||
            Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").Equals(value.Trim(), StringComparison.OrdinalIgnoreCase));
        return member is not null ? EnumType(kind) + "." + member :
            throw new FormatException($"Invalid {kind} literal: '{value}'. Expected one of {names}.");
    }

    internal static bool EquivalentKind(DrawingCssValueKind left, DrawingCssValueKind right)
        => left == right ||
            left is DrawingCssValueKind.Double or DrawingCssValueKind.Opacity &&
            right is DrawingCssValueKind.Double or DrawingCssValueKind.Opacity;

    private sealed class CssDeclarationException(int offset, FormatException cause)
        : FormatException(cause.Message, cause)
    {
        internal int Offset { get; } = offset;
    }

    private sealed class CssSelectorException(int offset, FormatException cause)
        : FormatException(cause.Message, cause)
    {
        internal int Offset { get; } = offset;
    }

    private static readonly Regex Identifier = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);
    private static readonly Regex QualifiedName = new(@"^(?:global::)?[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)+$", RegexOptions.CultureInvariant);
    private static readonly Regex SelectorToken = new(@"\G([.#:]?)((?:[A-Za-z_]|-(?:[A-Za-z_]|-))[A-Za-z0-9_-]*)", RegexOptions.CultureInvariant);
    private static readonly Regex VariableName = new(@"^--[A-Za-z_][A-Za-z0-9_-]*$", RegexOptions.CultureInvariant);
    private static readonly Regex VariableUse = new(@"^var\(\s*(--[A-Za-z_][A-Za-z0-9_-]*)\s*(?:,\s*(.+))?\)$",
        RegexOptions.CultureInvariant | RegexOptions.Singleline);
    private static readonly Regex ResourceKey = new(@"^[A-Za-z_][A-Za-z0-9_.-]*$", RegexOptions.CultureInvariant);
    private static readonly Regex StringLiteral = new("^\"(?:[^\"\\\\\\r\\n]|\\\\[\"\\\\])*\"$", RegexOptions.CultureInvariant);

    public static string Compile(string css, string namespaceName, string className,
        IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        string? sourcePath = null,
        IReadOnlyDictionary<string, DrawingEffectSymbol>? effects = null)
    {
        using var effectScope = DrawingEffectSymbolScope.Enter(effects);
        ArgumentNullException.ThrowIfNull(css);
        ArgumentNullException.ThrowIfNull(types);
        ArgumentNullException.ThrowIfNull(properties);
        if (!IsNamespace(namespaceName)) throw new ArgumentException("A valid C# namespace is required.", nameof(namespaceName));
        if (!Identifier.IsMatch(className)) throw new ArgumentException("A valid C# class name is required.", nameof(className));

        var source = RemoveComments(css, sourcePath);
        var keyframes = DrawingCssKeyframesCompiler.Extract(ref source);
        DrawingCssContainerCompiler.Expand(ref source); // standard @container blocks become rules with :container conditions
        var rules = new List<string>();
        var rawRules = new List<(string Selector, string Declarations, int SelectorOffset, int DeclarationOffset)>();
        var variables = new Dictionary<string, string>(StringComparer.Ordinal);
        var globalValueOffsets = new Dictionary<string, int>(StringComparer.Ordinal);
        var position = 0;
        while (position < source.Length)
        {
            while (position < source.Length && char.IsWhiteSpace(source[position])) position++;
            if (position == source.Length) break;
            var selectorStart = position;
            while (position < source.Length && source[position] is not ('{' or '}')) position++;
            if (position == source.Length || source[position] == '}' || position == selectorStart)
                throw DrawingCompilerDiagnostics.AtCssOffset(css, selectorStart, DrawingCompilerDiagnostics.Syntax,
                    new FormatException("A CSS rule needs a selector and opening brace."), sourcePath);
            var selector = source[selectorStart..position].Trim();
            var declarationStart = ++position;
            var inString = false;
            while (position < source.Length)
            {
                if (inString)
                {
                    if (source[position] == '\\') { position += 2; continue; }
                    if (source[position] == '"') inString = false;
                }
                else if (source[position] == '"') inString = true;
                else if (source[position] == '{')
                    throw DrawingCompilerDiagnostics.AtCssOffset(css, position, DrawingCompilerDiagnostics.Syntax,
                        new FormatException("Nested CSS rule blocks are unsupported."), sourcePath);
                else if (source[position] == '}') break;
                position++;
            }
            if (position >= source.Length)
                throw DrawingCompilerDiagnostics.AtCssOffset(css, declarationStart, DrawingCompilerDiagnostics.Syntax,
                    new FormatException("Unterminated CSS rule block."), sourcePath);
            var declarations = source[declarationStart..position];
            position++;
            if (selector == ":root")
            {
                if (rawRules.Count > 0)
                    throw DrawingCompilerDiagnostics.AtCssOffset(css, selectorStart,
                        DrawingCompilerDiagnostics.Syntax,
                        new FormatException("CSS :root variables must precede style rules."), sourcePath);
                try { CompileVariables(declarations, variables, globalValueOffsets, declarationStart); }
                catch (FormatException error)
                {
                    throw DrawingCompilerDiagnostics.AtCssOffset(css,
                        declarationStart + ((error as CssDeclarationException)?.Offset ?? 0),
                        DrawingCompilerDiagnostics.Property, error, sourcePath);
                }
                continue;
            }
            rawRules.Add((selector, declarations, selectorStart, declarationStart));
        }
        if (rawRules.Count == 0)
            throw DrawingCompilerDiagnostics.AtCssOffset(css, position, DrawingCompilerDiagnostics.Syntax,
                new FormatException("At least one CSS rule is required."), sourcePath);

        var localNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in rawRules)
        {
            try
            {
                foreach (var (part, _) in SplitDeclarations(raw.Declarations))
                {
                    var colon = FindDeclarationColon(part);
                    if (colon > 0 && VariableName.IsMatch(part[..colon].Trim()))
                        localNames.Add(part[..colon].Trim());
                }
            }
            catch (FormatException error)
            {
                throw DrawingCompilerDiagnostics.AtCssOffset(css,
                    raw.DeclarationOffset + ((error as CssDeclarationException)?.Offset ?? 0),
                    DrawingCompilerDiagnostics.Property, error, sourcePath);
            }
        }
        foreach (var raw in rawRules)
        {
            IReadOnlyList<(string Selector, bool HasState)> selectors;
            try { selectors = CompileSelectorList(raw.Selector, types, properties); }
            catch (FormatException error)
            {
                throw DrawingCompilerDiagnostics.AtCssOffset(css,
                    raw.SelectorOffset + ((error as CssSelectorException)?.Offset ?? 0),
                    DrawingCompilerDiagnostics.Selector, error, sourcePath);
            }
            var selectorIndex = 0;
            foreach (var (selector, hasState) in selectors)
            {
                var selectorText = SplitSelectorList(raw.Selector)[selectorIndex++].Trim();
                (List<string> Setters, List<string> Variables, List<string> Animations, string? CssMotion) declarations;
                try { declarations = CompileDeclarations(raw.Declarations,
                    DrawingCompilerProperties.ForSelector(properties, selectorText, types), variables, localNames, keyframes); }
                catch (FormatException error)
                {
                    throw DrawingCompilerDiagnostics.AtCssOffset(css,
                        raw.DeclarationOffset + ((error as CssDeclarationException)?.Offset ?? 0),
                        DrawingCompilerDiagnostics.Property, error, sourcePath);
                }
                if (declarations.Setters.Count == 0 && declarations.Variables.Count == 0 && declarations.Animations.Count == 0 && declarations.CssMotion is null) continue;
                rules.Add(CompileRule(selector, declarations.Setters, hasState,
                    declarations.Variables, declarations.Animations, cssMotion: declarations.CssMotion, sourceArguments: sourcePath is null ? null :
                        DrawingSourceEmitter.Arguments(sourcePath, css, raw.SelectorOffset, raw.DeclarationOffset + raw.Declarations.Length + 1, "css-rule")));
            }
        }
        var globals = new List<string>();
        foreach (var (name, value) in variables)
        {
            try
            {
                ValidateGlobalCycle(name, variables, new HashSet<string>(StringComparer.Ordinal));
                globals.Add(CompileVariable(name, value, variables, localNames));
            }
            catch (FormatException error)
            {
                throw DrawingCompilerDiagnostics.AtCssOffset(css,
                    globalValueOffsets[name] + ((error as DrawingCssValueCompiler.ValueException)?.Offset ?? 0),
                    DrawingCompilerDiagnostics.Property, error, sourcePath);
            }
        }
        return Emit(namespaceName, className, rules, globals);
    }

    private static string RemoveComments(string css, string? sourcePath)
    {
        var source = css.ToCharArray();
        var inString = false;
        for (var index = 0; index < source.Length; index++)
        {
            if (inString)
            {
                if (source[index] == '\\') { index++; continue; }
                if (source[index] == '"') inString = false;
                continue;
            }
            if (source[index] == '"') { inString = true; continue; }
            if (source[index] != '/' || index + 1 >= source.Length || source[index + 1] != '*') continue;
            var start = index;
            index += 2;
            while (index + 1 < source.Length && (source[index] != '*' || source[index + 1] != '/')) index++;
            if (index + 1 >= source.Length)
                throw DrawingCompilerDiagnostics.AtCssOffset(css, start, DrawingCompilerDiagnostics.Syntax,
                    new FormatException("Unterminated CSS comment."), sourcePath);
            for (var offset = start; offset <= index + 1; offset++)
                if (source[offset] is not ('\r' or '\n')) source[offset] = ' ';
            index++;
        }
        return new string(source);
    }

    internal static string Emit(string namespaceName, string className, IReadOnlyList<string> rules,
        IReadOnlyList<string>? variables = null)
    {
        if (!IsNamespace(namespaceName)) throw new ArgumentException("A valid C# namespace is required.", nameof(namespaceName));
        if (!Identifier.IsMatch(className)) throw new ArgumentException("A valid C# class name is required.", nameof(className));
        if (rules.Count == 0) throw new FormatException("At least one style rule is required.");
        return $"// <auto-generated />\n#nullable enable\nnamespace {namespaceName};\n\n" +
            $"public static class {className}\n{{\n" +
            "    public static global::MicroSugar.Mxui.DrawControls.DrawingStyleSheet Create() =>\n" +
            "        new global::MicroSugar.Mxui.DrawControls.DrawingStyleSheet(new global::MicroSugar.Mxui.DrawControls.DrawingStyleRule[]\n" +
            "        {\n            " + string.Join(",\n            ", rules) + "\n        }" +
            (variables is { Count: > 0 }
                ? ", new global::MicroSugar.Mxui.DrawControls.DrawingStyleVariable[] { " +
                    string.Join(", ", variables) + " }" : "") + ");\n}\n";
    }

    internal static string CompileRule(string selector, IReadOnlyList<string> setters, bool hasState,
        IReadOnlyList<string>? variables = null, IReadOnlyList<string>? animations = null, bool useSelectorSpecificity = true, string? sourceArguments = null, string? cssMotion = null)
    {
        var priority = hasState ? ", global::MicroSugar.Mxui.Data.BindableValuePriority.StyleTrigger" : "";
        var variableArgument = variables is { Count: > 0 }
            ? $", {(hasState ? "" : "global::MicroSugar.Mxui.Data.BindableValuePriority.Style,")} new global::MicroSugar.Mxui.DrawControls.DrawingStyleVariable[] {{ {string.Join(", ", variables)} }}"
            : "";
        var animationArgument = animations is { Count: > 0 }
            ? (variables is { Count: > 0 } ? ", " : hasState ? ", null, " :
                ", global::MicroSugar.Mxui.Data.BindableValuePriority.Style, null, ") +
                $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleAnimation[] {{ {string.Join(", ", animations)} }}"
            : "";
        var specificityArgument = useSelectorSpecificity ? "" : ", useSelectorSpecificity: false";
        return DrawingSourceEmitter.Wrap($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleRule({selector}, new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter[] {{ {string.Join(", ", setters)} }}{priority}{variableArgument}{animationArgument}{specificityArgument}" + (cssMotion is null ? "" : ", cssMotion: " + cssMotion) + ")", sourceArguments);
    }

    internal static IReadOnlyList<(string Selector, bool HasState)> CompileSelectorList(
        string text, IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol>? properties = null, string? scopeType = null, bool exactTypes = false)
    {
        var parts = SplitSelectorList(text);
        var selectors = new List<(string Selector, bool HasState)>();
        var offset = 0;
        foreach (var part in parts)
        {
            if (string.IsNullOrWhiteSpace(part))
                throw new CssSelectorException(offset,
                    new FormatException("A CSS selector list cannot contain an empty selector."));
            var leading = part.Length - part.TrimStart().Length;
            try
            {
                var selector = CompileSelector(part.Trim(), types, out var hasState, properties, scopeType, exactTypes);
                selectors.Add((selector, hasState));
            }
            catch (CssSelectorException error)
            { throw new CssSelectorException(offset + leading + error.Offset, error); }
            offset += part.Length + 1;
        }
        return selectors;
    }

    internal static string CompileSelector(string text, IReadOnlyDictionary<string, string> types, out bool hasState,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol>? properties = null, string? scopeType = null, bool exactTypes = false,
        int nestingDepth = 0)
    {
        if (nestingDepth > 64) throw new FormatException("Selector functions cannot nest more than 64 levels.");
        if (text.Length == 0) throw new FormatException("A CSS rule needs a selector.");
        var position = 0;
        var state = false;
        string? lastCompoundType = null, templateOwner = null; // Avalonia part aliases resolve against the templated owner.
        var selector = ParseCompound();
        while (position < text.Length)
        {
            var whitespace = 0;
            while (position < text.Length && char.IsWhiteSpace(text[position]))
            { position++; whitespace++; }
            if (position == text.Length) break;
            if (text.AsSpan(position).StartsWith("/template/", StringComparison.Ordinal))
            {
                position += "/template/".Length;
                while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
                templateOwner = lastCompoundType;
                selector = $"{ParseCompound()}.TemplateOf({selector})";
                templateOwner = null;
            }
            else if (text[position] == '>')
            {
                position++;
                while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
                if (position == text.Length) throw new CssSelectorException(position - 1,
                    new FormatException($"Unsupported selector syntax: '{text}'."));
                selector = $"{ParseCompound()}.ChildOf({selector})";
            }
            else if (whitespace > 0) selector = $"{ParseCompound()}.DescendantOf({selector})";
            else throw new CssSelectorException(position,
                new FormatException($"Unsupported selector syntax: '{text}'."));
        }
        hasState = state;
        return selector;

        string ParseCompound()
        {
            var fragments = new List<string>();
            var seenType = false;
            string? compoundType = null;
            if (position < text.Length && text[position] == '^')
            {
                fragments.Add("global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.Scope");
                position++;
                compoundType = scopeType;
            }
            if (position < text.Length && text[position] == '*')
            {
                fragments.Add("global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.Any");
                position++;
            }
            while (position < text.Length && !char.IsWhiteSpace(text[position]) && text[position] != '>' && text[position] != '/')
            {
                if (text.AsSpan(position).StartsWith(":not(", StringComparison.Ordinal))
                {
                    var start = position;
                    var argument = ReadFunctionArgument(text, ref position, ":not(");
                    var alternatives = new List<string>();
                    foreach (var part in SplitSelectorList(argument))
                    {
                        try
                        {
                            alternatives.Add(CompileSelector(part.Trim(), types, out var conditional,
                                compoundType is null || properties is null ? properties : DrawingCompilerProperties.ForOwner(properties, compoundType),
                                scopeType, exactTypes, nestingDepth + 1));
                            state |= conditional;
                        }
                        catch (FormatException error) { throw new CssSelectorException(start, error); }
                    }
                    var negated = alternatives[0] + string.Concat(alternatives.Skip(1).Select(value => $".Or({value})"));
                    fragments.Add($"global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.Not({negated})");
                    continue;
                }
                // Standard container query: :container([name,] (min-|max-)width|height: <number>[px]).
                if (text.AsSpan(position).StartsWith(":container(", StringComparison.Ordinal))
                {
                    var start = position;
                    var argument = ReadFunctionArgument(text, ref position, ":container(");
                    try { fragments.Add(DrawingCssContainerCompiler.Query(argument)); }
                    catch (FormatException error) { throw new CssSelectorException(start, error); }
                    state = true;
                    continue;
                }
                if (text.AsSpan(position).StartsWith(":nth-child(", StringComparison.Ordinal) ||
                    text.AsSpan(position).StartsWith(":nth-last-child(", StringComparison.Ordinal))
                {
                    var start = position;
                    var reverse = text.AsSpan(position).StartsWith(":nth-last-child(", StringComparison.Ordinal);
                    var argument = ReadFunctionArgument(text, ref position, reverse ? ":nth-last-child(" : ":nth-child(");
                    try
                    {
                        var (step, offset) = ParseNthFormula(argument);
                        fragments.Add($"global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.{(reverse ? "NthLastChild" : "NthChild")}({step.ToString(CultureInfo.InvariantCulture)}, {offset.ToString(CultureInfo.InvariantCulture)})");
                    }
                    catch (FormatException error) { throw new CssSelectorException(start, error); }
                    state = true;
                    continue;
                }
                if (text[position] == '[')
                {
                    var start = position++;
                    var quote = '\0';
                    var content = position;
                    while (position < text.Length)
                    {
                        var c = text[position];
                        if (quote != '\0') { if (c == quote) quote = '\0'; }
                        else if (c is '\'' or '"') quote = c;
                        else if (c == ']') break;
                        position++;
                    }
                    if (position == text.Length) throw new CssSelectorException(start, new FormatException("Unclosed property selector."));
                    var expression = text[content..position++].Trim();
                    var equals = expression.IndexOf('=');
                    if (equals < 1) throw new CssSelectorException(start, new FormatException("A property selector requires Property=Value."));
                    var propertyName = expression[..equals].Trim();
                    if (propertyName.StartsWith('(') && propertyName.EndsWith(')')) propertyName = propertyName[1..^1].Trim();
                    propertyName = propertyName.Replace('|', ':');
                    if (properties is null || !properties.TryGetValue(propertyName, out var property))
                        throw new CssSelectorException(start, new FormatException("Unknown selector property: " + propertyName));
                    if (compoundType is not null) property = property.ForOwner(compoundType);
                    if (!IsValidQualifiedType(property.FieldName))
                        throw new CssSelectorException(start, new FormatException("Ambiguous selector property: " + propertyName));
                    var raw = expression[(equals + 1)..].Trim();
                    if (raw.Length > 1 && raw[0] is '\'' or '"' && raw[^1] == raw[0]) raw = raw[1..^1];
                    var literal = raw == "{x:Null}" && property.IsNullable ? "null" :
                        CompileLiteral(raw, property.ValueKind, stringAttribute: true);
                    fragments.Add($"global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.PropertyEquals({property.FieldName}, {literal})");
                    state = true;
                    continue;
                }
                if (text.AsSpan(position).StartsWith(":is(", StringComparison.Ordinal))
                {
                    var start = position; position += 4;
                    var end = text.IndexOf(')', position);
                    var includeTypeName = end < 0 ? "" : text[position..end].Trim();
                    if (end < 0 || !types.TryGetValue(includeTypeName, out var typeName) || !QualifiedName.IsMatch(typeName))
                        throw new CssSelectorException(start, new FormatException("Unknown :is selector type."));
                    fragments.Add($"global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.ForType<{typeName}>()");
                    compoundType = typeName; seenType = true; position = end + 1; continue;
                }
                var token = SelectorToken.Match(text, position);
                if (!token.Success || token.Index != position)
                    throw new CssSelectorException(position,
                        new FormatException($"Unsupported selector syntax: '{text}'."));
                var marker = token.Groups[1].Value;
                var name = token.Groups[2].Value;
                switch (marker)
                {
                    case "":
                        if (seenType || fragments.Count > 0 || !types.TryGetValue(name, out var typeName) ||
                            !QualifiedName.IsMatch(typeName))
                            throw new CssSelectorException(position,
                                new FormatException($"Unknown or invalid CSS type: '{name}'."));
                        fragments.Add($"global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.{(exactTypes ? "OfType" : "ForType")}<{typeName}>()");
                        compoundType = typeName;
                        seenType = true;
                        break;
                    case "#": fragments.Add($"global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.ForId({Quote(DrawingTemplatePartAliases.Resolve(templateOwner, name))})"); break;
                    case ".":
                        fragments.Add($"global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.ForClass({Quote(name)})");
                        state |= exactTypes;
                        break;
                    case ":":
                        if (name == "template")
                            fragments.Add("global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.ForTemplatePart");
                        else
                        {
                            fragments.Add($"global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.ForState({Quote(name)})");
                            DrawingPseudoClassCatalog.Check(compoundType, name, text);
                            state = true;
                        }
                        break;
                }
                position += token.Length;
            }
            if (fragments.Count == 0) throw new CssSelectorException(position,
                new FormatException($"Unsupported selector syntax: '{text}'."));
            lastCompoundType = compoundType;
            return fragments[0] + string.Concat(fragments.Skip(1).Select(fragment => $".And({fragment})"));
        }
    }

    private static void CompileVariables(string text, Dictionary<string, string> variables,
        Dictionary<string, int> valueOffsets, int absoluteOffset)
    {
        foreach (var (part, offset) in SplitDeclarations(text))
        {
            if (string.IsNullOrWhiteSpace(part)) continue;
            try
            {
                var colon = FindDeclarationColon(part);
                if (colon < 1) throw new FormatException($"Invalid CSS variable declaration: '{part.Trim()}'.");
                var name = part[..colon].Trim();
                var rawValue = part[(colon + 1)..];
                var value = rawValue.Trim();
                if (!VariableName.IsMatch(name) || value.Length == 0 || !variables.TryAdd(name, value))
                    throw new FormatException($"Invalid or duplicate CSS variable: '{name}'.");
                valueOffsets.Add(name, absoluteOffset + offset + colon + 1 +
                    (rawValue.Length - rawValue.TrimStart().Length));
            }
            catch (FormatException error)
            {
                throw new CssDeclarationException(offset + part.Length - part.TrimStart().Length, error);
            }
        }
    }

    private static void ValidateGlobalCycle(string name, IReadOnlyDictionary<string, string> variables,
        HashSet<string> active)
    {
        if (!active.Add(name)) throw new FormatException($"Cyclic CSS variable: '{name}'.");
        try
        {
            if (variables.TryGetValue(name, out var value) && VariableUse.Match(value) is { Success: true } match &&
                !match.Groups[2].Success && variables.ContainsKey(match.Groups[1].Value))
                ValidateGlobalCycle(match.Groups[1].Value, variables, active);
        }
        finally { active.Remove(name); }
    }

    private static (List<string> Setters, List<string> Variables, List<string> Animations, string? CssMotion) CompileDeclarations(string text,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, string> globals, IReadOnlySet<string> localNames,
        IReadOnlyDictionary<string, IReadOnlyList<global::MicroSugar.Mxui.Drawing.Syntax.CssMotionSyntax.Frame>> keyframes)
    {
        var setters = new List<string>();
        var variables = new List<string>();
        var animations = new List<string>();
        var animationOptions = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? backgroundImages = null, backgroundColor = null;
        string? backgroundPosition = null, backgroundX = null, backgroundY = null, backgroundSize = null, backgroundRepeat = null;
        string? backgroundOrigin = null, backgroundClip = null;
        var hasBackground = false;
        foreach (var (part, offset) in SplitDeclarations(text))
        {
            if (string.IsNullOrWhiteSpace(part)) continue;
            var valueOffset = -1;
            try
            {
                var colon = FindDeclarationColon(part);
                if (colon < 1)
                    throw new FormatException($"Invalid CSS declaration: '{part.Trim()}'.");
                var name = part[..colon].Trim();
                var rawValue = part[(colon + 1)..];
                var value = rawValue.Trim();
                valueOffset = colon + 1 + rawValue.Length - rawValue.TrimStart().Length;
                var backgroundName = name.ToLowerInvariant();
                if (backgroundName is "background" or "background-image" or "background-color" or "background-position" or "background-position-x" or "background-position-y" or "background-size" or "background-repeat" or "background-origin" or "background-clip" &&
                    properties.TryGetValue("background", out var backgroundSymbol) && backgroundSymbol.ValueKind == DrawingCssValueKind.Brush &&
                    backgroundSymbol.FieldName.StartsWith("global::MicroSugar.Mxui.DrawControls.", StringComparison.Ordinal))
                {
                    seen.Add(backgroundName); // Background longhands and shorthands coalesce in declaration order.
                    if (backgroundName is "background-position" or "background-position-x" or "background-position-y" or "background-size" or "background-repeat" or "background-origin" or "background-clip")
                    {
                        if (backgroundName == "background-position") { backgroundPosition = DrawingCssBackgroundCompiler.Position(value); backgroundX=DrawingCssBackgroundCompiler.ProjectPosition(backgroundPosition,true);backgroundY=DrawingCssBackgroundCompiler.ProjectPosition(backgroundPosition,false); }
                        if (backgroundName == "background-position-x") backgroundX=DrawingCssBackgroundCompiler.PositionAxis(value,true);
                        if (backgroundName == "background-position-y") backgroundY=DrawingCssBackgroundCompiler.PositionAxis(value,false);
                        if (backgroundName == "background-size") backgroundSize = DrawingCssBackgroundCompiler.Size(value);
                        if (backgroundName == "background-repeat") backgroundRepeat = DrawingCssBackgroundCompiler.Repeat(value);
                        if (backgroundName == "background-origin") backgroundOrigin = DrawingCssBackgroundCompiler.Boxes(value);
                        if (backgroundName == "background-clip") backgroundClip = DrawingCssBackgroundCompiler.Boxes(value);
                        hasBackground = true; continue;
                    }
                    if (backgroundName == "background")
                    {
                        var shorthand = DrawingCssBackgroundCompiler.Shorthand(value);
                        value = shorthand.Paint; backgroundPosition = shorthand.Position; backgroundSize = shorthand.Size; backgroundRepeat = shorthand.Repeat;
                        backgroundOrigin = shorthand.Origin; backgroundClip = shorthand.Clip;
                        backgroundX=DrawingCssBackgroundCompiler.ProjectPosition(backgroundPosition,true);backgroundY=DrawingCssBackgroundCompiler.ProjectPosition(backgroundPosition,false);
                    }
                    if (backgroundName == "background-color" && (value.Equals("none", StringComparison.OrdinalIgnoreCase) || DrawingCssPaintCompiler.IsGradient(value) || DrawingCssPaintCompiler.HasLayers(value)))
                        throw new FormatException("background-color requires one color.");
                    if (backgroundName == "background-image" && value != "null" && !value.StartsWith("var(") && !value.StartsWith("resource(") &&
                        MicroSugar.Mxui.ColorSyntax.CssColorSyntax.SplitArguments(value).Any(part => !DrawingCssPaintCompiler.IsGradient(part.Text) && !part.Text.Equals("none", StringComparison.OrdinalIgnoreCase)))
                        throw new FormatException("background-image accepts gradients and none, without a background color.");
                    var expression = value == "null" || value.Equals("none", StringComparison.OrdinalIgnoreCase) ? "null" : value.StartsWith("var(", StringComparison.Ordinal)
                        ? CompileVariableReference(value, globals, localNames, DrawingCssValueKind.Brush, nullable: true) : value.StartsWith("resource(", StringComparison.Ordinal)
                            ? CompileResourceValue(value) : CompileCssLiteral(value, DrawingCssValueKind.Brush);
                    var prefix = "new global::MicroSugar.Mxui.DrawControls.DrawingCssBackgroundPart(" + expression;
                    if (backgroundName is "background" or "background-image") backgroundImages = prefix + ", true, " + (backgroundName == "background" ? "true" : "false") + ")";
                    if (backgroundName is "background" or "background-color") backgroundColor = prefix + ", false, " + (backgroundName == "background" ? "true" : "false") + ")";
                    hasBackground = true; continue;
                }
                var colorAlias = name.ToLowerInvariant() switch { "color" => "foreground", "background-color" or "background-image" => "background", "border-color" => "border-brush", _ => null };
                if (colorAlias is not null && (colorAlias != "foreground" || !properties.TryGetValue(name, out var existingColor) || !QualifiedName.IsMatch(existingColor.FieldName)) &&
                    properties.TryGetValue(colorAlias, out var foreground) && QualifiedName.IsMatch(foreground.FieldName)) name = colorAlias;
                if (properties.TryGetValue(name, out var declaredProperty))
                    DrawingXamlValueCompiler.CheckDuplicate(name, declaredProperty.FieldName, properties, seen);
                if (!seen.Add(name) && !DrawingCssMotionCompiler.IsOption(name)) throw new FormatException($"Duplicate CSS property: '{name}'.");
                if (properties.TryGetValue(name, out var readProperty) && readProperty.IsReadOnly)
                    throw new FormatException($"Cannot set read-only style property: '{name}'.");
                if (name.StartsWith("--", StringComparison.Ordinal))
                    variables.Add(CompileVariable(name, value, globals, localNames));
                else if (DrawingCssMotionCompiler.IsOption(name) && !(properties.TryGetValue(name, out var timeProperty) &&
                    timeProperty.ValueKind == DrawingCssValueKind.TimeSpan && value.StartsWith("time-span(", StringComparison.Ordinal)))
                    DrawingCssMotionCompiler.Add(animationOptions, name, value);
                else if (name.StartsWith("animation-", StringComparison.Ordinal))
                    animations.Add(DrawingAnimationDeclarationCompiler.CompileCss(
                        name["animation-".Length..], value, properties));
                else if (value.StartsWith("var(", StringComparison.Ordinal))
                {
                    if (!properties.TryGetValue(name, out var symbol) || !QualifiedName.IsMatch(symbol.FieldName))
                        throw new FormatException($"Unknown or invalid style property: '{name}'.");
                    setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({symbol.FieldName}, " +
                        CompileVariableReference(value, globals, localNames, symbol.ValueKind, symbol.IsNullable) + ")");
                }
                else if (CompileSetter(name, value, properties, stringAttribute: false) is { } cssSetter) setters.Add(cssSetter);
            }
            catch (FormatException error)
            {
                var inner = error as DrawingCssValueCompiler.ValueException;
                throw new CssDeclarationException(offset + (inner is not null && valueOffset >= 0
                    ? valueOffset + inner.Offset : part.Length - part.TrimStart().Length), error);
            }
        }
        if (hasBackground)
        {
            if (backgroundOrigin is not null) setters.Add("global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.CreateOriginSetter(" + backgroundOrigin + ")");
            if (backgroundClip is not null) setters.Add("global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.CreateClipSetter(" + backgroundClip + ")");
            if (backgroundX is not null) setters.Add("new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter(global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.PositionXProperty, "+backgroundX+")");
            if (backgroundY is not null) setters.Add("new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter(global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.PositionYProperty, "+backgroundY+")");
            if (backgroundX is not null || backgroundY is not null) setters.Add("global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.CreatePositionSetter(global::MicroSugar.Mxui.DrawControls.DrawingCssBackgroundPosition.Instance)");
            if (backgroundSize is not null) setters.Add("global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.CreateSizeSetter(" + backgroundSize + ")");
            if (backgroundRepeat is not null) setters.Add("global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.CreateRepeatSetter(" + backgroundRepeat + ")");
            if (backgroundImages is not null) setters.Add("global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.CreateImageSetter(" + backgroundImages + ")");
            if (backgroundColor is not null) setters.Add("global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.CreateColorSetter(" + backgroundColor + ")");
            setters.Add("new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter(global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty, global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.Instance)");
        }
        var cssMotion = animationOptions.Count > 0 ? DrawingCssMotionCompiler.Compile(animationOptions, keyframes, properties) : null;
        if(cssMotion is not null && (cssMotion.Contains("PositionXProperty",StringComparison.Ordinal)||cssMotion.Contains("PositionYProperty",StringComparison.Ordinal)) && backgroundX is null && backgroundY is null)
            setters.Add("global::MicroSugar.Mxui.DrawControls.DrawingCssBackground.CreatePositionSetter(global::MicroSugar.Mxui.DrawControls.DrawingCssBackgroundPosition.Instance)");
        if (setters.Count == 0 && variables.Count == 0 && animations.Count == 0 && animationOptions.Count == 0)
            throw new FormatException("A CSS rule needs at least one declaration.");
        return (setters, variables, animations, cssMotion);
    }

    private static string CompileVariable(string name, string value,
        IReadOnlyDictionary<string, string> globals, IReadOnlySet<string> localNames)
    {
        if (!VariableName.IsMatch(name) || value.Length == 0)
            throw new FormatException($"Invalid CSS variable: '{name}'.");
        var expression = CompileVariableValue(value, globals, localNames);
        return $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleVariable({Quote(name)}, {expression})";
    }

    private static string CompileVariableValue(string value,
        IReadOnlyDictionary<string, string> globals, IReadOnlySet<string> localNames)
    {
        if (DrawingCssPaintCompiler.IsGradient(value) || DrawingCssPaintCompiler.IsMix(value))
            return DrawingCssValueCompiler.CompilePaint(value, DrawingCssPaintCompiler.IsGradient(value));
        if (MicroSugar.Mxui.ColorSyntax.CssColorSyntax.IsCurrent(value)) return "global::MicroSugar.Mxui.DrawControls.DrawingCurrentColor.Instance";
        if (value.StartsWith("var(", StringComparison.Ordinal))
            return CompileVariableReference(value, globals, localNames, null);
        if (value.StartsWith("resource(", StringComparison.Ordinal))
            return CompileResourceValue(value);
        var typed = Regex.Match(value, @"^([a-z][a-z0-9-]*)\((.*)\)$", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        if (typed.Success)
        {
            if (DrawingClrValueScope.TryFunction(typed.Groups[1].Value, out var custom))
                return WrapClrVariable(DrawingClrValueScope.Literal(value, custom, false));
            var kind = typed.Groups[1].Value switch
            {
                "integer" => DrawingCssValueKind.Integer,
                "decimal" => DrawingCssValueKind.Decimal,
                "date-time" => DrawingCssValueKind.DateTime,
                "time-span" => DrawingCssValueKind.TimeSpan,
                "orientation" => DrawingCssValueKind.Orientation,
                "horizontal-alignment" => DrawingCssValueKind.HorizontalAlignment,
                "vertical-alignment" => DrawingCssValueKind.VerticalAlignment,
                "image-stretch" => DrawingCssValueKind.ImageStretch,
                "image-sampling" => DrawingCssValueKind.ImageSampling,
                "text-layout-wrapping" => DrawingCssValueKind.TextLayoutWrapping,
                "text-layout-alignment" => DrawingCssValueKind.TextLayoutAlignment,
                "text-layout-trimming" => DrawingCssValueKind.TextLayoutTrimming,
                "text-layout-direction" => DrawingCssValueKind.TextLayoutDirection,
                "brush" => DrawingCssValueKind.Brush,
                "image-source" => DrawingCssValueKind.ImageSource,
                "font-family" => DrawingCssValueKind.FontFamily,
                "font-weight" => DrawingCssValueKind.FontWeight,
                "font-style" => DrawingCssValueKind.FontStyle,
                "thickness" => DrawingCssValueKind.Thickness,
                "corner-radius" => DrawingCssValueKind.CornerRadius,
                "grid-length" => DrawingCssValueKind.GridLength,
                "transform" => DrawingCssValueKind.Transform,
                "point" => DrawingCssValueKind.Point,
                "size" => DrawingCssValueKind.Size,
                "transform-origin" => DrawingCssValueKind.RelativePoint,
                "effects" => DrawingCssValueKind.Effects,
                "box-shadow" => DrawingCssValueKind.BoxShadow,
                _ => (DrawingCssValueKind?)null
            };
            if (kind.HasValue) return CompileVariableLiteral(typed.Groups[2].Value.Trim(), kind.Value);
        }
        if (StringLiteral.IsMatch(value)) return value;
        if (value == "null") return "null";
        if (value is "true" or "false") return value;
        if (DrawingCssValueCompiler.LooksLikeColor(value))
            return DrawingCssValueCompiler.CompileColor(value, brush: false);
        if (DrawingCssLengthCompiler.IsRelative(value) || DrawingCssLengthCompiler.NeedsLayout(value) || Regex.IsMatch(value,@"(?i)(?:px|dp|pt|in|cm|mm)\b")) return DrawingCssLengthCompiler.Scalar(value);
        return DrawingCssValueCompiler.CompileNumber(value);
    }

    private static string CompileVariableReference(string value,
        IReadOnlyDictionary<string, string> globals, IReadOnlySet<string> localNames,
        DrawingCssValueKind? expectedKind, bool nullable = false)
    {
        var match = VariableUse.Match(value);
        if (!match.Success) throw new DrawingCssValueCompiler.ValueException(
            $"Invalid CSS variable reference: '{value}'.", 0);
        var name = match.Groups[1].Value;
        if (!match.Groups[2].Success)
            return $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleVariableReference({Quote(name)})";
        var fallback = match.Groups[2].Value.Trim();
        string fallbackExpression;
        try
        {
            if (fallback == "null" && expectedKind.HasValue && !nullable)
                throw new FormatException("CSS null fallback requires a nullable target property.");
            fallbackExpression = fallback == "null" ? "null" : fallback.StartsWith("var(", StringComparison.Ordinal)
                ? CompileVariableReference(fallback, globals, localNames, expectedKind, nullable)
                : expectedKind is { } kind
                    ? CompileVariableLiteral(fallback, kind)
                    : CompileVariableValue(fallback, globals, localNames);
        }
        catch (DrawingCssValueCompiler.ValueException error)
        {
            throw new DrawingCssValueCompiler.ValueException(error.Message,
                match.Groups[2].Index + match.Groups[2].Value.Length - match.Groups[2].Value.TrimStart().Length + error.Offset);
        }
        catch (FormatException error)
        {
            throw new DrawingCssValueCompiler.ValueException(error.Message,
                match.Groups[2].Index + match.Groups[2].Value.Length - match.Groups[2].Value.TrimStart().Length);
        }
        return $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleVariableReference({Quote(name)}, {fallbackExpression})";
    }

    private static string CompileVariableLiteral(string value, DrawingCssValueKind kind)
        => value.StartsWith("resource(", StringComparison.Ordinal)
            ? CompileResourceValue(value)
            : DrawingClrValueScope.IsCustom(kind) || kind is DrawingCssValueKind.Decimal or DrawingCssValueKind.DateTime or DrawingCssValueKind.TimeSpan
                ? WrapClrVariable(CompileCssLiteral(value, kind)) : CompileCssLiteral(value, kind);

    private static string WrapClrVariable(string expression)
        => "global::MicroSugar.Mxui.DrawControls.DrawingStyleLiteral.From(" + expression + ")";

    // Shared by setters, variables and opt-in CLR constructor arguments.
    internal static string CompileCssLiteral(string value, DrawingCssValueKind kind)
    {
        if (kind == DrawingCssValueKind.Double && (DrawingCssLengthCompiler.IsRelative(value) || DrawingCssLengthCompiler.NeedsLayout(value)))
            return DrawingCssLengthCompiler.Scalar(value);
        if (kind is DrawingCssValueKind.Thickness or DrawingCssValueKind.CornerRadius && (DrawingCssLengthCompiler.IsRelative(value) || DrawingCssLengthCompiler.NeedsLayout(value)))
            return DrawingCssLengthCompiler.Box(value, kind == DrawingCssValueKind.CornerRadius, true);
        if (kind is DrawingCssValueKind.Color or DrawingCssValueKind.Brush && MicroSugar.Mxui.ColorSyntax.CssColorSyntax.IsCurrent(value))
            return "global::MicroSugar.Mxui.DrawControls.DrawingCurrentColor.Instance";
        var function = kind switch { DrawingCssValueKind.Decimal => "decimal", DrawingCssValueKind.DateTime => "date-time", DrawingCssValueKind.TimeSpan => "time-span", _ => null };
        if (function is not null && value.StartsWith(function + "(", StringComparison.Ordinal) && value.EndsWith(')'))
            value = value[(function.Length + 1)..^1].Trim();
        try
        {
            return kind switch
            {
                DrawingCssValueKind.Double => DrawingCssValueCompiler.CompileNumber(value),
                DrawingCssValueKind.Opacity => DrawingCssValueCompiler.CompileOpacity(value),
                DrawingCssValueKind.Effects => DrawingCssValueCompiler.CompileEffects(value),
                DrawingCssValueKind.BoxShadow => DrawingBoxShadowCompiler.Compile(value, contextual: true),
                DrawingCssValueKind.Transform => DrawingCssLengthCompiler.IsRelative(value) || DrawingCssLengthCompiler.NeedsLayout(value) || value.Contains("calc(", StringComparison.OrdinalIgnoreCase)
                    ? DrawingCssTransformCompiler.Compile(value) : DrawingCssValueCompiler.CompileTransform(value),
                DrawingCssValueKind.RelativePoint => DrawingCssBackgroundCompiler.Origin(value),
                DrawingCssValueKind.BrushPositionList => DrawingCssBackgroundCompiler.Position(value),
                DrawingCssValueKind.BrushSizeList => DrawingCssBackgroundCompiler.Size(value),
                DrawingCssValueKind.Point => DrawingCssValueCompiler.CompilePointOrSize(value, false),
                DrawingCssValueKind.Size => DrawingCssValueCompiler.CompilePointOrSize(value, true),
                DrawingCssValueKind.TransformSource => DrawingCssValueCompiler.CompileTransformSource(value),
                DrawingCssValueKind.Color => DrawingCssValueCompiler.CompilePaint(value, brush: false),
                DrawingCssValueKind.Brush => DrawingCssValueCompiler.CompilePaint(value, brush: true),
                DrawingCssValueKind.ImageSource => CompileImageSource(value),
                _ => CompileLiteral(value, kind, stringAttribute: false)
            };
        }
        catch (FormatException error) when (error is not DrawingCssValueCompiler.ValueException)
        { throw new DrawingCssValueCompiler.ValueException(error.Message, 0); }
    }

    internal static string CompileMotionColor(string value,DrawingCssValueKind kind)
        => "new global::MicroSugar.Mxui.DrawControls.DrawingCssColorValue("+(value.StartsWith("var(",StringComparison.Ordinal)?CompileVariableReference(value,new Dictionary<string,string>(),new HashSet<string>(),kind):value.StartsWith("resource(",StringComparison.Ordinal)?CompileResourceValue(value):CompileCssLiteral(value,kind))+")";

    private static string CompileResourceValue(string value)
    {
        if (!value.EndsWith(')'))
            throw new DrawingCssValueCompiler.ValueException($"Invalid CSS resource reference: '{value}'.", value.Length);
        var rawKey = value["resource(".Length..^1];
        var key = rawKey.Trim();
        if (!ResourceKey.IsMatch(key))
            throw new DrawingCssValueCompiler.ValueException($"Invalid CSS resource key: '{key}'.",
                "resource(".Length + rawKey.Length - rawKey.TrimStart().Length);
        return CompileResourceReference(key);
    }

    private static IReadOnlyList<(string Text, int Offset)> SplitDeclarations(string text)
    {
        var parts = new List<(string Text, int Offset)>();
        var start = 0;
        var depth = 0;
        var inString = false;
        for (var index = 0; index < text.Length; index++)
        {
            var current = text[index];
            if (inString)
            {
                if (current == '\\') { index++; continue; }
                if (current == '"') inString = false;
            }
            else if (current == '"') inString = true;
            else if (current == '(') depth++;
            else if (current == ')')
            {
                if (--depth < 0)
                    throw new CssDeclarationException(index,
                        new FormatException("Unbalanced CSS declaration parentheses."));
            }
            else if (current == ';' && depth == 0)
            {
                parts.Add((text[start..index], start));
                start = index + 1;
            }
        }
        if (inString || depth != 0)
            throw new CssDeclarationException(start + text[start..].Length - text[start..].TrimStart().Length,
                new FormatException("Unterminated CSS declaration value."));
        parts.Add((text[start..], start));
        return parts;
    }

    private static int FindDeclarationColon(string text)
    {
        var colon = -1;
        var depth = 0;
        var inString = false;
        for (var index = 0; index < text.Length; index++)
        {
            var current = text[index];
            if (inString)
            {
                if (current == '\\') { index++; continue; }
                if (current == '"') inString = false;
            }
            else if (current == '"') inString = true;
            else if (current == '(') depth++;
            else if (current == ')') depth--;
            else if (current == ':' && depth == 0)
            {
                if (colon >= 0) return -1;
                colon = index;
            }
        }
        return colon;
    }

    /// <summary>A style setter expression, or null when the value assigns nothing (a XAML keyword meaning "not set").</summary>
    internal static string? CompileSetter(string name, string value,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties, bool stringAttribute)
    {
        if (!properties.TryGetValue(name, out var symbol) || !QualifiedName.IsMatch(symbol.FieldName))
            throw new FormatException($"Unknown or invalid style property: '{name}'.");
        if (symbol.IsReadOnly) throw new FormatException($"Cannot set read-only property: '{name}'.");
        if ((stringAttribute || IsDrawingSizeProperty(symbol.FieldName)) && TryCompileKeyword(value, symbol, out var keyword))
            return keyword is null ? null : $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({symbol.FieldName}, {keyword})";
        if (symbol.ValueKind is DrawingCssValueKind.Color or DrawingCssValueKind.Brush && MicroSugar.Mxui.ColorSyntax.CssColorSyntax.IsCurrent(value))
            return $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({symbol.FieldName}, global::MicroSugar.Mxui.DrawControls.DrawingCurrentColor.Instance)";
        if (!stringAttribute && value.StartsWith("resource(", StringComparison.Ordinal))
        {
            return $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({symbol.FieldName}, {CompileResourceValue(value)})";
        }
        if (!stringAttribute && value == "null" && !symbol.IsNullable)
            throw new FormatException($"CSS null requires a nullable property: '{name}'.");
        var literal = !stringAttribute && value == "null" && symbol.IsNullable && IsNullableKind(symbol.ValueKind)
            ? "null" : stringAttribute
            ? CompileLiteral(value, symbol.ValueKind, stringAttribute: true)
            : CompileCssLiteral(value, symbol.ValueKind);
        return $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({symbol.FieldName}, {literal})";
    }

    private static bool IsDrawingSizeProperty(string fieldName) => fieldName is
        "global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty" or
        "global::MicroSugar.Mxui.DrawControls.DrawingElement.HeightProperty" or
        "global::MicroSugar.Mxui.DrawControls.DrawingElement.MaxWidthProperty" or
        "global::MicroSugar.Mxui.DrawControls.DrawingElement.MaxHeightProperty";

    internal static string CompileResourceReference(string key)
    {
        if (!ResourceKey.IsMatch(key)) throw new FormatException($"Invalid CSS resource key: '{key}'.");
        return $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleResourceReference({Quote(key)})";
    }

    internal static string CompileLocalAssignment(string variable, string name, string value,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties)
    {
        if (!properties.TryGetValue(name, out var symbol))
            throw new FormatException($"Unknown or invalid XAML property: '{name}'.");
        return CompileLocalAssignment(variable, symbol, value);
    }

    /// <summary>Standard XAML keywords of a double property (Avalonia, WPF and Mxui XAML): NaN / Auto ("automatic", "not set") and
    /// Infinity ("no limit") compile to what the property declares with [XamlKeywords] - 0, NaN, positive infinity, null, or no assignment (literal
    /// null). A nullable property without a declaration takes NaN / Auto as null; elsewhere the keyword is a build error, never a
    /// silent 0. Returns false when the value is not a keyword.</summary>
    internal static bool TryCompileKeyword(string value, DrawingCssPropertySymbol symbol, out string? literal)
    {
        literal = null;
        var text = value.Trim();
        var auto = text.Equals("NaN", StringComparison.OrdinalIgnoreCase) || text.Equals("Auto", StringComparison.OrdinalIgnoreCase);
        var unlimited = text.Equals("Infinity", StringComparison.OrdinalIgnoreCase) || text.Equals("+Infinity", StringComparison.OrdinalIgnoreCase);
        if (!auto && !unlimited || symbol.ValueKind != DrawingCssValueKind.Double) return false;
        var declared = KeywordMeanings(symbol);
        var meaning = auto ? declared.Auto : declared.Unlimited;
        if (meaning == "Invalid" && auto && symbol.IsNullable) meaning = "Null";
        literal = meaning switch
        {
            "Zero" => "0d",
            "NaN" => "double.NaN",
            "PositiveInfinity" => "double.PositiveInfinity",
            "Null" when symbol.IsNullable => "null",
            "Unset" => null,
            _ => throw new FormatException($"'{text}' has no meaning for property '{symbol.FieldName}' " +
                "(declare it with [XamlKeywords] on the property field, or write a number).")
        };
        return true;
    }

    // "Auto,Unlimited" as declared; an unscoped symbol whose owners disagree has no single meaning.
    private static (string Auto, string Unlimited) KeywordMeanings(DrawingCssPropertySymbol symbol)
    {
        var declared = symbol.Keywords;
        if (declared is null && symbol.OwnerKeywords is { Count: > 0 } owners && owners.Values.Distinct(StringComparer.Ordinal).Count() == 1)
            declared = owners.Values.First();
        var parts = (declared ?? "Invalid,Invalid").Split(',');
        return (parts[0], parts.Length > 1 ? parts[1] : "Invalid");
    }

    internal static string CompileLocalAssignment(string variable, DrawingCssPropertySymbol symbol, string value)
    {
        if (symbol.IsReadOnly) throw new FormatException($"Cannot set read-only XAML property: '{symbol.FieldName}'.");
        if (!QualifiedName.IsMatch(symbol.FieldName))
            throw new FormatException($"Invalid XAML property field: '{symbol.FieldName}'.");
        // NaN / Auto / Infinity: the property's declared meaning; "not set" assigns nothing.
        if (TryCompileKeyword(value, symbol, out var keyword))
            return keyword is null ? "" : $"{variable}.SetValue({symbol.FieldName}, {keyword});";
        if (symbol.ValueKind is DrawingCssValueKind.RelativePoint or DrawingCssValueKind.Transform or DrawingCssValueKind.BoxShadow &&
            (DrawingCssLengthCompiler.IsRelative(value) || value.Contains("calc(", StringComparison.OrdinalIgnoreCase) || symbol.ValueKind == DrawingCssValueKind.Transform && DrawingCssLengthCompiler.NeedsLayout(value)))
        {
            var expression = CompileCssLiteral(value, symbol.ValueKind);
            return symbol.ValueKind == DrawingCssValueKind.BoxShadow && !expression.Contains("DrawingCssShadowValue(", StringComparison.Ordinal)
                ? $"{variable}.SetValue({symbol.FieldName}, {expression});"
                : $"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {symbol.FieldName}, {expression});";
        }
        if (symbol.ValueKind == DrawingCssValueKind.Double && (DrawingCssLengthCompiler.IsRelative(value) || DrawingCssLengthCompiler.NeedsLayout(value) || value.Contains("calc(",StringComparison.OrdinalIgnoreCase)))
            return $"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {symbol.FieldName}, {DrawingCssLengthCompiler.Scalar(value)});";
        if (symbol.ValueKind is DrawingCssValueKind.Thickness or DrawingCssValueKind.CornerRadius &&
            (DrawingCssLengthCompiler.IsRelative(value) || DrawingCssLengthCompiler.NeedsLayout(value) || value.Contains("calc(",StringComparison.OrdinalIgnoreCase)))
            return $"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {symbol.FieldName}, {DrawingCssLengthCompiler.Box(value, symbol.ValueKind == DrawingCssValueKind.CornerRadius, false)});";
        if (symbol.ValueKind is DrawingCssValueKind.Color or DrawingCssValueKind.Brush && DrawingCssPaintCompiler.NeedsFactory(value))
            return $"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {symbol.FieldName}, {DrawingCssValueCompiler.CompilePaint(value, symbol.ValueKind == DrawingCssValueKind.Brush)});";
        if (symbol.ValueKind is DrawingCssValueKind.Color or DrawingCssValueKind.Brush && MicroSugar.Mxui.ColorSyntax.CssColorSyntax.IsCurrent(value))
            return $"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {symbol.FieldName}, global::MicroSugar.Mxui.DrawControls.DrawingCurrentColor.Instance);";
        return $"{variable}.SetValue({symbol.FieldName}, {CompileLiteral(value, symbol.ValueKind, stringAttribute: true)});";
    }

    internal static bool IsValidQualifiedType(string typeName) => QualifiedName.IsMatch(typeName);
    internal static bool IsValidIdentifier(string name) => Identifier.IsMatch(name);
    internal static void ValidateFactoryName(string namespaceName, string className)
    {
        if (!IsNamespace(namespaceName)) throw new ArgumentException("A valid C# namespace is required.", nameof(namespaceName));
        if (!Identifier.IsMatch(className)) throw new ArgumentException("A valid C# class name is required.", nameof(className));
    }

    internal static string CompileLiteral(string value, DrawingCssValueKind kind, bool stringAttribute) => kind switch
    {
        _ when DrawingClrValueScope.IsCustom(kind) => DrawingClrValueScope.Literal(value, kind, stringAttribute),
        DrawingCssValueKind.CacheMode => DrawingXamlCacheModeCompiler.Literal(value),
        DrawingCssValueKind.GridLength => DrawingXamlGridCompiler.CompileLength(value),
        DrawingCssValueKind.Integer when int.TryParse(value.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer)
            => integer.ToString(CultureInfo.InvariantCulture),
        DrawingCssValueKind.Decimal when decimal.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var decimalValue)
            => decimalValue.ToString(CultureInfo.InvariantCulture) + "m",
        DrawingCssValueKind.DateTime when DateTime.TryParseExact(value.Trim(), new[] { "yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm:ss", "O" },
            CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)
            => "new global::System.DateTime(" + date.Ticks.ToString(CultureInfo.InvariantCulture) + "L, global::System.DateTimeKind." + date.Kind + ")",
        DrawingCssValueKind.Uri when Uri.TryCreate(value.Trim(), UriKind.RelativeOrAbsolute, out _)
            => "new global::System.Uri(" + Quote(value.Trim()) + ", global::System.UriKind.RelativeOrAbsolute)",
        DrawingCssValueKind.TimeSpan when TimeSpan.TryParseExact(value.Trim(), "c", CultureInfo.InvariantCulture, out var time)
            => "global::System.TimeSpan.FromTicks(" + time.Ticks.ToString(CultureInfo.InvariantCulture) + "L)",
        DrawingCssValueKind.SlideNavigationTransitionEffect or DrawingCssValueKind.PageTransition or DrawingCssValueKind.Orientation or DrawingCssValueKind.HorizontalAlignment or DrawingCssValueKind.VerticalAlignment or DrawingCssValueKind.ImageStretch or DrawingCssValueKind.ImageSampling or
            DrawingCssValueKind.TextLayoutWrapping or DrawingCssValueKind.TextLayoutAlignment or
            DrawingCssValueKind.TextLayoutTrimming or DrawingCssValueKind.TextLayoutDirection => CompileEnum(value, kind),
        DrawingCssValueKind.String when stringAttribute => Quote(value),
        DrawingCssValueKind.Character => CompileCharacter(value, stringAttribute),
        DrawingCssValueKind.Object when stringAttribute => Quote(value),
        DrawingCssValueKind.Object when StringLiteral.IsMatch(value) => value,
        DrawingCssValueKind.Boolean when stringAttribute && bool.TryParse(value, out var boolean) => boolean ? "true" : "false",
        DrawingCssValueKind.String when StringLiteral.IsMatch(value) => value,
        DrawingCssValueKind.Color when stringAttribute => DrawingCssValueCompiler.CompilePaint(value, brush: false),
        DrawingCssValueKind.Brush when stringAttribute => DrawingCssValueCompiler.CompilePaint(value, brush: true),
        DrawingCssValueKind.ImageSource => CompileImageSource(value),
        DrawingCssValueKind.FontFamily => CompileFontFamily(value, stringAttribute),
        DrawingCssValueKind.FontWeight => value.ToLowerInvariant() switch
        {
            "normal" => "global::MicroSugar.Mxui.Typography.FontWeight.Normal",
            "bold" => "global::MicroSugar.Mxui.Typography.FontWeight.Bold",
            "thin" => "global::MicroSugar.Mxui.Typography.FontWeight.Thin",
            "extralight" or "extra-light" => "global::MicroSugar.Mxui.Typography.FontWeight.ExtraLight",
            "light" => "global::MicroSugar.Mxui.Typography.FontWeight.Light",
            "medium" => "global::MicroSugar.Mxui.Typography.FontWeight.Medium",
            "semibold" or "semi-bold" => "global::MicroSugar.Mxui.Typography.FontWeight.SemiBold",
            "extrabold" or "extra-bold" => "global::MicroSugar.Mxui.Typography.FontWeight.ExtraBold",
            "black" => "global::MicroSugar.Mxui.Typography.FontWeight.Black",
            "extrablack" or "extra-black" => "global::MicroSugar.Mxui.Typography.FontWeight.ExtraBlack",
            _ when int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var weight) && weight is >= 100 and <= 1000
                => "global::MicroSugar.Mxui.Typography.FontWeightExtensions.FromOpenTypeWeight(" + weight.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")",
            _ => throw new FormatException($"Invalid FontWeight literal: '{value}'.")
        },
        DrawingCssValueKind.FontStyle => value.ToLowerInvariant() switch
        {
            "normal" => "global::MicroSugar.Mxui.Typography.FontStyle.Normal",
            "italic" => "global::MicroSugar.Mxui.Typography.FontStyle.Italic",
            _ => throw new FormatException($"Invalid FontStyle literal: '{value}'.")
        },
        DrawingCssValueKind.Thickness => CompileBoxValue(value, "Thickness", !stringAttribute),
        DrawingCssValueKind.CornerRadius => CompileBoxValue(value, "CornerRadius", !stringAttribute),
        DrawingCssValueKind.Double when stringAttribute && value.Contains(',') && CompileBoxValue(value, "Thickness", css: false) is not null =>
            value.Split(',').Select(p => double.Parse(p.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture)).Max().ToString("R", CultureInfo.InvariantCulture) + "d",
        DrawingCssValueKind.Double when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number) => number.ToString("R", CultureInfo.InvariantCulture) + "d",
        DrawingCssValueKind.Opacity when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var opacity)
            && double.IsFinite(opacity) && opacity is >= 0 and <= 1 =>
                opacity.ToString("R", CultureInfo.InvariantCulture) + "d",
        DrawingCssValueKind.Effects => DrawingCssValueCompiler.CompileEffects(value),
        DrawingCssValueKind.BoxShadow => DrawingBoxShadowCompiler.Compile(value),
        DrawingCssValueKind.BrushPositionList => DrawingCssBackgroundCompiler.Position(value, contextual: false),
        DrawingCssValueKind.BrushSizeList => DrawingCssBackgroundCompiler.Size(value, contextual: false),
        DrawingCssValueKind.Transform => DrawingCssValueCompiler.CompileTransform(value),
                DrawingCssValueKind.RelativePoint => DrawingCssValueCompiler.CompileRelativePoint(value),
                DrawingCssValueKind.Point => DrawingCssValueCompiler.CompilePointOrSize(value, false),
                DrawingCssValueKind.Size => DrawingCssValueCompiler.CompilePointOrSize(value, true),
                DrawingCssValueKind.TransformSource => DrawingCssValueCompiler.CompileTransformSource(value),
        DrawingCssValueKind.Boolean when value is "true" or "false" => value,
        _ => throw new FormatException($"Invalid {kind} CSS literal: '{value}'.")
    };

    private static string CompileCharacter(string value, bool stringAttribute)
    {
        var text = stringAttribute ? value : System.Text.Json.JsonSerializer.Deserialize<string>(CanonicalString(value))!;
        if (text.Length != 1 || char.IsSurrogate(text[0])) throw new FormatException("A character literal requires exactly one non-surrogate UTF-16 character.");
        return "(char)0x" + ((int)text[0]).ToString("X4", CultureInfo.InvariantCulture);
    }
    private static string CompileBoxValue(string value, string type, bool css)
    {
        if (css && type == "CornerRadius" && DrawingCssLengthCompiler.HasRadiusSeparator(value))
            return DrawingCssLengthCompiler.ConstantCorners(value);
        var shorthand = css && !value.Contains(',');
        var parts = shorthand ? SplitBoxShorthand(value) : value.Split(',');
        if (shorthand)
        {
            if (parts.Length is < 1 or > 4) throw new FormatException($"{type} CSS shorthand requires one to four numbers or px lengths.");
            // CSS whitespace order is top/right/bottom/left; legacy comma order is unchanged.
            var top = parts[0]; var right = parts.Length > 1 ? parts[1] : top;
            var bottom = parts.Length > 2 ? parts[2] : top; var left = parts.Length > 3 ? parts[3] : right;
            if (parts.Length > 1) parts = type == "Thickness" ? new[] { left, top, right, bottom } : new[] { top, right, bottom, left };
        }
        if (parts.Length is not (1 or 2 or 4))
            throw new FormatException($"{type} requires one, two, or four comma-separated numbers.");
        var arguments = parts.Select(part =>
        {
            var token = part.Trim();
            if (css) return DrawingCssValueCompiler.CompileNumber(token);
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
                !double.IsFinite(number))
                throw new FormatException($"Invalid {type} component: '{token}'.");
            return number.ToString("R", CultureInfo.InvariantCulture) + "d";
        });
        return $"new global::MicroSugar.Mxui.{type}({string.Join(", ", arguments)})";
    }

    private static string ReadFunctionArgument(string text, ref int position, string prefix)
    {
        var start = position;
        position += prefix.Length;
        var content = position;
        var depth = 1;
        var brackets = 0;
        var quote = '\0';
        for (; position < text.Length; position++)
        {
            var c = text[position];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c == '[') { brackets++; continue; }
            if (c == ']') { brackets--; continue; }
            if (brackets != 0) continue;
            if (c == '(') depth++;
            if (c == ')' && --depth == 0) return text[content..position++];
        }
        throw new CssSelectorException(start, new FormatException("Unclosed selector function."));
    }

    internal static (int Step, int Offset) ParseNthFormula(string text)
    {
        var formula = text.Trim();
        if (formula.Equals("odd", StringComparison.OrdinalIgnoreCase)) return (2, 1);
        if (formula.Equals("even", StringComparison.OrdinalIgnoreCase)) return (2, 0);
        if (int.TryParse(formula, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ordinal)) return (0, ordinal);
        var match = Regex.Match(formula, @"^([+-]?\d*)[nN](?:\s*([+-])\s*(\d+))?$", RegexOptions.CultureInvariant);
        if (!match.Success) throw new FormatException("A sibling selector requires odd, even, an integer or An+B.");
        var coefficient = match.Groups[1].Value;
        if (coefficient is "" or "+") coefficient = "1";
        if (coefficient == "-") coefficient = "-1";
        if (!int.TryParse(coefficient, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var step) ||
            !int.TryParse(match.Groups[2].Success ? match.Groups[2].Value + match.Groups[3].Value : "0",
                NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var offset))
            throw new FormatException("Sibling selector coefficients must be 32-bit integers.");
        return (step, offset);
    }

    internal static string? TemplateOwnerSelectorType(string text, IReadOnlyDictionary<string, string> types, string? scopeType = null)
    {
        var boundary = -1;
        var parentheses = 0;
        var brackets = 0;
        var quote = '\0';
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c == '[') brackets++;
            else if (c == ']') brackets--;
            else if (brackets == 0)
            {
                if (c == '(') parentheses++;
                else if (c == ')') parentheses--;
                else if (parentheses == 0 && text.AsSpan(i).StartsWith("/template/", StringComparison.Ordinal))
                { boundary = i; i += "/template/".Length - 1; }
            }
        }
        return boundary >= 0 ? TerminalSelectorType(text[..boundary], types, scopeType) : scopeType;
    }

    /// <summary>Finds the selected target, ignoring whitespace/combinators inside functions and property values.</summary>
    internal static string? TerminalSelectorType(string text, IReadOnlyDictionary<string, string> types, string? scopeType = null)
    {
        text = text.Trim();
        var start = 0;
        var parentheses = 0;
        var brackets = 0;
        var quote = '\0';
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c == '[') brackets++;
            else if (c == ']') brackets--;
            else if (brackets == 0)
            {
                if (c == '(') parentheses++;
                else if (c == ')') parentheses--;
                else if (parentheses == 0 && (char.IsWhiteSpace(c) || c is '>' or '/')) start = i + 1;
            }
        }
        var compound = text[start..].Trim();
        if (compound.StartsWith('^')) return scopeType;
        if (compound.StartsWith(":is(", StringComparison.Ordinal)) compound = compound[4..].Split(')')[0].Trim();
        var name = Regex.Match(compound, @"^[A-Za-z_][A-Za-z0-9_]*").Value;
        return types.TryGetValue(name, out var type) ? type : null;
    }

    internal static IReadOnlyList<string> SplitSelectorList(string text)
    {
        var parts = new List<string>(); var start = 0; var brackets = 0; var parentheses = 0; var quote = '\0';
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (c == '[') brackets++;
            else if (c == ']' && --brackets < 0) throw new CssSelectorException(i, new FormatException("Unexpected closing property bracket."));
            else if (brackets == 0 && c == '(') parentheses++;
            else if (brackets == 0 && c == ')' && --parentheses < 0) throw new CssSelectorException(i, new FormatException("Unexpected closing selector parenthesis."));
            else if (c == ',' && brackets == 0 && parentheses == 0) { parts.Add(text[start..i]); start = i + 1; }
        }
        if (quote != '\0' || brackets != 0 || parentheses != 0)
            throw new CssSelectorException(text.Length, new FormatException("Unclosed selector quote, bracket or parenthesis."));
        parts.Add(text[start..]); return parts;
    }

    private static string[] SplitBoxShorthand(string value)
    {
        var parts = new List<string>(); var depth = 0; var start = 0;
        for (var index = 0; index <= value.Length; index++)
        {
            if (index < value.Length)
            {
                if (value[index] == '(') depth++;
                if (value[index] == ')' && --depth < 0) throw new FormatException("Unbalanced layout expression.");
            }
            if (index != value.Length && (!char.IsWhiteSpace(value[index]) || depth != 0)) continue;
            if (index > start) parts.Add(value[start..index]);
            start = index + 1;
        }
        if (depth != 0) throw new FormatException("Unbalanced layout expression.");
        return parts.ToArray();
    }

    internal static string? ConstructorArgumentFunction(DrawingCssValueKind kind) => kind switch
    {
        DrawingCssValueKind.Decimal => "decimal",
        DrawingCssValueKind.DateTime => "date-time",
        DrawingCssValueKind.TimeSpan => "time-span",
        DrawingCssValueKind.Brush => "brush",
        DrawingCssValueKind.Thickness => "thickness",
        DrawingCssValueKind.CornerRadius => "corner-radius",
        DrawingCssValueKind.BoxShadow => "box-shadow",
        DrawingCssValueKind.GridLength => "grid-length",
        DrawingCssValueKind.ImageSource => "image-source",
        DrawingCssValueKind.FontFamily => "font-family",
        DrawingCssValueKind.FontWeight => "font-weight",
        DrawingCssValueKind.FontStyle => "font-style",
        _ => null
    };

    private static string CompileFontFamily(string value, bool stringAttribute)
    {
        var parts = new List<string>(); var start = 0; var depth = 0; var quoted = false;
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (quoted && character == '\\') { index++; continue; }
            if (character == '"') quoted = !quoted;
            if (quoted) continue;
            if (character == '(') depth++;
            if (character == ')' && --depth < 0) throw new FormatException("Invalid font-family expression.");
            if (character == ',' && depth == 0) { parts.Add(value[start..index].Trim()); start = index + 1; }
        }
        if (quoted || depth != 0) throw new FormatException("Invalid font-family expression.");
        parts.Add(value[start..].Trim());
        if (parts.Count > 32 || parts.Any(part => part.Length == 0)) throw new FormatException("Expected 1 to 32 font family candidates.");
        const string family = "global::MicroSugar.Mxui.Typography.FontFamily";
        string? result = null;
        for (var index = 0; index < parts.Count; index++)
        {
            var part = parts[index];
            if (part == "application")
            {
                if (index != 0) throw new FormatException("application must be the first font-family candidate.");
                result = family + ".Application";
                continue;
            }
            if (part == "system")
            {
                if (index != parts.Count - 1) throw new FormatException("system must be the last font-family candidate.");
                continue;
            }
            var embedded = part.StartsWith("embedded(", StringComparison.Ordinal) && part.EndsWith(')');
            var name = embedded ? part[9..^1].Trim() : part;
            var literal = name.StartsWith('"') ? CanonicalString(name) : !embedded && stringAttribute ? Quote(name) :
                throw new FormatException("Font candidates require quoted CSS names or embedded(\"key\").");
            if (string.IsNullOrWhiteSpace(System.Text.Json.JsonSerializer.Deserialize<string>(literal)))
                throw new FormatException("A font family name or asset key is required.");
            if (result is null) result = $"{family}.{(embedded ? "Embedded" : "Installed")}({literal})";
            else result += $".WithFallback(new global::MicroSugar.Mxui.Typography.FontFamilySource(global::MicroSugar.Mxui.Typography.FontFamilySourceKind.{(embedded ? "Embedded" : "Installed")}, {literal}))";
        }
        return result ?? family + ".System";
    }

    private static string CompileImageSource(string value)
    {
        // The resource identity is platform-neutral. File paths are explicit and keep
        // their existing host-specific meaning; arbitrary URL fetching is not implied.
        if (value.StartsWith("asset(", StringComparison.Ordinal) && value.EndsWith(")", StringComparison.Ordinal))
        {
            var argument = value.Substring(6, value.Length - 7).Trim();
            if (argument.StartsWith('"'))
                return $"global::MicroSugar.Mxui.ImageSource.FromAsset({CanonicalString(argument)})";
        }
        if (value.StartsWith("file(", StringComparison.Ordinal) && value.EndsWith(")", StringComparison.Ordinal))
        {
            var argument = value.Substring(5, value.Length - 6).Trim();
            if (argument.StartsWith('"'))
                return $"global::MicroSugar.Mxui.ImageSource.FromFile({CanonicalString(argument)})";
        }
        if (value.StartsWith("asset:", StringComparison.Ordinal) && value.Length > 6)
            return $"global::MicroSugar.Mxui.ImageSource.FromAsset({Quote(value[6..])})";
        if (value.StartsWith("file:", StringComparison.Ordinal) && value.Length > 5)
            return $"global::MicroSugar.Mxui.ImageSource.FromFile({Quote(value[5..])})";
        throw new FormatException("Image source must use asset(\"name\") / file(\"path\") in CSS, or asset:name / file:path in XAML.");
    }

    internal static string CanonicalString(string literal)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonSerializer.Deserialize<string>(literal)
                ?? throw new FormatException("Expected a quoted JSON string."));
        }
        catch (System.Text.Json.JsonException error)
        { throw new FormatException("Invalid quoted JSON string.", error); }
    }

    private static bool IsNamespace(string value)
        => !string.IsNullOrEmpty(value) && value.Split('.').All(part => Identifier.IsMatch(part));

    internal static string Quote(string value)
    {
        var builder = new StringBuilder("\"");
        foreach (var c in value)
        {
            if (c is '"' or '\\') builder.Append('\\').Append(c);
            else if (c == '\r') builder.Append("\\r");
            else if (c == '\n') builder.Append("\\n");
            else if (c == '\t') builder.Append("\\t");
            else builder.Append(c);
        }
        return builder.Append('"').ToString();
    }
}
