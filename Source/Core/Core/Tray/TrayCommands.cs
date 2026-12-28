namespace MicroSugar.Mxui;

/// <summary>托盘对象发给平台 Handler 的结构变更命令。</summary>
public static class TrayCommands
{
    /// <summary>依据当前菜单模型重新生成原生右键菜单。</summary>
    public const string RefreshMenu = "RefreshMenu";
}
