namespace MicroSugar.Mxui.Data;

/// <summary>
/// 绑定方向模式。
/// </summary>
public enum BindingMode
{
    /// <summary>单向：ViewModel 属性变化 → 更新 View 属性（默认）。</summary>
    OneWay,
    /// <summary>双向：ViewModel ↔ View 双向同步。</summary>
    TwoWay,
    /// <summary>反向：View 属性变化 → 更新 ViewModel 属性。</summary>
    OneWayToSource,
    /// <summary>单次：初始化时同步一次，之后不再监听。</summary>
    OneTime,
}
