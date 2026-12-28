#requires -Version 7.2
[CmdletBinding()]
param(
    [string]$Runtime = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier,
    [string]$FontPackageVersion,
    [string]$Feed
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'Source/Tests/NativeAot.Tests/NativeAot.Tests.csproj'
$out = Join-Path $root "Binary/validation/NativeAot.Tests/$Runtime"
$options = @()
if ($FontPackageVersion) { $options += "-p:MxuiFontPackageVersion=$FontPackageVersion" }
if ($Feed) { $options += "-p:RestoreAdditionalProjectSources=$((Resolve-Path -LiteralPath $Feed).Path)" }
dotnet publish $project -c Release -r $Runtime -o $out @options
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$binary = if ($IsWindows) { 'NativeAot.Tests.exe' } else { 'NativeAot.Tests' }
& (Join-Path $out $binary)
exit $LASTEXITCODE
