using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleOverlayTree
{
    private readonly RenderSampleTreeNode _rootNode = new("静态 TreeDataTemplate 数据树");
    private readonly ObservableCollection<RenderSampleTreeNode> _roots = new();
    private readonly DrawingAdorner _adorner;
    private readonly DrawingBorder _decoration;
    private int _nextNode;
    public RenderSampleOverlayTree(int section = 0)
    {
        InitializeModule();
        if (section == 3) { ToolTipExamples.Children.Clear(); ToolTipExamples.Children.Add(new RenderSampleToolTips()); }
        var sections = new[] { DecoratorExamples, AdornerExamples, FlyoutExamples, ToolTipExamples, TreeExamples };
        for (var index = 0; index < sections.Length; index++)
        {
            sections[index].IsVisible = index == section;
            if (index != section) OverlayLayout.Children.Remove(sections[index]);
        }
        _decoration = new DrawingBorder { BorderBrush = new SolidColorBrush(Color.FromArgb(255, 22, 119, 255)), BorderThickness = 2, CornerRadius = new CornerRadius(6), IsHitTestVisible = false };
        _adorner = new DrawingAdorner(AdornedButton) { Child = _decoration };
        if (section == 1) AdornerScope.AdornerLayer.Add(_adorner);
        ToggleAdorner.Click += (_, _) =>
        {
            if (!AdornerScope.AdornerLayer.Remove(_adorner)) AdornerScope.AdornerLayer.Add(_adorner);
            OverlayStatus.Text = "装饰不参与被装饰内容的测量。";
        };
        TransformAdorned.Click += (_, _) => AdornedButton.RenderTransform = AdornedButton.RenderTransform.IsIdentity
            ? DrawingTransform.Rotation(0.05) : DrawingTransform.Identity;
        AdornedButton.Click += (_, _) => OverlayStatus.Text = "装饰层没有拦截按钮点击。";
        DrawingFlyout.SetAttachedFlyout(AttachedFlyoutButton, new DrawingFlyout
        {
            Content = new DrawingTextBox { AutomationName = "附加 Flyout 输入", Width = 220, Height = 36 },
            Placement = PopupPlacement.Bottom
        });
        AttachedFlyoutButton.Command = new Command(() => DrawingFlyout.ShowAttachedFlyout(AttachedFlyoutButton));
        CloseFlyout.Click += (_, _) => ExampleFlyout.Hide();
        MoveFlyout.Click += (_, _) => ExampleFlyout.Placement = (PopupPlacement)(((int)ExampleFlyout.Placement + 1) % 4);
        ExampleFlyout.Opened += (_, _) => OverlayStatus.Text = "Flyout opened";
        ExampleFlyout.Closed += (_, _) => OverlayStatus.Text = "Flyout closed";
        ExplicitTree.SelectionChanged += (_, _) => OverlayStatus.Text = "Explicit: " + (ExplicitTree.SelectedItem as DrawingTreeViewItem)?.Header;
        DataTree.SelectionChanged += (_, _) => OverlayStatus.Text = "Data: " + (DataTree.SelectedItem as RenderSampleTreeNode)?.Label;
        if (section == 4)
        {
            var branch = new RenderSampleTreeNode("可展开分支");
            for (var i = 0; i < 1000; i++) branch.Children.Add(new("虚拟化子节点 " + i));
            _rootNode.Children.Add(branch); _rootNode.Children.Add(new("叶子节点")); _roots.Add(_rootNode);
            DataTree.ItemsSource = _roots; DataTree.SetIsExpanded(_rootNode, true);
        }
        AddTreeNode.Click += (_, _) => _rootNode.Children.Add(new("动态节点 " + ++_nextNode));
        RemoveTreeNode.Click += (_, _) => { if (_rootNode.Children.Count > 0) _rootNode.Children.RemoveAt(_rootNode.Children.Count - 1); };
    }
}

public sealed class RenderSampleTreeNode(string label) : INotifyPropertyChanged
{
    private string _label = label;
    public string Label { get => _label; set { if (_label == value) return; _label = value; PropertyChanged?.Invoke(this, new(nameof(Label))); } }
    public ObservableCollection<RenderSampleTreeNode> Children { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;
    public override string ToString() => Label;
}
