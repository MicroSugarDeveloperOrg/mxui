using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleTreeSelection
{
    public RenderSampleTreeSelection()
    {
        InitializeModule();
        var groups = Enumerable.Range(1, 30).Select(index => new Node("Group " + index, true)).ToArray();
        var roots = new List<object> { new DrawingTreeViewItem { Header = "Disabled region", IsEnabled = false } };
        roots.AddRange(groups);
        var presetRegion = new DrawingTreeViewItem { Header = "Preset region" };
        var preset = new DrawingTreeViewItem { Header = "Preset leaf" };
        presetRegion.Items.Add(preset);
        roots.Add(presetRegion);
        static string Label(object? item) => item is Node node ? node.Label : ((DrawingTreeViewItem?)item)?.Header as string ?? "";
        IDrawingTreeDataTemplate Template() => new DrawingTreeDataTemplate(item => new DrawingTextBlock { Text = Label(item) },
            item => (item as Node)?.Children);
        void Configure(DrawingTreeSelect picker)
        {
            picker.ItemTemplate = Template(); picker.ItemsSource = roots; picker.DisplayMember = Label;
            picker.HasUnloadedChildren = item => item is Node { Branch: true };
            // A production loader can await I/O and supply Dispatcher. This local
            // example completes synchronously and never starts work during indexing.
            picker.LoadChildrenAsync = (item, token) => { token.ThrowIfCancellationRequested(); return Task.FromResult<System.Collections.IEnumerable?>(Enumerable.Range(1, 2000).Select(i => new Node(((Node)item).Label + " / Item " + i, false)).ToArray()); };
            picker.LoadCompleted += (_, _) => LoadStatus.Text = "Loaded one branch on demand; its 2,000 items are virtualized.";
        }
        Configure(Tree); Configure(Cascade);
        var deepRegion = new DrawingTreeViewItem { Header = "深层地区" };
        var parent = deepRegion;
        for (var level = 1; level <= 12; level++)
        {
            var next = new DrawingTreeViewItem { Header = $"深层地区 {level}" };
            parent.Items.Add(next);
            parent = next;
        }
        parent.Items.Add(new DrawingTreeViewItem
        {
            Header = "偏远山区跨区域公共服务办事处与居民联络中心 · Northern Regional Service Center"
        });
        var treeRoots = new List<object>(roots) { deepRegion };
        Tree.ItemsSource = treeRoots;
        var model = new SelectionModel();
        Tree.SetBinding(DrawingTreeSelect.SelectedItemProperty, new TypedBinding<SelectionModel, object?>(model,
            static m => m.TreeItem, nameof(SelectionModel.TreeItem), BindingMode.TwoWay, static (m, item) => m.TreeItem = item));
        TreeValue.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<SelectionModel, string>(model,
            static m => Label(m.TreeItem), nameof(SelectionModel.TreeItem)));
        Cascade.SetBinding(DrawingTreeSelect.SelectedItemProperty, new TypedBinding<SelectionModel, object?>(model,
            static m => m.CascadeItem, nameof(SelectionModel.CascadeItem), BindingMode.TwoWay, static (m, item) => m.CascadeItem = item));
        CascadeValue.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<SelectionModel, string>(model,
            static m => Label(m.CascadeItem), nameof(SelectionModel.CascadeItem)));
        SetFromModel.Click += (_, _) => model.TreeItem = groups[2];
        Node[]? longRegions = null;
        LoadLongRegion.Click += (_, _) =>
        {
            if (longRegions is not null) return;
            longRegions = Enumerable.Range(1, 40_000).Select(index => new Node("长程地区 " + index, false)).ToArray();
            var longRegion = new Node("长程分支", false, longRegions);
            var source = new List<object>(treeRoots);
            source.Insert(1, longRegion);
            Tree.ItemsSource = source;
            LoadLongRegion.IsEnabled = false;
            SelectLongRegion.IsEnabled = true;
        };
        SelectLongRegion.Click += (_, _) => { if (longRegions is not null) model.TreeItem = longRegions[^1]; };
        SetCascadeFromModel.Click += (_, _) => model.CascadeItem = preset;
        Node[]? longCascade = null;
        LoadLongCascade.Click += (_, _) =>
        {
            if (longCascade is not null) return;
            longCascade = Enumerable.Range(1, 40_000).Select(index => new Node("级联子项 " + index, false)).ToArray();
            var source = new List<object>(roots);
            source.Insert(1, new Node("级联长程分支", false, longCascade));
            source.AddRange(Enumerable.Range(1, 40_000).Select(index => new Node("级联根项 " + index, false)));
            Cascade.ItemsSource = source;
            LoadLongCascade.IsEnabled = false;
            SelectLongCascade.IsEnabled = true;
        };
        SelectLongCascade.Click += (_, _) => { if (longCascade is not null) model.CascadeItem = longCascade[^1]; };
        DisableTree.Click += (_, _) => Tree.IsEnabled = !Tree.IsEnabled;
        DisableCascade.Click += (_, _) => Cascade.IsEnabled = !Cascade.IsEnabled;
        Clear.Click += (_, _) => { model.TreeItem = null; model.CascadeItem = null; };
    }
    private sealed class SelectionModel : BindableObject
    {
        private object? _treeItem, _cascadeItem;
        public object? TreeItem { get => _treeItem; set => SetProperty(ref _treeItem, value); }
        public object? CascadeItem { get => _cascadeItem; set => SetProperty(ref _cascadeItem, value); }
    }

    private sealed class Node(string label, bool branch, IReadOnlyList<Node>? children = null)
    {
        public string Label { get; } = label;
        public bool Branch { get; } = branch;
        public IReadOnlyList<Node>? Children { get; } = children;
    }
}
