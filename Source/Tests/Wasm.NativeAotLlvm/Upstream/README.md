# NativeAOT-LLVM 浏览器 locale 受控源码补丁

状态（2026-10-30）：**同 commit 的 CoreLib IL 已隔离重编，公共全球化 API 及原互操作探针的真实 LLVM 发布／浏览器验证通过。** 这是本地源码补丁实验，不是官方已修复运行时；SDK 默认不应用、不编译、不分发私有 CoreLib，不修改 NuGet 原件或发布后二进制。

官方实验 feed 本次最新版本仍为 `10.0.0-rc.1.26357.1`。原 CoreLib PDB 的 SourceLink（不仅是编译器 nupkg 的 repository 字段）确认源码 commit 为 `9954350a58ede8b8eaaeb24112ca4f1e78cc527c`。

## 根因与最小修复

- `CultureData.Browser.cs` 通过 `Interop.JsGlobalization.GetLocaleInfo` 读取语言／地区显示名称。`Common/src/Interop/Browser/Interop.Locale.cs` 的声明仍使用 Mono 的 `MethodImplOptions.InternalCall`；ILC 将其编译为抛出 `InvalidProgramException`。`HybridGlobalization` 在该分支只适用于 Apple，不能关闭此浏览器调用。
- 同版本 JS 链接表已有 `SystemJS_GetLocaleInfo`（index 27）。`globalization-locale.ts` 的 wasm32 ABI 为七个参数：两对 UTF-16 指针／长度、输出 UTF-16 指针／容量、输出长度指针；返回 0 或异常消息指针。
- `DotNetJsApi.targets` 已对伪库 `System.Runtime.InteropServices.JavaScript` 声明 `DirectPInvoke`。原 CultureData 继续管理缓冲区与异常指针所有权，无需另写 Intl 算法或改业务 API。

[最小 patch](nativeaot-browser-locale-libraryimport.patch) 只在 `NATIVEAOT` 下增加 `LibraryImport`，保留 Mono 声明；5 行新增，不加 `SuppressGCTransition`，不吞异常、不启用 invariant。精确 commit 原文已通过 `git apply --check`。

## 可复现构建范围

本轮源码位于仓库的 `Binary/test/NativeAotLlvm/RuntimeSource/9954350`，原官方 DLL、native 库与 JS 均不改。先取得上面精确 Git commit，再在该 checkout 执行 patch。不要用后续分支源码替换当前包：

```powershell
git apply --check <仓库>/Source/Tests/Wasm.NativeAotLlvm/Upstream/nativeaot-browser-locale-libraryimport.patch
git apply <仓库>/Source/Tests/Wasm.NativeAotLlvm/Upstream/nativeaot-browser-locale-libraryimport.patch
```

准确入口为 `src/coreclr/nativeaot/System.Private.CoreLib/src/System.Private.CoreLib.csproj`。只编托管 IL 仍需要同 commit 的共享源码、Runtime.Base／CompilerCommon、CoreLib／LibraryImport 生成器、ILLink 资源和所引用 contract ref 工程。稀疏目录包含 `eng`、`src/libraries/Common`、`System.Private.CoreLib`、`System.Runtime.InteropServices`、`System.Reflection.Metadata/src`、`Microsoft.NETCore.Platforms/src`，以及 `src/coreclr/nativeaot`、`src/coreclr/tools/Common`、`src/coreclr/System.Private.CoreLib`、`src/mono/System.Private.CoreLib`、`src/tools/illink/src`；再按 CoreLib ref csproj 的明确 ProjectReference 补充 contract `ref` 目录。没有下载／构建整套 native runtime。

必要生成源 `artifacts/obj/coreclr/browser.wasm.Release/nativeaot/Runtime/Portable/AsmOffsetsPortable.cs` 从同版本官方 `System.Private.CoreLib.pdb` 的 EmbeddedSource 提取：文档 checksum 算法为 SHA256（GUID `8829d00f-11b8-4213-878b-770e8597ac16`），EmbeddedSource GUID 为 `0e8a571b-6926-466e-b4ad-8ab04611f5fe`；其内容开头四字节为解压长度，其后按 portable PDB 定义解压。恢复源码 **4181 字节，SHA256 `D98867B16CDED509D3BD43F02E41922CAD0F8A3978B82CC32F25E392D192396C`**，须与 PDB 文档 checksum 相同，不能猜布局常量。本次原 PDB SHA256 为 `391FFD3DE604828037AD26AF595D869C966ACE81F0BDE4FD8BEA72D186DF6032`。

上游 `global.json` 指定 SDK `11.0.100-preview.1.26078.121`（允许既定 rollForward）与 Arcade `11.0.0-beta.25528.108`。这不是将 CoreLib 换成 .NET 11：官方产物 AssemblyVersion 是 `10.0.0.0`，本次按同源码的 `net10.0` 定义构建并比对。隔离 checkout 内执行：

```powershell
dotnet restore src/coreclr/nativeaot/System.Private.CoreLib/src/System.Private.CoreLib.csproj -p:TargetOS=browser -p:TargetArchitecture=wasm -p:CoreCLRConfiguration=Release -p:RuntimeFlavor=CoreCLR -p:NuGetAudit=false -p:ImportDirectoryPackagesProps=false -p:ManagePackageVersionsCentrally=false
dotnet build src/coreclr/nativeaot/System.Private.CoreLib/src/System.Private.CoreLib.csproj --no-restore -c Release -p:TargetOS=browser -p:TargetArchitecture=wasm -p:CoreCLRConfiguration=Release -p:RuntimeFlavor=CoreCLR -p:NuGetAudit=false -p:UseSharedCompilation=false -p:ImportDirectoryPackagesProps=false -p:ManagePackageVersionsCentrally=false -m:1
```

