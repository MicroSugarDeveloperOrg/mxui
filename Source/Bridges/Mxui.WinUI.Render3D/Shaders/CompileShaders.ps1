param([string]$ShaderCompiler = '')
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($ShaderCompiler)) {
    $shaderKits = (Get-ItemProperty -LiteralPath 'HKLM:/SOFTWARE/Microsoft/Windows Kits/Installed Roots').KitsRoot10
    $shaderSdk = Get-ChildItem -LiteralPath (Join-Path $shaderKits 'bin') -Directory |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'x64/fxc.exe') } |
        Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    if ($null -eq $shaderSdk) { throw 'Install a Windows SDK containing fxc.exe or pass -ShaderCompiler.' }
    $ShaderCompiler = Join-Path $shaderSdk.FullName 'x64/fxc.exe'
}
# Compatibility command: build the one package used by both WinForms and WinUI.
# Old CubeVS/CubePS files are retained, but no longer embedded by either runtime bridge.
$shaderRepoDirectory = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$shaderToolProject = Join-Path $shaderRepoDirectory 'Source/Tools/Mxui.Shader.Compiler/Mxui.Shader.Compiler.csproj'
$shaderManifest = Join-Path $shaderRepoDirectory 'Source/Shaders/VertexColor/VertexColor.mxshader.json'
& dotnet run --project $shaderToolProject --no-launch-profile -- --compile $shaderManifest $ShaderCompiler
if ($LASTEXITCODE -ne 0) { throw 'Shared offline shader package compilation failed.' }
