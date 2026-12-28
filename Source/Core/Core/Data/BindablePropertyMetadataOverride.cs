using System;

namespace MicroSugar.Mxui.Data;

/// <summary>
/// 记录派生类对依赖属性的元数据重写层。
/// 存储在 BindableProperty._overrides 列表中，按 OwnerType 排序。
/// </summary>
internal sealed class BindablePropertyMetadataOverride
{
    /// <summary>声明重写的类型。</summary>
    public Type OwnerType { get; }

    /// <summary>重写的元数据（合并后的）。</summary>
    public PropertyMetadata Metadata { get; }
    public bool ReplacesBaseMetadata { get; }

    public BindablePropertyMetadataOverride(Type ownerType, PropertyMetadata metadata, bool replacesBaseMetadata = false)
    {
        OwnerType = ownerType;
        Metadata = metadata;
        ReplacesBaseMetadata = replacesBaseMetadata;
    }
}
