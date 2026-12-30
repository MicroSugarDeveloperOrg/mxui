# rc.1 公共接口清单

用 .NET SDK 10 或 11 和 PowerShell 7.2+。在各仓库根目录执行，传本仓库的包文件或仅含一个批次的目录。一个 ID 只允许一个版本。默认检查只读，退出非零时不要自动覆盖清单。

```powershell
./Scripts/check-public-api.ps1 -Packages ./feed
./Scripts/Test-PublicApi.ps1
# 首次登记或公开接口变化通过审查后；feed 是整批的包，一次写出全部清单
./Scripts/check-public-api.ps1 -Packages ./feed -Mode write
git diff -- Build/Release/public-api
git status --short -- Build/Release/public-api
```

每包一个 UTF-8 文本，按程序集路径分组（包含 TFM、ref/lib 或运行时 RID）。各组按序号比较规则排序。SDK 自带的 Roslyn 直接读取 PE 元数据，不加载包里的程序集，不需要被测平台的运行时。公开类型及可见嵌套类型、公开及受保护成员、可空标注、默认值、访问器和 EditorBrowsable(Never) 均参与比较。引用类型 ! 表示非空，? 表示可空。工具用同一输入目录中的其他包识别跨包值类型，保留非空引用类型的 !、默认值和 ?。登记和检查时使用同一范围的依赖包。外部依赖不从用户环境解析，缺少定义时使用元数据中的类型名称。仅比较托管引用库和运行库，不扫描工具、分析器及原生二进制。

清单以同一版本的最终产包为准。在完整 rc.1 封存前，要用各自的实际 Feed 显式登记并审查其余包。分格生产阶段的 registered 模式只检查已有清单，缺项打印提示。完整 1.x 包集检查使用 check，缺少托管包的清单、增加、删除或改变成员都会失败。只传一部分包时不检查未提供的包名，完整性由上层发布清单核对。旧版 0.x 不作为 rc.1 的二进制兼容基线。同一批里自身版本是 0.x 的包（目前是鸿蒙的包）接口仍会变化，不登记也不检查。

从 1.0.0 起对已有 rc.1 基线的工程在 restore、pack 时都传 `-p:MxuiValidateStableApi=true`，使用 Directory.Build.props 的 SDK 包验证，基线版本为 1.0.0-rc.1。默认关闭。普通 build 不触发脚本。两仓库各自携带同版工具，可独立检出使用，改变清单格式时需同步两份工具。
