using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class InputBindingSourceContractTests
{
    private sealed class CompilerHarness : IDisposable
    {
        private static readonly string[] DiscoveryReferences = BuildReferences();
        private static string[] BuildReferences()
        {
            var framework = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
            return ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => path != typeof(InputBindingSourceContractTests).Assembly.Location &&
                    (path.StartsWith(framework, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path).StartsWith("Mxui.", StringComparison.OrdinalIgnoreCase)))
                .Append(typeof(DrawingPanel).Assembly.Location).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private readonly string _root = Path.Combine(Path.GetTempPath(), "mxui-input-binding-" + Guid.NewGuid().ToString("N"));
        private readonly string _code;
        internal string Context { get; }

        internal CompilerHarness(string code)
        {
            _code = code;
            Directory.CreateDirectory(_root);
            var sourcePath = Path.Combine(_root, "Model.cs");
            Context = Path.Combine(_root, "types.txt");
            File.WriteAllText(sourcePath, _code);
            File.WriteAllLines(Context, DiscoveryReferences.Select(path => "R|" + path).Append("S|" + sourcePath));
        }

        internal void CompileAndRun(string generated, string check)
        {
            var compilation = CSharpCompilation.Create("InputBindingSourceTest_" + Guid.NewGuid().ToString("N"),
                [CSharpSyntaxTree.ParseText(_code), CSharpSyntaxTree.ParseText(generated), CSharpSyntaxTree.ParseText(check)],
                DiscoveryReferences.Select(path => MetadataReference.CreateFromFile(path)),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.AreEqual(0, errors.Length, string.Join("\n", errors.Select(d => d.ToString())) + "\n--- GENERATED ---\n" + generated);
            var nullWarnings = compilation.GetDiagnostics().Where(d => d.Id is "CS8600" or "CS8604" or "CS8669").ToArray();
            Assert.AreEqual(0, nullWarnings.Length, string.Join("\n", nullWarnings.Select(d => d.ToString())));
            using var buffer = new MemoryStream();
            var emit = compilation.Emit(buffer);
            Assert.IsTrue(emit.Success, string.Join("\n", emit.Diagnostics));
            var asm = Assembly.Load(buffer.ToArray());
            try
            {
                asm.GetType("Example.Check")!.GetMethod("Run")!.Invoke(null, null);
            }
            catch (TargetInvocationException tie) when (tie.InnerException is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
            }
        }

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }
    }

    [TestMethod]
    public void PlainDataContextInputBindingsKeepExactGeneratedCode()
    {
        const string model = """
            using System.Windows.Input;
            using MicroSugar.Mxui.DrawControls;
            namespace Example;
            public partial class Generated : DrawingUserControl { public Generated() => InitializeModule(); }
            public sealed class PlainVm
            {
                public ICommand? Run { get; set; }
                public object? Param { get; set; }
                public bool Enabled { get; set; } = true;
            }
            """;
        using var harness = new CompilerHarness(model);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingUserControl xmlns="http://www.microsugar.com/mxui"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:e="using:Example" x:Class="Example.Generated" x:DataType="e:PlainVm">
              <DrawingPanel>
                <DrawingPanel.InputBindings>
                  <KeyBinding Gesture="Ctrl+K" Command="{Binding Run}" CommandParameter="{Binding Param}" IsEnabled="{Binding Enabled}" />
                  <PointerBinding Gesture="LeftClick" Command="{Binding Run}" CommandParameter="{Binding Param}" IsEnabled="{Binding Enabled}" />
                </DrawingPanel.InputBindings>
              </DrawingPanel>
            </DrawingUserControl>
            """, discoveryContext: harness.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, ".BindInputBinding(");
        Assert.IsFalse(result.Generated.Contains("BindableValueSubscription.ApplyLocal", StringComparison.Ordinal),
            "Plain DataContext InputBindings must keep emitting BindInputBinding without switching to ApplyLocal.");
        Assert.IsFalse(result.Generated.Contains("DrawingStyleBinding.", StringComparison.Ordinal),
            "Plain DataContext InputBindings must keep emitting BindInputBinding without DrawingStyleBinding.");
    }

    [TestMethod]
    public void KeyAndPointerBindingsSupportRelativeSourceElementNameAndSource()
    {
        const string model = """
            using System;
            using System.Collections.Generic;
            using System.ComponentModel;
            using System.Windows.Input;
            using MicroSugar.Mxui;
            using MicroSugar.Mxui.DrawControls;
            namespace Example;
            public partial class Generated : DrawingUserControl { public Generated() => InitializeModule(); }
            public sealed class ActionVm : INotifyPropertyChanged
            {
                private ICommand? _cmd;
                private object? _param;
                private bool _enabled = true;
                public event PropertyChangedEventHandler? PropertyChanged;
                public ICommand? Cmd { get => _cmd; set { _cmd = value; PropertyChanged?.Invoke(this, new(nameof(Cmd))); } }
                public object? Param { get => _param; set { _param = value; PropertyChanged?.Invoke(this, new(nameof(Param))); } }
                public bool Enabled { get => _enabled; set { _enabled = value; PropertyChanged?.Invoke(this, new(nameof(Enabled))); } }
            }
            public sealed class ParamCommand(Action<object?> execute) : ICommand
            {
                public event EventHandler? CanExecuteChanged { add { } remove { } }
                public bool CanExecute(object? parameter) => true;
                public void Execute(object? parameter) => execute(parameter);
            }
            public static class StaticHub
            {
                public static ActionVm Instance { get; } = new();
            }
            """;
        using var harness = new CompilerHarness(model);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingUserControl xmlns="http://www.microsugar.com/mxui"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:e="using:Example" x:Class="Example.Generated" x:DataType="e:ActionVm">
              <DrawingStack x:Name="Host" Tag="host-tag">
                <DrawingBorder x:Name="ElementNamed" Tag="named-tag" />
                <DrawingBorder x:Name="Target" Tag="self-tag" Focusable="True">
                  <DrawingBorder.InputBindings>
                    <KeyBinding Gesture="Ctrl+1"
                        Command="{Binding DataContext.Cmd, RelativeSource={RelativeSource AncestorType=e:Generated}}"
                        CommandParameter="{Binding Tag, RelativeSource={RelativeSource Self}}"
                        IsEnabled="{Binding DataContext.Enabled, RelativeSource={RelativeSource AncestorType=e:Generated}}" />
                    <PointerBinding Gesture="LeftClick"
                        Command="{Binding DataContext.Cmd, ElementName=Host}"
                        CommandParameter="{Binding Tag, ElementName=ElementNamed}"
                        IsEnabled="{Binding DataContext.Enabled, ElementName=Host}" />
                    <KeyBinding Gesture="Ctrl+2"
                        Command="{Binding Cmd, Source={x:Static e:StaticHub.Instance}}"
                        CommandParameter="{Binding Param, Source={x:Static e:StaticHub.Instance}}"
                        IsEnabled="{Binding Enabled, Source={x:Static e:StaticHub.Instance}}" />
                  </DrawingBorder.InputBindings>
                </DrawingBorder>
              </DrawingStack>
            </DrawingUserControl>
            """, discoveryContext: harness.Context);
        Assert.AreEqual(0, result.Code, result.Errors);

        const string check = """
            using System;
            using System.Collections.Generic;
            using MicroSugar.Mxui;
            using MicroSugar.Mxui.DrawControls;
            using MicroSugar.Mxui.Input;
            namespace Example;
            public static class Check
            {
                public static void Run()
                {
                    var calls = new List<string>();
                    var pageVm = new ActionVm { Cmd = new ParamCommand(p => calls.Add("page:" + p)), Enabled = true };
                    StaticHub.Instance.Cmd = new ParamCommand(p => calls.Add("static:" + p));
                    StaticHub.Instance.Param = "static-p";
                    StaticHub.Instance.Enabled = true;

                    using var scene = new DrawingScene(null);
                    using var page = new Generated { DataContext = pageVm };

                    scene.Children.Add(page);
                    scene.Arrange(new Rect(0, 0, 300, 200));
                    page.Arrange(new Rect(0, 0, 300, 200));
                    scene.OnLoaded();
                    var target = (DrawingBorder)page.FindName("Target")!;
                    target.Arrange(new Rect(0, 0, 200, 100));

                    // 1. RelativeSource AncestorType + Self on KeyBinding
                    var k1 = new KeyEventArgs(Key.D1, ModifierKeys.Ctrl);
                    if (!target.TryInvokeInputBinding(k1)) throw new Exception("Ctrl+1 should invoke");
                    if (calls[^1] != "page:self-tag") throw new Exception("Unexpected Ctrl+1: " + calls[^1]);

                    // Toggle IsEnabled via AncestorType
                    pageVm.Enabled = false;
                    var k1Off = new KeyEventArgs(Key.D1, ModifierKeys.Ctrl);
                    if (target.TryInvokeInputBinding(k1Off)) throw new Exception("Ctrl+1 must not invoke when disabled");
                    pageVm.Enabled = true;

                    // 2. ElementName on PointerBinding
                    var pBinding = (PointerBinding)target.InputBindings[1];
                    if (pBinding.Command != pageVm.Cmd || (string?)pBinding.CommandParameter != "named-tag" || !pBinding.IsEnabled)
                        throw new Exception("PointerBinding ElementName values did not resolve");
                    pBinding.Command!.Execute(pBinding.CommandParameter);
                    if (calls[^1] != "page:named-tag") throw new Exception("Unexpected ElementName click: " + calls[^1]);

                    // 3. Source={x:Static ...} on KeyBinding
                    var k2 = new KeyEventArgs(Key.D2, ModifierKeys.Ctrl);
                    if (!target.TryInvokeInputBinding(k2)) throw new Exception("Ctrl+2 should invoke");
                    if (calls[^1] != "static:static-p") throw new Exception("Unexpected Ctrl+2: " + calls[^1]);
                    StaticHub.Instance.Enabled = false;
                    if (target.TryInvokeInputBinding(new KeyEventArgs(Key.D2, ModifierKeys.Ctrl)))
                        throw new Exception("Ctrl+2 must respect static IsEnabled=false");
                }
            }
            """;
        harness.CompileAndRun(result.Generated, check);

        // TwoWay must still be rejected on InputBindings
        var bad = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingUserControl xmlns="http://www.microsugar.com/mxui"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:e="using:Example" x:Class="Example.BadPage" x:DataType="e:ActionVm">
              <DrawingBorder>
                <DrawingBorder.InputBindings>
                  <KeyBinding Gesture="Ctrl+1" Command="{Binding DataContext.Cmd, RelativeSource={RelativeSource AncestorType=e:BadPage}, Mode=TwoWay}" />
                </DrawingBorder.InputBindings>
              </DrawingBorder>
            </DrawingUserControl>
            """, discoveryContext: harness.Context);
        Assert.AreNotEqual(0, bad.Code, "TwoWay InputBinding must be rejected.");
    }

    [TestMethod]
    public void DataTemplateAncestorTypeInputBindingsInvokePageCommandAndDoNotLeakAfterRemoval()
    {
        const string model = """
            using System;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;
            using System.ComponentModel;
            using System.Windows.Input;
            using MicroSugar.Mxui;
            using MicroSugar.Mxui.DrawControls;
            namespace Example;
            public partial class Generated : DrawingUserControl { public Generated() => InitializeModule(); }
            public sealed class RowVm
            {
                public string Name { get; set; } = "";
            }
            public sealed class ParamCommand(Action<object?> execute) : ICommand
            {
                public event EventHandler? CanExecuteChanged { add { } remove { } }
                public bool CanExecute(object? parameter) => true;
                public void Execute(object? parameter) => execute(parameter);
            }
            public sealed class PageVm : INotifyPropertyChanged
            {
                private bool _canOpen = true;
                public event PropertyChangedEventHandler? PropertyChanged;
                public ObservableCollection<RowVm> Items { get; } = new();
                public List<string> Opened { get; } = new();
                public ICommand OpenCommand { get; }
                public bool CanOpen { get => _canOpen; set { _canOpen = value; PropertyChanged?.Invoke(this, new(nameof(CanOpen))); } }
                public PageVm() => OpenCommand = new ParamCommand(p => Opened.Add(((RowVm)p!).Name));
            }
            """;
        using var harness = new CompilerHarness(model);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingUserControl xmlns="http://www.microsugar.com/mxui"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:e="using:Example" x:Class="Example.Generated" x:DataType="e:PageVm">
              <DrawingItemsControl x:Name="List" ItemsSource="{Binding Items}">
                <DrawingItemsControl.ItemTemplate>
                  <DataTemplate x:DataType="e:RowVm">
                    <DrawingBorder Focusable="True">
                      <DrawingBorder.InputBindings>
                        <KeyBinding Gesture="Enter"
                            Command="{Binding DataContext.OpenCommand, RelativeSource={RelativeSource AncestorType=e:Generated}}"
                            CommandParameter="{Binding RelativeSource={RelativeSource Self}, Path=DataContext}"
                            IsEnabled="{Binding DataContext.CanOpen, RelativeSource={RelativeSource AncestorType=e:Generated}}" />
                        <PointerBinding Gesture="LeftClick"
                            Command="{Binding DataContext.OpenCommand, RelativeSource={RelativeSource AncestorType=e:Generated}}"
                            CommandParameter="{Binding .}"
                            IsEnabled="{Binding DataContext.CanOpen, RelativeSource={RelativeSource AncestorType=e:Generated}}" />
                      </DrawingBorder.InputBindings>
                      <DrawingTextBlock Text="{Binding Name}" />
                    </DrawingBorder>
                  </DataTemplate>
                </DrawingItemsControl.ItemTemplate>
              </DrawingItemsControl>
            </DrawingUserControl>
            """, discoveryContext: harness.Context);
        Assert.AreEqual(0, result.Code, result.Errors);

        const string check = """
            using System;
            using System.Linq;
            using System.Runtime.CompilerServices;
            using MicroSugar.Mxui;
            using MicroSugar.Mxui.DrawControls;
            using MicroSugar.Mxui.Input;
            namespace Example;
            public static class Check
            {
                [MethodImpl(MethodImplOptions.NoInlining)]
                private static (WeakReference Element, WeakReference Key, WeakReference Pointer) ExerciseAndRemove(
                    DrawingScene scene, Generated page, DrawingItemsControl list, PageVm vm)
                {
                    var row = new RowVm { Name = "alpha" };
                    vm.Items.Add(row);
                    scene.Arrange(new Rect(0, 0, 300, 200));
                    page.Arrange(new Rect(0, 0, 300, 200));

                    var border = FindFirstBorder(list) ?? throw new Exception("Expected templated DrawingBorder");
                    var key = border.InputBindings.OfType<KeyBinding>().Single();
                    var pointer = border.InputBindings.OfType<PointerBinding>().Single();

                    // Enter key invokes page command with RowVm parameter
                    if (!border.TryInvokeInputBinding(new KeyEventArgs(Key.Enter)))
                        throw new Exception("Enter KeyBinding in DataTemplate should invoke page command");
                    if (vm.Opened.Count != 1 || vm.Opened[0] != "alpha")
                        throw new Exception("Expected alpha from Enter KeyBinding");

                    // PointerBinding also resolved page command + item parameter
                    if (pointer.Command != vm.OpenCommand || !ReferenceEquals(pointer.CommandParameter, row) || !pointer.IsEnabled)
                        throw new Exception("PointerBinding in DataTemplate did not resolve");
                    pointer.Command!.Execute(pointer.CommandParameter);
                    if (vm.Opened.Count != 2 || vm.Opened[1] != "alpha")
                        throw new Exception("Expected alpha from PointerBinding");

                    // Toggling CanOpen disables KeyBinding and PointerBinding
                    vm.CanOpen = false;
                    if (border.TryInvokeInputBinding(new KeyEventArgs(Key.Enter)) || pointer.IsEnabled)
                        throw new Exception("Bindings must disable when CanOpen=false");
                    vm.CanOpen = true;
                    if (!border.TryInvokeInputBinding(new KeyEventArgs(Key.Enter)))
                        throw new Exception("Bindings must re-enable when CanOpen=true");

                    var refs = (new WeakReference(border), new WeakReference(key), new WeakReference(pointer));
                    // Remove item from ItemsSource (detaches templated element without explicit Dispose)
                    vm.Items.Clear();
                    scene.Arrange(new Rect(0, 0, 300, 200));
                    page.Arrange(new Rect(0, 0, 300, 200));
                    return refs;
                }

                private static DrawingBorder? FindFirstBorder(object? root)
                {
                    if (root is DrawingBorder b) return b;
                    if (root is IDrawingContainer container)
                    {
                        foreach (var child in container.Children)
                            if (FindFirstBorder(child) is { } found) return found;
                    }
                    if (root is DrawingDecorator dec && FindFirstBorder(dec.Child) is { } decFound) return decFound;
                    if (root is DrawingTemplatedControl tc && FindFirstBorder(tc.TemplateRoot) is { } tcFound) return tcFound;
                    return null;
                }

                public static void Run()
                {
                    var vm = new PageVm();
                    using var scene = new DrawingScene(null);
                    using var page = new Generated { DataContext = vm };
                    scene.Children.Add(page);
                    scene.Arrange(new Rect(0, 0, 300, 200));
                    page.Arrange(new Rect(0, 0, 300, 200));
                    scene.OnLoaded();
                    var list = (DrawingItemsControl)page.FindName("List")!;
                    list.ContainerRecycleLimit = 0;

                    var (weakBorder, weakKey, weakPointer) = ExerciseAndRemove(scene, page, list, vm);

                    for (var i = 0; i < 6 && (weakBorder.IsAlive || weakKey.IsAlive || weakPointer.IsAlive); i++)
                    {
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        GC.Collect();
                    }

                    GC.KeepAlive(vm);
                    GC.KeepAlive(page);
                    GC.KeepAlive(scene);

                    if (weakBorder.IsAlive) throw new Exception("Removed templated element leaked via InputBinding!");
                    if (weakKey.IsAlive) throw new Exception("Removed KeyBinding leaked!");
                    if (weakPointer.IsAlive) throw new Exception("Removed PointerBinding leaked!");
                }
            }
            """;
        harness.CompileAndRun(result.Generated, check);
    }

    [TestMethod]
    public void ClearingOrRemovingSourceBoundInputBindingReleasesSubscription()
    {
        var pageVm = new TestVm { Command = new Command(() => { }) };
        using var parent = new DrawingPanel { DataContext = pageVm };
        using var child = new DrawingBorder();
        parent.Children.Add(child);
        var binding = new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+K") };
        child.InputBindings.Add(binding);

        var sourceFactory = DrawingStyleBinding.Source(
            DrawingSourceReference.Ancestor(typeof(DrawingPanel), 1, DrawingAncestorTree.Visual),
            null,
            new DrawingBindingPathSegment(typeof(DrawingPanel), static e => ((DrawingPanel)e).DataContext, nameof(DrawingElement.DataContext)),
            new DrawingBindingPathSegment(typeof(TestVm), static s => ((TestVm)s).Command, nameof(TestVm.Command)));

        BindableValueSubscription.ApplyLocal(binding, InputBinding.CommandProperty, sourceFactory);
        Assert.AreSame(pageVm.Command, binding.Command);

        var next = new Command(() => { });
        pageVm.Command = next;
        Assert.AreSame(next, binding.Command);

        child.InputBindings.Clear();
        var afterClear = new Command(() => { });
        pageVm.Command = afterClear;
        Assert.AreNotSame(afterClear, binding.Command);
        Assert.AreNotEqual(ValueSource.Binding, binding.GetValueSource(InputBinding.CommandProperty));
    }

    [TestMethod]
    public void RemovingUnboundInputBindingClearsDrawingOwner()
    {
        var cmd1 = new Command(() => { });
        var cmd2 = new Command(() => { });
        using var owner = new DrawingPanel();

        var removed = new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+K") };
        owner.InputBindings.Add(removed);
        owner.InputBindings.Remove(removed);
        BindableValueSubscription.ApplyLocal(removed, InputBinding.CommandProperty, new ConstantValueFactory(cmd1));
        Assert.AreSame(cmd1, removed.Command);

        var cleared = new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+L") };
        owner.InputBindings.Add(cleared);
        owner.InputBindings.Clear();
        BindableValueSubscription.ApplyLocal(cleared, InputBinding.CommandProperty, new ConstantValueFactory(cmd2));
        Assert.AreSame(cmd2, cleared.Command);
    }

    private sealed class ConstantValueFactory(object? value) : IBindableValueFactory
    {
        public object? Evaluate(BindableObject target, BindableProperty property) => value;
    }

    [TestMethod]
    public void StaticAndDynamicResourceSourcesWorkOnKeyAndPointerBindings()
    {
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>(StringComparer.Ordinal)
        {
            ["Cmd"] = new("global::MicroSugar.Mxui.ContractTests.InputBindingSourceContractTests.ResourceActionVm", "Cmd", DrawingCssValueKind.Command, IsNullable: true),
            ["Param"] = new("global::MicroSugar.Mxui.ContractTests.InputBindingSourceContractTests.ResourceActionVm", "Param", DrawingCssValueKind.Object, IsNullable: true),
            ["Enabled"] = new("global::MicroSugar.Mxui.ContractTests.InputBindingSourceContractTests.ResourceActionVm", "Enabled", DrawingCssValueKind.Boolean)
        };
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>(StringComparer.Ordinal)
        {
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, Array.Empty<string>())
        };
        var xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing">
              <DrawingPanel.InputBindings>
                <KeyBinding Gesture="Ctrl+R"
                    Command="{Binding Cmd, Source={StaticResource StaticVm}}"
                    CommandParameter="{Binding Param, Source={StaticResource StaticVm}}"
                    IsEnabled="{Binding Enabled, Source={StaticResource StaticVm}}" />
                <PointerBinding Gesture="LeftClick"
                    Command="{Binding Cmd, Source={DynamicResource DynVm}}"
                    CommandParameter="{Binding Param, Source={DynamicResource DynVm}}"
                    IsEnabled="{Binding Enabled, Source={DynamicResource DynVm}}" />
              </DrawingPanel.InputBindings>
            </DrawingPanel>
            """;
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Example", "ResourceBindings",
            objects, new Dictionary<string, DrawingCssPropertySymbol>(StringComparer.Ordinal),
            bindingSources: sources);
        StringAssert.Contains(generated, "DrawingStyleBinding.ResourceSource(");
        StringAssert.Contains(generated, "BindableValueSubscription.ApplyLocal(");

        // Runtime verification via DrawingStyleBinding.ResourceSource + BindableValueSubscription.ApplyLocal
        var calls = new List<string>();
        var staticVm = new ResourceActionVm { Cmd = new RelayParamCommand(p => calls.Add("static:" + p)), Param = "s1", Enabled = true };
        var dynVm1 = new ResourceActionVm { Cmd = new RelayParamCommand(p => calls.Add("dyn1:" + p)), Param = "d1", Enabled = true };
        var dynVm2 = new ResourceActionVm { Cmd = new RelayParamCommand(p => calls.Add("dyn2:" + p)), Param = "d2", Enabled = true };
        using var host = new DrawingPanel();
        host.Resources["StaticVm"] = staticVm;
        host.Resources["DynVm"] = dynVm1;
        var key = new KeyBinding { Gesture = KeyGesture.Parse("Ctrl+R") };
        var pointer = new PointerBinding { Gesture = PointerGesture.Parse("LeftClick") };
        host.InputBindings.Add(key);
        host.InputBindings.Add(pointer);

        BindableValueSubscription.ApplyLocal(key, InputBinding.CommandProperty, DrawingStyleBinding.ResourceSource(
            new DrawingBindingResourceSource("StaticVm", typeof(ResourceActionVm), false), null,
            new DrawingBindingPathSegment(typeof(ResourceActionVm), static s => ((ResourceActionVm)s).Cmd, nameof(ResourceActionVm.Cmd))));
        BindableValueSubscription.ApplyLocal(key, InputBinding.CommandParameterProperty, DrawingStyleBinding.ResourceSource(
            new DrawingBindingResourceSource("StaticVm", typeof(ResourceActionVm), false), null,
            new DrawingBindingPathSegment(typeof(ResourceActionVm), static s => ((ResourceActionVm)s).Param, nameof(ResourceActionVm.Param))));
        BindableValueSubscription.ApplyLocal(key, InputBinding.IsEnabledProperty, DrawingStyleBinding.ResourceSource(
            new DrawingBindingResourceSource("StaticVm", typeof(ResourceActionVm), false), null,
            new DrawingBindingPathSegment(typeof(ResourceActionVm), static s => ((ResourceActionVm)s).Enabled, nameof(ResourceActionVm.Enabled))));

        BindableValueSubscription.ApplyLocal(pointer, InputBinding.CommandProperty, DrawingStyleBinding.ResourceSource(
            new DrawingBindingResourceSource("DynVm", typeof(ResourceActionVm), true), null,
            new DrawingBindingPathSegment(typeof(ResourceActionVm), static s => ((ResourceActionVm)s).Cmd, nameof(ResourceActionVm.Cmd))));
        BindableValueSubscription.ApplyLocal(pointer, InputBinding.CommandParameterProperty, DrawingStyleBinding.ResourceSource(
            new DrawingBindingResourceSource("DynVm", typeof(ResourceActionVm), true), null,
            new DrawingBindingPathSegment(typeof(ResourceActionVm), static s => ((ResourceActionVm)s).Param, nameof(ResourceActionVm.Param))));
        BindableValueSubscription.ApplyLocal(pointer, InputBinding.IsEnabledProperty, DrawingStyleBinding.ResourceSource(
            new DrawingBindingResourceSource("DynVm", typeof(ResourceActionVm), true), null,
            new DrawingBindingPathSegment(typeof(ResourceActionVm), static s => ((ResourceActionVm)s).Enabled, nameof(ResourceActionVm.Enabled))));

        Assert.IsTrue(host.TryInvokeInputBinding(new KeyEventArgs(Key.R, ModifierKeys.Ctrl)));
        Assert.AreEqual("static:s1", calls[^1]);
        staticVm.Param = "s2";
        Assert.IsTrue(host.TryInvokeInputBinding(new KeyEventArgs(Key.R, ModifierKeys.Ctrl)));
        Assert.AreEqual("static:s2", calls[^1]);
        staticVm.Enabled = false;
        Assert.IsFalse(host.TryInvokeInputBinding(new KeyEventArgs(Key.R, ModifierKeys.Ctrl)));

        Assert.AreSame(dynVm1.Cmd, pointer.Command);
        Assert.AreEqual("d1", pointer.CommandParameter);
        host.Resources["DynVm"] = dynVm2;
        Assert.AreSame(dynVm2.Cmd, pointer.Command);
        Assert.AreEqual("d2", pointer.CommandParameter);
    }

    public sealed class ResourceActionVm : INotifyPropertyChanged
    {
        private ICommand? _cmd;
        private object? _param;
        private bool _enabled = true;
        public event PropertyChangedEventHandler? PropertyChanged;
        public ICommand? Cmd { get => _cmd; set { _cmd = value; PropertyChanged?.Invoke(this, new(nameof(Cmd))); } }
        public object? Param { get => _param; set { _param = value; PropertyChanged?.Invoke(this, new(nameof(Param))); } }
        public bool Enabled { get => _enabled; set { _enabled = value; PropertyChanged?.Invoke(this, new(nameof(Enabled))); } }
    }

    private sealed class RelayParamCommand(Action<object?> execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute(parameter);
    }

    private sealed class TestVm : INotifyPropertyChanged
    {
        private ICommand? _command;
        public event PropertyChangedEventHandler? PropertyChanged;
        public ICommand? Command { get => _command; set { _command = value; PropertyChanged?.Invoke(this, new(nameof(Command))); } }
    }
}
