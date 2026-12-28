namespace MicroSugar.Mxui;

public partial class BindableObject
{
    private BindableObject? _nativeThemeParent;

    /// <summary>Native views read inherited values when they need them. The theme area is the one value that has to
    /// reach their native controls when it changes, so it is also pushed down the native tree.</summary>
    internal void FollowNativeTheme(BindableObject? parent)
    {
        if (ReferenceEquals(parent, _nativeThemeParent)) return;
        if (_nativeThemeParent is not null) _nativeThemeParent.InheritanceInvalidated -= NativeThemeInvalidated;
        _nativeThemeParent = parent;
        if (parent is not null) parent.InheritanceInvalidated += NativeThemeInvalidated;
        if (!NativeThemeScope.VariantProperty.HasInheritanceContext) return;
        _inheritanceVersion++;
        BindableInheritedReadScope.Invalidate();
        ParentInheritanceInvalidated(NativeThemeScope.VariantProperty);
    }

    private void NativeThemeInvalidated(Data.BindableProperty property)
    {
        if (ReferenceEquals(property, NativeThemeScope.VariantProperty)) ParentInheritanceInvalidated(property);
    }
}