最后两个包管理属性隔离外层 Mxui 仓库的 CPM 配置，不修改上游依赖版本。实际构建成功，0 警告／0 错误；产物为 `artifacts/bin/coreclr/browser.wasm.Release/aotsdk/System.Private.CoreLib.dll`。不应将整个 `IlcSdkPath` 指向这个仅托管产物目录；官方 bootstrap、runtime 和 JS 保持原包。

## 身份与来源证据

证据位于 `Binary/test/NativeAotLlvm/`：

- `corelib-offsets-proof.json`：PDB、文档 checksum 与提取偏移源。
- `corelib-identity-comparison.json`：原件与补丁产物的程序集身份、公钥、编译器及定义集合。名称 `System.Private.CoreLib`、AssemblyVersion `10.0.0.0`、文化空、完整公钥 SHA256 `77EF285310A79C8F73334C69A60D82BB8CF8A4051018A98CF9A0547F4BD60376` 匹配。C# 编译器同为 `5.3.0-1.25528.108+e545239117919cda700be149a2e9a032374fc284`，NativeAOT／browser／wasm32／single-threaded／net10 定义集合相同。
- `corelib-document-comparison.json`、`corelib-provenance.json`、`GeneratedSourceDiff/`：1932 文档无增删，1924 checksum 相同；8 项差异仅为 locale 补丁、其 LibraryImport stub、四份 EventSource 的 GeneratedCode 版本、产品和程序集版本信息。唯一跟踪源码 diff 是 locale 补丁。
- 上游本地构建默认关闭 SourceLink，新 PDB 没有 SourceLink，不将其伪报为匹配；证据链使用精确 Git HEAD、唯一 diff、原 PDB SourceLink 及文档 checksum 集合。本地 `FrameworkDescription` 为 `.NET 10.0.0-dev`，文件／信息版本为本地版本，不冒充官方发布包。
- 原官方 DLL SHA256 `5788EF75682375C2B0AAE3BD0E6377086085D4D0CA385E72D0F3B7FB4AC8B1EE` 保持不变。补丁 DLL SHA256 `E40F5A2C9B61D95062A4D1F526AA3445ACD4045D47A85354FB12BBDC1176DFD7`。

## SDK 显式使用与真实验证

SDK 0.1.12 的 `MxuiNativeAotLlvmCoreLibPath` 仅作用于 NativeAotLlvm 分支，默认空；它检查候选文件名和 PE 身份与唯一官方 CoreLib 匹配后，在 `SetupProperties` 后替换托管引用。相对路径以应用工程为基准；不匹配报 MXUISDK033～036，不自动降级。发布 metadata 记录选中 SHA256，不包含宿主绝对路径。PE 身份检查不保证 native 布局／运行时 ABI 兼容，不能代替上面的来源、offsets 和编译定义审计。

```powershell
# 仓库根目录；先激活匹配 Emscripten，或传 Test-Interop.ps1 的 pack 适配参数。
pwsh -File Source/Tests/Wasm.NativeAotLlvm/Test-Interop.ps1 -PatchedCoreLibPath "<隔离 checkout>/artifacts/bin/coreclr/browser.wasm.Release/aotsdk/System.Private.CoreLib.dll"
```

`Interop.Tests/GlobalizationAbiProbe.cs` 先用等价 ABI 验证原 JS 导出，随后独立检查公共 CultureInfo。真实浏览器结果：核心标量／Unicode／类库／JSObject 释放／回调／MemoryView／Promise／异常均通过；`zh-CN`、`en-US`、`fr` 的 DisplayName／EnglishName／NativeName、前两种数字和日期格式、重音比较、非 ASCII 大小写均通过。没有只修复 DisplayName 就假设其他 API 正常。

发布日志为 `patched-corelib-publish.log`（初次隔离覆盖）与 `patched-corelib-sdk-publish.log`（正式 SDK 参数）；浏览器结果为 `patched-globalization-result.json`／`.png`，正式参数重新发布后在新端口的浏览器结果为 `llvm-sdk-globalization.json`／`.png`。SDK 的 38 项定向用例覆盖默认保留、有效／相对路径、缺失／损坏／身份不匹配、引用数量和非 LLVM 分支拒绝选项。完整 Gallery LLVM 与完整 AOT 验收没有执行。

后续优先采用上游正式修复的匹配包。若保留本地源码补丁，需要维护受控依赖、来源记录、构建与升级回归；SDK 不自动承担私有 runtime 发布，也不把本次隔离产物装入 nupkg。

## 上游依据

- [locale 声明](https://github.com/dotnet/runtimelab/blob/9954350a58ede8b8eaaeb24112ca4f1e78cc527c/src/libraries/Common/src/Interop/Browser/Interop.Locale.cs)
- [CultureData 浏览器实现](https://github.com/dotnet/runtimelab/blob/9954350a58ede8b8eaaeb24112ca4f1e78cc527c/src/libraries/System.Private.CoreLib/src/System/Globalization/CultureData.Browser.cs)
- [现有 JS ABI](https://github.com/dotnet/runtimelab/blob/9954350a58ede8b8eaaeb24112ca4f1e78cc527c/src/mono/browser/runtime/globalization-locale.ts)
- [NativeAOT JS 链接配置](https://github.com/dotnet/runtimelab/blob/9954350a58ede8b8eaaeb24112ca4f1e78cc527c/src/coreclr/nativeaot/BuildIntegration/DotNetJsApi.targets)
