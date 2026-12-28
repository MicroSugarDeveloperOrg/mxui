using System.Collections.ObjectModel;
using System.Windows.Input;
using MicroSugar.Mxui.GallerySample.ViewModels;

namespace MicroSugar.Mxui.GallerySample.Navigation;

/// <summary>
/// 侧边导航节点。同时作为 <c>DrawingMenu</c> 的 ItemsSource 元素：
/// <c>Header</c> / <c>Key</c> / <c>Children</c> 直接绑定，选中态由菜单的
/// <c>SelectedKey</c>（TwoWay）驱动，样式由 mxcss 的 <c>:selected</c> 伪类负责。
/// </summary>
public sealed class GalleryNavNode : ObservableObject
{
    private bool _matchesSearch = true;
    public bool MatchesSearch { get => _matchesSearch; internal set => SetProperty(ref _matchesSearch, value); }

    public GalleryNavNode(string key, string title, bool isGroup = false)
    {
        Key = key;
        Title = title;
        IsGroup = isGroup;
    }

    /// <summary>路由键。总览与分组容器用前缀 <c>#</c>，组件页用控件的稳定英文名。</summary>
    public string Key { get; }

    public string Title { get; }

    /// <summary>分组标题：不可选中，仅作视觉分隔。</summary>
    public bool IsGroup { get; }
    public ICommand? NavigationInvokedCommand { get; internal set; }

    public ObservableCollection<GalleryNavNode> Children { get; } = new();

    public GalleryNavNode Add(params GalleryNavNode[] children)
    {
        foreach (var child in children) Children.Add(child);
        return this;
    }
}
