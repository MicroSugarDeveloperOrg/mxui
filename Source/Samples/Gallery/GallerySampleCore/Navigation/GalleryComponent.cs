namespace MicroSugar.Mxui.GallerySample.Navigation;

/// <summary>
/// 一个控件条目的静态描述（纯数据，不引用任何控件类型）。
/// 总览页的卡片、侧边导航、占位页全部复用这一份数据。
/// </summary>
public sealed class GalleryComponent
{
    public GalleryComponent(
        string key,
        string english,
        string chinese,
        string summary,
        string? variants = null,
        bool isImplemented = false)
    {
        Key = key;
        English = english;
        Chinese = chinese;
        Summary = summary;
        Variants = variants;
        IsImplemented = isImplemented || GallerySamplePages.Category(key) is not null;
    }

    /// <summary>路由键，同时是 <c>DrawingMenu</c> 的 <c>SelectedKey</c>。</summary>
    public string Key { get; }

    /// <summary>英文名，对应 antd 的组件名（Button / Table …）。</summary>
    public string English { get; }

    /// <summary>中文名。</summary>
    public string Chinese { get; }

    /// <summary>卡片标题，形如 <c>Button 按钮</c>，与 antd 总览一致。</summary>
    public string Title => English + " " + Chinese;

    /// <summary>一句话说明，用于卡片预览区。</summary>
    public string Summary { get; }

    /// <summary>该控件的主要变体（形如 <c>primary · default · danger</c>），可为空。</summary>
    public string? Variants { get; }

    /// <summary>是否已有可运行的示例页；未实现时导航进入占位页而不是空白。</summary>
    public bool IsImplemented { get; }

    public string StatusText => IsImplemented ? "可用" : "规划中";
}

/// <summary>总览页里的一个分组（通用 / 布局 / 导航 …）。</summary>
public sealed class GalleryComponentGroup
{
    public GalleryComponentGroup(string key, string title, IReadOnlyList<GalleryComponent> items)
    {
        Key = key;
        Title = title;
        Items = items;
    }

    public string Key { get; }

    public string Title { get; }

    /// <summary>antd 分组标题右侧的数量角标。</summary>
    public string CountText => Items.Count.ToString();

    public IReadOnlyList<GalleryComponent> Items { get; }
}
