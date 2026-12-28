using System.Diagnostics;
using System.Windows.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class DrawingContextMenuBindingContractTests
{
    private sealed class ActionCommand(string permitted) : ICommand
    {
        public List<object?> Calls { get; } = [];
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => Equals(parameter, permitted);
        public void Execute(object? parameter) => Calls.Add(parameter);
    }

    private sealed class OutsideStack : DrawingStack { }

    private sealed record ItemModel(string Parameter)
    {
        public ActionCommand CopyCommand { get; } = new(Parameter);
    }

    private static readonly DrawingSourceReference MenuAncestor =
        DrawingSourceReference.Ancestor<DrawingContextMenu>(1, DrawingAncestorTree.Visual);
    private static readonly DrawingBindingPathSegment Placement =
        new(typeof(DrawingContextMenu), static source => ((DrawingContextMenu)source).PlacementTarget, nameof(DrawingContextMenu.PlacementTarget));
    private static readonly DrawingBindingPathSegment TargetContext =
        new(typeof(DrawingElement), static source => ((DrawingElement)source).DataContext, nameof(DrawingElement.DataContext));
    private static readonly DrawingBindingPathSegment TargetTag =
        new(typeof(DrawingControl), static source => ((DrawingControl)source).Tag, nameof(DrawingControl.Tag));
    private static readonly DrawingBindingPathSegment Command =
        new(typeof(ItemModel), static source => ((ItemModel)source).CopyCommand, nameof(ItemModel.CopyCommand));
    private static readonly DrawingBindingPathSegment Parameter =
        new(typeof(ItemModel), static source => ((ItemModel)source).Parameter, nameof(ItemModel.Parameter));

    [TestMethod]
    public void AncestorCommandAndParameterFollowReusedMenuBeforeOpeningAndInSubmenu()
    {
        using var scene = new DrawingScene(null);
        using var styles = AntDesignStyles.Attach(scene);
        using var first = new DrawingButton { DataContext = new ItemModel("Prime"), Tag = new ItemModel("tag1") };
        using var second = new DrawingButton { DataContext = new ItemModel("Baseline"), Tag = new ItemModel("tag2") };
        using var menu = new DrawingContextMenu();
        using var nested = new DrawingMenuItem { Header = "Actions" };
        using var item = new DrawingMenuItem { Header = "Copy" };
        using var tagItem = new DrawingMenuItem { Header = "Tag action" };
        item.SetBinding(DrawingButton.CommandProperty, new DrawingSourceBinding(MenuAncestor, null, Placement, TargetContext, Command));
        item.SetBinding(DrawingButton.CommandParameterProperty, new DrawingSourceBinding(MenuAncestor, null, Placement, TargetContext, Parameter));
        tagItem.SetBinding(DrawingButton.CommandProperty, new DrawingSourceBinding(MenuAncestor, null, Placement, TargetTag, Command));
        tagItem.SetBinding(DrawingButton.CommandParameterProperty, new DrawingSourceBinding(MenuAncestor, null, Placement, TargetTag, Parameter));
        nested.Items.Add(item);
        menu.Items.Add(nested);
        menu.Items.Add(tagItem);
        first.ContextMenu = menu;

        var prior = (ItemModel)first.DataContext!;
        Assert.AreSame(first, menu.PlacementTarget);
        Assert.AreSame(prior.CopyCommand, item.Command);
        Assert.AreEqual("Prime", item.CommandParameter);
        Assert.IsTrue(item.IsEnabledEffective);
        var tag = (ItemModel)first.Tag!;
        Assert.AreSame(tag.CopyCommand, tagItem.Command);
        Assert.AreEqual("tag1", tagItem.CommandParameter);
        Assert.IsTrue(tagItem.IsEnabledEffective);

        Mount(scene, first, second);
        Assert.IsTrue(menu.Open(first));
        nested.OpenSubMenu();
        Assert.IsTrue(nested.IsSubMenuOpen);
        item.OnClick();
        CollectionAssert.AreEqual(new object[] { "Prime" }, prior.CopyCommand.Calls);

        first.ContextMenu = null;
        Assert.IsNull(menu.PlacementTarget);
        second.ContextMenu = menu;
        var next = (ItemModel)second.DataContext!;
        Assert.AreSame(next.CopyCommand, item.Command);
        Assert.AreEqual("Baseline", item.CommandParameter);
        Assert.AreSame(((ItemModel)second.Tag!).CopyCommand, tagItem.Command);
        Assert.IsFalse(menu.IsOpen);
        Assert.IsTrue(menu.Open(second));
        nested.OpenSubMenu();
        item.OnClick();
        CollectionAssert.AreEqual(new object[] { "Baseline" }, next.CopyCommand.Calls);
        Assert.HasCount(1, prior.CopyCommand.Calls);
    }

    [TestMethod]
    public void SelfPlacementTagIsInheritedAndUpdatedBeforeOpening()
    {
        using var scene = new DrawingScene(null);
        using var styles = AntDesignStyles.Attach(scene);
        using var button = new DrawingButton { Tag = new ItemModel("Original") };
        using var menu = new DrawingContextMenu();
        using var item = new DrawingMenuItem { Header = "Delete", CommandParameter = "Replacement" };
        menu.SetBinding(DrawingElement.DataContextProperty, new DrawingSourceBinding(DrawingSourceReference.Self, null, Placement, TargetTag));
        item.SetBinding(DrawingButton.CommandProperty, new DrawingDataContextBinding(Command));
        menu.Items.Add(item);
        button.ContextMenu = menu;
        Assert.AreSame(button.Tag, item.DataContext);
        Assert.AreSame(((ItemModel)button.Tag!).CopyCommand, item.Command);
        Assert.IsFalse(item.IsEnabledEffective);

        var next = new ItemModel("Replacement");
        button.Tag = next;
        Assert.AreSame(next.CopyCommand, item.Command);
        Assert.IsTrue(item.IsEnabledEffective);
        menu.Opening += (_, _) => Assert.AreSame(next.CopyCommand, item.Command);
        Mount(scene, button);
        Assert.IsTrue(menu.Open(button));
        item.OnClick();
        CollectionAssert.AreEqual(new object[] { "Replacement" }, next.CopyCommand.Calls);
    }

    [TestMethod]
    public void VisualAncestorDoesNotCrossPopupAndReportsOnlyOnce()
    {
        using var scene = new DrawingScene(null);
        using var styles = AntDesignStyles.Attach(scene);
        using var outside = new OutsideStack();
        using var button = new DrawingButton();
        using var menu = new DrawingContextMenu { PresentationMode = DrawingPopupPresentationMode.Scene };
        using var item = new DrawingMenuItem();
        using var output = new StringWriter();
        using var listener = new TextWriterTraceListener(output);
        var external = DrawingSourceReference.Ancestor<OutsideStack>(1, DrawingAncestorTree.Visual);
        item.SetBinding(DrawingButton.CommandParameterProperty, new DrawingSourceBinding(external, static ancestor => ancestor));
        menu.Items.Add(item);
        button.ContextMenu = menu;
        // A logical ancestor across the popup remains available through explicit Tree=Logical.
        outside.Children.Add(button);
        scene.Children.Add(outside);
        scene.Arrange(new Rect(0, 0, 420, 300));
        button.Arrange(new Rect(10, 10, 100, 40));
        scene.OnLoaded();
        Trace.Listeners.Add(listener);
        try
        {
            Assert.IsTrue(menu.Open(button));
            item.OnAncestryChanged();
            item.OnAncestryChanged();
            Assert.IsNull(item.CommandParameter);
            Assert.AreSame(outside, DrawingTree.ResolveSource(item, DrawingSourceReference.Ancestor<OutsideStack>()));
            var warnings = output.ToString().Split('\n').Where(line => line.Contains("FindAncestor", StringComparison.Ordinal)).ToArray();
            Assert.HasCount(1, warnings);
            StringAssert.Contains(warnings[0], nameof(OutsideStack));
        }
        finally { Trace.Listeners.Remove(listener); }
    }

    [TestMethod]
    public void MxamlCompilesBothPlacementTargetCommandPatterns()
    {
        var compiled = CssPaintAndIndexedBindingContractTests.Compile(
            """
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:vm="using:Demo" x:DataType="vm:Step">
              <DrawingButton>
                <DrawingButton.ContextMenu>
                  <DrawingContextMenu>
                    <DrawingMenuItem Header="Actions">
                      <DrawingMenuItem Header="Copy"
                          Command="{Binding PlacementTarget.DataContext.Action, RelativeSource={RelativeSource AncestorType={x:Type DrawingContextMenu}}}"
                          CommandParameter="{Binding PlacementTarget.DataContext.Name, RelativeSource={RelativeSource FindAncestor, AncestorType=DrawingContextMenu}}" />
                    </DrawingMenuItem>
                    <DrawingMenuItem Header="Tagged"
                        Command="{Binding PlacementTarget.Tag.Action, RelativeSource={RelativeSource AncestorType=DrawingContextMenu}}" />
                  </DrawingContextMenu>
                </DrawingButton.ContextMenu>
              </DrawingButton>
              <DrawingButton>
                <DrawingButton.ContextMenu>
                  <DrawingContextMenu DataContext="{Binding PlacementTarget.Tag, RelativeSource={RelativeSource Self}}">
                    <DrawingMenuItem Header="Delete" Command="{Binding Action}" CommandParameter="{Binding Name}" />
                  </DrawingContextMenu>
                </DrawingButton.ContextMenu>
              </DrawingButton>
            </DrawingStack>
            """,
            """
            namespace Demo;
            public sealed class Step
            {
                public System.Windows.Input.ICommand? Action { get; set; }
                public string Name { get; set; } = "";
            }
            """);
        Assert.IsNotNull(compiled);
    }

    private static void Mount(DrawingScene scene, params DrawingButton[] buttons)
    {
        foreach (var button in buttons) scene.Children.Add(button);
        scene.Arrange(new Rect(0, 0, 420, 300));
        for (var index = 0; index < buttons.Length; index++)
            buttons[index].Arrange(new Rect(10 + index * 120, 10, 100, 40));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
    }
}
