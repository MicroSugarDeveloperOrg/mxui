# Mxui Skill 和 MCP 服务

Skill 指导编码 agent 使用 Mxui 模板、SDK、控件和平台桥。MCP 服务提供随工具包内嵌的文档快照，结果包含工具版本、源码修订和文档位置。使用时选择与应用依赖版本相符的文档。

## 安装 Skill

在 Mxui 仓库中，支持仓库技能发现的客户端可直接读取 `.agents/skills/mxui/SKILL.md`。在其他项目使用时，将整个 `.agents/skills/mxui` 目录复制到该客户端的技能目录。在 Codex 中可以放在个人技能目录 `~/.codex/skills/mxui`，并用 `$mxui` 显式调用。

## 构建并连接 MCP

以下示例在 Mxui 仓库根目录执行。需要 .NET 10.0 或 11.0 SDK，已安装的工具可在对应运行时运行。

```sh
dotnet pack Source/Tools/Mxui.Mcp/Mxui.Mcp.csproj -c Release -o Binary/mxui-agent-tools
dotnet tool install Mxui.Mcp --version 0.1.0-preview.1 --tool-path ./Binary/mxui-agent-tools/bin --add-source ./Binary/mxui-agent-tools
```

在 MCP 客户端中新建名为 `mxui` 的 stdio 服务，把命令设为上一步生成的 `mxui-mcp` 绝对路径。Windows 使用 `mxui-mcp.exe`。Codex 可用 `codex mcp add mxui -- /absolute/path/to/mxui-mcp` 注册。支持 `mcpServers` JSON 配置的客户端可以使用以下形式。

```json
{
  "mcpServers": {
    "mxui": {
      "command": "/absolute/path/to/mxui-mcp",
      "args": []
    }
  }
}
```

## MCP 查询

| 接口 | 用途 |
| --- | --- |
| `find_mxui_docs` | 使用中英关键词查找文档及建议的起始行。省略关键词可浏览目录。 |
| `read_mxui_doc` | 根据文档 ID 读取最多 100 行。返回文档路径、行号和快照版本。 |
| `mxui://docs/index` | 通过 MCP Resources 浏览文档目录。 |

例如，先用 `popup menu` 查询，再读取返回的 `popup` 文档片段。服务只读取包内的 Mxui 文档，不需要应用项目路径，运行时也无需联网。
