param([string]$EmscriptenSdkToolsPath, [string]$PatchedCoreLibPath)
$ErrorActionPreference = 'Stop'
$taskProject = Join-Path $PSScriptRoot 'Interop.Tests/Interop.Tests.csproj'
$taskArguments = @('publish', $taskProject, '-c', 'Release', '-p:MxuiWasmCompilation=NativeAotLlvm',
    '-p:NuGetAudit=false', '-p:NativeDebugSymbols=false', '-p:UseSharedCompilation=false', '-m:1')
$taskEnvironment = @{}
try {
    if ($PatchedCoreLibPath) {
        $taskCoreLib = [IO.Path]::GetFullPath($PatchedCoreLibPath)
        if (!(Test-Path -LiteralPath $taskCoreLib -PathType Leaf)) { throw "Missing selected test CoreLib: $taskCoreLib" }
        # Review defines/source proof before using the SDK's explicit PE-checked option.
        $taskArguments += "-p:MxuiNativeAotLlvmCoreLibPath=$taskCoreLib"
        $taskArguments += "-p:MxuiOutputRoot=$([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../Binary/test/NativeAotLlvm/PatchedInterop/')))"
    }
    if ($EmscriptenSdkToolsPath) {
        # The optional .NET workload layout needs matching Node/Python/cache packs.
        # A standard activated EMSDK needs none of this adapter.
        $taskTools = [IO.Path]::GetFullPath($EmscriptenSdkToolsPath)
        $taskVersionDirectory = [IO.Directory]::GetParent($taskTools)
        $taskPack = $taskVersionDirectory.Parent
        if ($taskPack.Name -notmatch '^Microsoft\.NET\.Runtime\.Emscripten\.(.+)\.Sdk\.(win-x64|linux-x64)$') {
            throw 'Specify the tools folder of a matching .NET Emscripten SDK pack, or use an activated standard EMSDK.'
        }
        $taskEmscriptenVersion = $Matches[1]; $taskHost = $Matches[2]
        $taskVersion = $taskVersionDirectory.Name; $taskPacks = $taskPack.Parent.FullName
        $taskExe = if ($taskHost -eq 'win-x64') { '.exe' } else { '' }
        $taskNode = Join-Path $taskPacks "Microsoft.NET.Runtime.Emscripten.$taskEmscriptenVersion.Node.$taskHost/$taskVersion/tools/bin/node$taskExe"
        $taskPython = Join-Path $taskPacks "Microsoft.NET.Runtime.Emscripten.$taskEmscriptenVersion.Python.$taskHost/$taskVersion/tools/python$taskExe"
        $taskCache = Join-Path $taskPacks "Microsoft.NET.Runtime.Emscripten.$taskEmscriptenVersion.Cache.$taskHost/$taskVersion/tools/emscripten/cache"
        foreach ($taskPath in @($taskNode, $taskPython, $taskCache)) { if (!(Test-Path -LiteralPath $taskPath)) { throw "Missing matching Emscripten dependency: $taskPath" } }
        $taskValues = @{
            DOTNET_EMSCRIPTEN_LLVM_ROOT = (Join-Path $taskTools 'bin')
            DOTNET_EMSCRIPTEN_BINARYEN_ROOT = $taskTools
            DOTNET_EMSCRIPTEN_NODE_JS = $taskNode
            EMSDK_PYTHON = $taskPython
            EM_CACHE = $taskCache
        }
        foreach ($taskName in $taskValues.Keys) {
            $taskEnvironment[$taskName] = [Environment]::GetEnvironmentVariable($taskName)
            [Environment]::SetEnvironmentVariable($taskName, $taskValues[$taskName])
        }
        $taskArguments += "-p:EmscriptenSdkToolsPath=$([IO.Path]::TrimEndingDirectorySeparator($taskTools))/"
    }
    & dotnet @taskArguments
    if ($LASTEXITCODE -ne 0) { throw "NativeAOT-LLVM interop publish failed ($LASTEXITCODE)." }
} finally {
    foreach ($taskName in $taskEnvironment.Keys) { [Environment]::SetEnvironmentVariable($taskName, $taskEnvironment[$taskName]) }
}
