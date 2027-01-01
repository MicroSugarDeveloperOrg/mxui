using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class BindingTextNoThrowContractTests
{
    private static readonly string[] DiscoveryReferences = BuildReferences();

    private static string[] BuildReferences()
    {
        var framework = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        return ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => path != typeof(BindingTextNoThrowContractTests).Assembly.Location &&
                (path.StartsWith(framework, StringComparison.OrdinalIgnoreCase) ||
                 Path.GetFileName(path).StartsWith("Mxui.", StringComparison.OrdinalIgnoreCase)))
            .Append(typeof(DrawingPanel).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static (Assembly Assembly, string Generated) CompileAndLoad(string modelSource, string xaml)
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-c447-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var modelPath = Path.Combine(root, "Model.cs");
            var contextPath = Path.Combine(root, "types.txt");
            File.WriteAllText(modelPath, modelSource);
            File.WriteAllLines(contextPath, DiscoveryReferences.Select(r => "R|" + r).Append("S|" + modelPath));

            var compiled = BuiltInCompilerMetadataContractTests.Compile(xaml, discoveryContext: contextPath);
            Assert.AreEqual(0, compiled.Code, compiled.Errors);

            var csharp = CSharpCompilation.Create(
                "C447Runtime_" + Guid.NewGuid().ToString("N"),
                [CSharpSyntaxTree.ParseText(modelSource), CSharpSyntaxTree.ParseText(compiled.Generated)],
                DiscoveryReferences.Select(r => MetadataReference.CreateFromFile(r)),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var errors = csharp.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.AreEqual(0, errors.Length, string.Join("\n", errors.Select(e => e.ToString())));

            using var stream = new MemoryStream();
            var emit = csharp.Emit(stream);
            Assert.IsTrue(emit.Success, string.Join("\n", emit.Diagnostics));
            return (Assembly.Load(stream.ToArray()), compiled.Generated);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static int CountFirstChance(Action action, List<string>? samples = null)
    {
        var count = 0;
        var threadId = Environment.CurrentManagedThreadId;
        void Handler(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (Environment.CurrentManagedThreadId != threadId) return;
            count++;
            if (samples is not null && samples.Count < 8)
                samples.Add($"{args.Exception.GetType().Name}: {args.Exception.Message}");
        }
        AppDomain.CurrentDomain.FirstChanceException += Handler;
        try { action(); }
        finally { AppDomain.CurrentDomain.FirstChanceException -= Handler; }
        return count;
    }

    [TestMethod]
    [DataRow("zh-CN")]
    [DataRow("de-DE")]
    [DataRow("en-US")]
    public void CompiledTwoWayImplicitBuiltInTextBindingsProduceZeroFirstChanceExceptions(string cultureName)
    {
        const string modelSource = """
            #nullable enable
            using System;
            using System.ComponentModel;
            using System.Runtime.CompilerServices;
            namespace Example;
            public sealed class AllBuiltInModel : INotifyPropertyChanged
            {
                public int IntVal { get; set; } = 72;
                public int? NullableIntVal { get; set; } = 72;
                public double DoubleVal { get; set; } = 12.5;
                public double? NullableDoubleVal { get; set; } = 12.5;
                public decimal DecimalVal { get; set; } = 99.25m;
                public decimal? NullableDecimalVal { get; set; } = 99.25m;
                public float FloatVal { get; set; } = 3.5f;
                public float? NullableFloatVal { get; set; } = 3.5f;
                public byte ByteVal { get; set; } = 12;
                public byte? NullableByteVal { get; set; } = 12;
                public sbyte SByteVal { get; set; } = -12;
                public sbyte? NullableSByteVal { get; set; } = -12;
                public short ShortVal { get; set; } = 320;
                public short? NullableShortVal { get; set; } = 320;
                public ushort UShortVal { get; set; } = 320;
                public ushort? NullableUShortVal { get; set; } = 320;
                public uint UIntVal { get; set; } = 4200u;
                public uint? NullableUIntVal { get; set; } = 4200u;
                public long LongVal { get; set; } = 90000L;
                public long? NullableLongVal { get; set; } = 90000L;
                public ulong ULongVal { get; set; } = 90000UL;
                public ulong? NullableULongVal { get; set; } = 90000UL;
                public bool BoolVal { get; set; } = true;
                public bool? NullableBoolVal { get; set; } = true;
                public DateTime DateVal { get; set; } = new DateTime(2027, 1, 2);
                public DateTime? NullableDateVal { get; set; } = new DateTime(2027, 1, 2);
                public TimeSpan SpanVal { get; set; } = TimeSpan.FromMinutes(15);
                public TimeSpan? NullableSpanVal { get; set; } = TimeSpan.FromMinutes(15);
                public char CharVal { get; set; } = 'A';
                public char? NullableCharVal { get; set; } = 'A';
                public event PropertyChangedEventHandler? PropertyChanged;
                public void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
            """;

        const string xaml = """
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:AllBuiltInModel">
              <DrawingTextBox x:Name="IntBox" Text="{Binding IntVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NIntBox" Text="{Binding NullableIntVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="DoubleBox" Text="{Binding DoubleVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NDoubleBox" Text="{Binding NullableDoubleVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="DecimalBox" Text="{Binding DecimalVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NDecimalBox" Text="{Binding NullableDecimalVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="FloatBox" Text="{Binding FloatVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NFloatBox" Text="{Binding NullableFloatVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="ByteBox" Text="{Binding ByteVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NByteBox" Text="{Binding NullableByteVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="SByteBox" Text="{Binding SByteVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NSByteBox" Text="{Binding NullableSByteVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="ShortBox" Text="{Binding ShortVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NShortBox" Text="{Binding NullableShortVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="UShortBox" Text="{Binding UShortVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NUShortBox" Text="{Binding NullableUShortVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="UIntBox" Text="{Binding UIntVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NUIntBox" Text="{Binding NullableUIntVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="LongBox" Text="{Binding LongVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NLongBox" Text="{Binding NullableLongVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="ULongBox" Text="{Binding ULongVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NULongBox" Text="{Binding NullableULongVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="BoolBox" Text="{Binding BoolVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NBoolBox" Text="{Binding NullableBoolVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="DateBox" Text="{Binding DateVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NDateBox" Text="{Binding NullableDateVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="SpanBox" Text="{Binding SpanVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NSpanBox" Text="{Binding NullableSpanVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="CharBox" Text="{Binding CharVal, Mode=TwoWay}" />
              <DrawingTextBox x:Name="NCharBox" Text="{Binding NullableCharVal, Mode=TwoWay}" />
            </DrawingStack>
            """;

        var (assembly, _) = CompileAndLoad(modelSource, xaml);
        var modelType = assembly.GetType("Example.AllBuiltInModel")!;
        var createMethod = assembly.GetTypes()
            .Select(t => t.GetMethod("Create", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes))
            .First(m => m is not null)!;

        var savedCulture = CultureInfo.CurrentCulture;
        var savedUi = CultureInfo.CurrentUICulture;
        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            var model = Activator.CreateInstance(modelType)!;
            using var scene = new DrawingScene();
            var root = (DrawingStack)createMethod.Invoke(null, null)!;
            root.DataContext = model;
            scene.Content = root;
            scene.OnLoaded();

            var boxes = root.Children.OfType<DrawingTextBox>().ToDictionary(b => b.Name!);
            string decSep = culture.NumberFormat.NumberDecimalSeparator;
            string grpSep = culture.NumberFormat.NumberGroupSeparator;

            var cases = new (string Box, string NullableBox, string Prop, string NullableProp, string ValidText, object ExpectedValid, string InvalidText, string? OverflowText)[]
            {
                ("IntBox", "NIntBox", "IntVal", "NullableIntVal", $"1{grpSep}234", 1234, "abc", "99999999999999999999"),
                ("DoubleBox", "NDoubleBox", "DoubleVal", "NullableDoubleVal", $"1{decSep}5", 1.5d, "abc", null),
                ("DecimalBox", "NDecimalBox", "DecimalVal", "NullableDecimalVal", $"2{grpSep}345{decSep}5", 2345.5m, "abc", "99999999999999999999999999999999999"),
                ("FloatBox", "NFloatBox", "FloatVal", "NullableFloatVal", $"2{decSep}25", 2.25f, "abc", null),
                ("ByteBox", "NByteBox", "ByteVal", "NullableByteVal", "200", (byte)200, "abc", "300"),
                ("SByteBox", "NSByteBox", "SByteVal", "NullableSByteVal", "-50", (sbyte)-50, "abc", "200"),
                ("ShortBox", "NShortBox", "ShortVal", "NullableShortVal", $"1{grpSep}200", (short)1200, "abc", "99999"),
                ("UShortBox", "NUShortBox", "UShortVal", "NullableUShortVal", $"1{grpSep}200", (ushort)1200, "abc", "-1"),
                ("UIntBox", "NUIntBox", "UIntVal", "NullableUIntVal", $"1{grpSep}200", 1200u, "abc", "-1"),
                ("LongBox", "NLongBox", "LongVal", "NullableLongVal", $"1{grpSep}200", 1200L, "abc", "99999999999999999999999999999"),
                ("ULongBox", "NULongBox", "ULongVal", "NullableULongVal", $"1{grpSep}200", 1200UL, "abc", "-1"),
                ("BoolBox", "NBoolBox", "BoolVal", "NullableBoolVal", "false", false, "maybe", null),
                ("DateBox", "NDateBox", "DateVal", "NullableDateVal", new DateTime(2027, 5, 6).ToString(culture), new DateTime(2027, 5, 6), "notadate", null),
                ("SpanBox", "NSpanBox", "SpanVal", "NullableSpanVal", TimeSpan.FromMinutes(42).ToString(null, culture), TimeSpan.FromMinutes(42), "notats", null),
                ("CharBox", "NCharBox", "CharVal", "NullableCharVal", "Z", 'Z', "ab", null),
            };

            foreach (var c in cases)
            {
                var box = boxes[c.Box];
                var nbox = boxes[c.NullableBox];
                var prop = modelType.GetProperty(c.Prop)!;
                var nprop = modelType.GetProperty(c.NullableProp)!;
                var samples = new List<string>();

                // 1. Valid culture-formatted value writes cleanly with 0 exceptions
                var validEx = CountFirstChance(() =>
                {
                    box.Text = c.ValidText;
                    nbox.Text = c.ValidText;
                }, samples);
                Assert.AreEqual(0, validEx, $"{cultureName} {c.Prop} valid threw: {string.Join("; ", samples)}");
                Assert.AreEqual(c.ExpectedValid, prop.GetValue(model), $"{cultureName} {c.Prop} valid write");
                Assert.AreEqual(c.ExpectedValid, nprop.GetValue(model), $"{cultureName} {c.NullableProp} valid write");
                Assert.IsFalse(box.HasValidationErrors, $"{cultureName} {c.Prop} valid errors");
                Assert.IsFalse(nbox.HasValidationErrors, $"{cultureName} {c.NullableProp} valid errors");

                // 2. Clearing non-nullable -> 0 FirstChanceException, SourceWrite validation error, source unchanged, caret at 0
                samples.Clear();
                var clearEx = CountFirstChance(() =>
                {
                    box.CaretIndex = box.Text?.Length ?? 0;
                    box.Text = "";
                }, samples);
                Assert.AreEqual(0, clearEx, $"{cultureName} {c.Prop} clear threw: {string.Join("; ", samples)}");
                Assert.AreEqual(c.ExpectedValid, prop.GetValue(model), $"{cultureName} {c.Prop} source must remain unchanged");
                Assert.AreEqual(1, box.ValidationErrors.Count, $"{cultureName} {c.Prop} clear validation error count");
                Assert.AreEqual(DataValidationErrorKind.SourceWrite, box.ValidationErrors[0].Kind);
                Assert.AreEqual("A value is required.", box.ValidationErrors[0].Message, $"{cultureName} {c.Prop} empty message");
                Assert.AreEqual(0, box.CaretIndex, $"{cultureName} {c.Prop} caret index after clear");

                // 3. Clearing nullable -> 0 FirstChanceException, null written, 0 errors
                samples.Clear();
                var clearNullEx = CountFirstChance(() => nbox.Text = "", samples);
                Assert.AreEqual(0, clearNullEx, $"{cultureName} {c.NullableProp} clear threw: {string.Join("; ", samples)}");
                Assert.IsNull(nprop.GetValue(model), $"{cultureName} {c.NullableProp} should become null");
                Assert.IsFalse(nbox.HasValidationErrors, $"{cultureName} {c.NullableProp} clear errors");

                // 4. Invalid text -> 0 FirstChanceException, SourceWrite error, source unchanged
                samples.Clear();
                var invEx = CountFirstChance(() =>
                {
                    box.Text = c.InvalidText;
                    nbox.Text = c.InvalidText;
                }, samples);
                Assert.AreEqual(0, invEx, $"{cultureName} {c.Prop} invalid threw: {string.Join("; ", samples)}");
                Assert.AreEqual(c.ExpectedValid, prop.GetValue(model));
                Assert.IsNull(nprop.GetValue(model));
                Assert.AreEqual(DataValidationErrorKind.SourceWrite, box.ValidationErrors.Single().Kind);
                Assert.AreEqual(DataValidationErrorKind.SourceWrite, nbox.ValidationErrors.Single().Kind);
                if (c.Prop == "CharVal")
                    Assert.AreEqual("Enter a single character.", box.ValidationErrors[0].Message);

                // 5. Out-of-range overflow -> 0 FirstChanceException, SourceWrite error, source unchanged
                if (c.OverflowText is not null)
                {
                    samples.Clear();
                    var ovfEx = CountFirstChance(() =>
                    {
                        box.Text = c.OverflowText;
                        nbox.Text = c.OverflowText;
                    }, samples);
                    Assert.AreEqual(0, ovfEx, $"{cultureName} {c.Prop} overflow threw: {string.Join("; ", samples)}");
                    Assert.AreEqual(c.ExpectedValid, prop.GetValue(model));
                    Assert.IsNull(nprop.GetValue(model));
                    Assert.AreEqual(DataValidationErrorKind.SourceWrite, box.ValidationErrors.Single().Kind);
                    Assert.AreEqual(DataValidationErrorKind.SourceWrite, nbox.ValidationErrors.Single().Kind);
                }

                // 6. Recovery back to valid value clears validation errors with 0 exceptions
                samples.Clear();
                var recEx = CountFirstChance(() =>
                {
                    box.Text = c.ValidText;
                    nbox.Text = c.ValidText;
                }, samples);
                Assert.AreEqual(0, recEx, $"{cultureName} {c.Prop} recovery threw: {string.Join("; ", samples)}");
                Assert.IsFalse(box.HasValidationErrors);
                Assert.IsFalse(nbox.HasValidationErrors);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
            CultureInfo.CurrentUICulture = savedUi;
        }
    }

    [TestMethod]
    public void TemplateTwoWayImplicitNumericWritebackProducesZeroFirstChanceExceptions()
    {
        const string source = """
            #nullable enable
            using MicroSugar.Mxui;
            using MicroSugar.Mxui.Data;
            using MicroSugar.Mxui.DrawControls;
            namespace Example;
            public sealed class NumericOwner : DrawingTemplatedControl
            {
                public static readonly BindableProperty<NumericOwner, int> CountProperty =
                    BindableProperty<NumericOwner, int>.Create(nameof(Count), 72);
                public int Count { get => GetValue(CountProperty); set => SetValue(CountProperty, value); }
            }
            """;

        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                             xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="e:NumericOwner">
              <d:DrawingTextBox x:Name="Editor" Text="{TemplateBinding Count, Mode=TwoWay}" />
            </ControlTemplate>
            """;

        var (assembly, _) = CompileAndLoad(source, xaml);
        var ownerType = assembly.GetType("Example.NumericOwner")!;
        var createTemplate = assembly.GetTypes()
            .Select(t => t.GetMethod("Create", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes))
            .First(m => m is not null)!;

        using var scene = new DrawingScene();
        var owner = (DrawingTemplatedControl)Activator.CreateInstance(ownerType)!;
        owner.Template = (DrawingControlTemplate)createTemplate.Invoke(null, null)!;
        scene.Content = owner;
        scene.OnLoaded();

        var editor = (DrawingTextBox)owner.TemplateRoot!;
        Assert.AreEqual("72", editor.Text);

        var samples = new List<string>();
        var exCount = CountFirstChance(() =>
        {
            editor.Text = "";
            editor.Text = "abc";
            editor.Text = "99999999999999999999";
        }, samples);
        Assert.AreEqual(0, exCount, $"Template writeback threw: {string.Join("; ", samples)}");
        Assert.AreEqual(72, (int)ownerType.GetProperty("Count")!.GetValue(owner)!);
        Assert.IsTrue(editor.HasValidationErrors);
        Assert.AreEqual(DataValidationErrorKind.SourceWrite, editor.ValidationErrors[0].Kind);

        var okEx = CountFirstChance(() => editor.Text = "88", samples);
        Assert.AreEqual(0, okEx);
        Assert.AreEqual(88, (int)ownerType.GetProperty("Count")!.GetValue(owner)!);
        Assert.IsFalse(editor.HasValidationErrors);
    }

    [TestMethod]
    public void CustomConverterAndCustomConvertBackKeepExistingExceptionToValidationErrorBehavior()
    {
        const string source = """
            #nullable enable
            using System;
            using System.Globalization;
            using MicroSugar.Mxui.Data;
            namespace Example;
            public sealed class CustomModel
            {
                public int Value { get; set; } = 10;
            }
            public sealed class ThrowingConverter : IValueConverter
            {
                public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
                    => value?.ToString() ?? "";
                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
                    => value is string s && int.TryParse(s, out var n) ? n : throw new FormatException("custom error");
            }
            """;

        const string xaml = """
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:CustomModel">
              <DrawingStack.Resources>
                <e:ThrowingConverter x:Key="conv" />
              </DrawingStack.Resources>
              <DrawingTextBox x:Name="Box" Text="{Binding Value, Mode=TwoWay, Converter={StaticResource conv}}" />
            </DrawingStack>
            """;

        var (assembly, _) = CompileAndLoad(source, xaml);
        var modelType = assembly.GetType("Example.CustomModel")!;
        var create = assembly.GetTypes()
            .Select(t => t.GetMethod("Create", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes))
            .First(m => m is not null)!;

        var model = Activator.CreateInstance(modelType)!;
        using var scene = new DrawingScene();
        var root = (DrawingStack)create.Invoke(null, null)!;
        root.DataContext = model;
        scene.Content = root;
        scene.OnLoaded();

        var box = root.Children.OfType<DrawingTextBox>().Single();
        Assert.AreEqual("10", box.Text);

        // User's own throwing converter still produces SourceWrite validation error with its message
        box.Text = "bad";
        Assert.AreEqual(10, (int)modelType.GetProperty("Value")!.GetValue(model)!);
        Assert.AreEqual(DataValidationErrorKind.SourceWrite, box.ValidationErrors.Single().Kind);
        Assert.AreEqual("custom error", box.ValidationErrors[0].Message);

        box.Text = "25";
        Assert.AreEqual(25, (int)modelType.GetProperty("Value")!.GetValue(model)!);
        Assert.IsFalse(box.HasValidationErrors);
    }
}
